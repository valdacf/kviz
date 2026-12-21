using System.Security.Cryptography;
using System.Text;
using Kviz.Web.Contracts;
using Microsoft.Extensions.Options;

namespace Kviz.Web.Game;

public sealed class GameEngine
{
    private const string Alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
    // Letters only, no I or O: players type the code from a TV across the room.
    private const string CodeAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ";
    private const int NicknameMaxLength = 16;

    private readonly object _gate = new();
    private readonly TimeProvider _time;
    private readonly GameOptions _options;
    private readonly IGamePublisher _publisher;
    private long _seq;
    private int _phaseToken;
    private Session? _session;

    public GameEngine(TimeProvider time, IOptions<GameOptions> options, IGamePublisher publisher)
    {
        _time = time;
        _options = options.Value;
        _publisher = publisher;
    }

    // admin
    public OpResult CreateSession(Quiz quiz)
    {
        lock (_gate)
        {
            if (_session is not null) return OpResult.Fail(ErrorCodes.SessionExists);
            _session = new Session(RandomNumberGenerator.GetString(CodeAlphabet, 4), quiz, Now);
            Publish(_session);
            return OpResult.Success;
        }
    }

    public OpResult Start()
    {
        lock (_gate)
        {
            if (_session is not { } s) return OpResult.Fail(ErrorCodes.NoSession);
            if (s.Phase != Phases.Lobby) return OpResult.Fail(ErrorCodes.BadPhase);
            if (s.Players.Count == 0) return OpResult.Fail(ErrorCodes.NoPlayers);
            s.QuestionIndex = 0;
            EnterQuestion(s);
            return OpResult.Success;
        }
    }

    public OpResult Skip()
    {
        lock (_gate)
        {
            if (_session is not { } s) return OpResult.Fail(ErrorCodes.NoSession);
            if (!IsRunning(s.Phase)) return OpResult.Fail(ErrorCodes.BadPhase);
            AdvancePhase(s);
            return OpResult.Success;
        }
    }

    public OpResult FinishNow()
    {
        lock (_gate)
        {
            if (_session is not { } s) return OpResult.Fail(ErrorCodes.NoSession);
            if (!IsRunning(s.Phase)) return OpResult.Fail(ErrorCodes.BadPhase);
            EnterFinished(s);
            return OpResult.Success;
        }
    }

    public OpResult CloseSession()
    {
        lock (_gate)
        {
            if (_session is not { } s) return OpResult.Fail(ErrorCodes.NoSession);
            StopTimer(s);
            _session = null;
            var none = NoneState(++_seq);
            _publisher.Publish(new Broadcast(none, s.Players.ToDictionary(p => p.Id, _ => none)));
            return OpResult.Success;
        }
    }

    public OpResult Kick(string playerId)
    {
        lock (_gate)
        {
            if (_session is not { } s) return OpResult.Fail(ErrorCodes.NoSession);
            if (s.Phase != Phases.Lobby) return OpResult.Fail(ErrorCodes.BadPhase);
            if (s.FindPlayer(playerId) is not { } player) return OpResult.Fail(ErrorCodes.UnknownPlayer);
            s.Players.Remove(player);
            foreach (var connectionId in player.Connections) s.Connections.Remove(connectionId);
            _publisher.Kicked(player.Id);
            Publish(s);
            return OpResult.Success;
        }
    }

    public GameState GetAdminState()
    {
        lock (_gate)
        {
            return _session is { } s ? BuildState(++_seq, s, BuildPlayers(s), null) : NoneState(++_seq);
        }
    }

    // players
    public PeekResult Peek(string code)
    {
        lock (_gate)
        {
            if (!CodeMatches(code)) return new PeekResult(false, ErrorCodes.BadCode, null);
            if (_session!.Phase == Phases.Finished) return new PeekResult(false, ErrorCodes.GameOver, null);
            return new PeekResult(true, null, _session.Quiz.Title, _session.Quiz.Languages);
        }
    }

    public JoinResult Join(string code, string nickname, string connectionId)
    {
        lock (_gate)
        {
            if (!CodeMatches(code)) return JoinFail(ErrorCodes.BadCode);
            var s = _session!;
            if (s.Phase == Phases.Finished) return JoinFail(ErrorCodes.GameOver);

            var nick = NormalizeNickname(nickname);
            if (nick.Length is 0 or > NicknameMaxLength) return JoinFail(ErrorCodes.NicknameInvalid);

            var player = s.Players.Find(p => string.Equals(p.Nickname, nick, StringComparison.OrdinalIgnoreCase));
            if (player is not null)
            {
                if (player.Connected) return JoinFail(ErrorCodes.NicknameTaken);
                player.Secret = NewSecret();
            }
            else
            {
                if (s.Players.Count >= GameOptions.MaxPlayers) return JoinFail(ErrorCodes.GameFull);
                player = new Player(NewPlayerId(s), NewSecret(), nick, LowestFreeAvatar(s));
                s.Players.Add(player);
            }

            Bind(s, player, connectionId);
            PublishOrReveal(s);
            return new JoinResult(true, null, player.Id, player.Secret);
        }
    }

    public OpResult AttachPlayer(string code, string playerId, string secret, string connectionId)
    {
        lock (_gate)
        {
            if (!CodeMatches(code)) return OpResult.Fail(ErrorCodes.BadCode);
            var s = _session!;
            if (s.FindPlayer(playerId) is not { } player || !SecretMatches(player.Secret, secret))
                return OpResult.Fail(ErrorCodes.UnknownPlayer);
            Bind(s, player, connectionId);
            PublishOrReveal(s);
            return OpResult.Success;
        }
    }

    public void ConnectionClosed(string connectionId)
    {
        lock (_gate)
        {
            if (_session is not { } s || !s.Connections.Remove(connectionId, out var player)) return;
            player.Connections.Remove(connectionId);
            PublishOrReveal(s);
        }
    }

    public OpResult Answer(string connectionId, int questionIndex, int choice)
    {
        lock (_gate)
        {
            if (_session is not { } s) return OpResult.Fail(ErrorCodes.NoSession);
            if (!s.Connections.TryGetValue(connectionId, out var player)) return OpResult.Fail(ErrorCodes.NotAttached);
            if (s.Phase != Phases.Answering) return OpResult.Fail(ErrorCodes.BadPhase);
            if (Now >= s.Deadline) return OpResult.Fail(ErrorCodes.BadPhase);
            if (questionIndex != s.QuestionIndex) return OpResult.Fail(ErrorCodes.StaleQuestion);
            if (choice < 0 || choice >= s.CurrentQuestion.Answers.Count) return OpResult.Fail(ErrorCodes.BadChoice);
            if (player.Answer is not null) return OpResult.Fail(ErrorCodes.AlreadyAnswered);

            player.Answer = new PlayerAnswer(choice, Now);
            PublishOrReveal(s);
            return OpResult.Success;
        }
    }

    public GameState? GetPlayerState(string playerId)
    {
        lock (_gate)
        {
            if (_session is not { } s || s.FindPlayer(playerId) is not { } player) return null;
            return BuildState(++_seq, s, BuildPlayers(s), player);
        }
    }

    // transitions
    private void AdvancePhase(Session s)
    {
        switch (s.Phase)
        {
            case Phases.Question:
                var seconds = s.CurrentQuestion.AnswerSeconds ?? _options.AnswerSeconds;
                s.AnswerLimit = TimeSpan.FromSeconds(seconds);
                SetPhase(s, Phases.Answering, seconds);
                Publish(s);
                break;
            case Phases.Answering:
                EnterReveal(s);
                break;
            case Phases.Reveal when s.QuestionIndex + 1 < s.Quiz.Questions.Count:
                SetPhase(s, Phases.Scores, _options.ScoresSeconds);
                Publish(s);
                break;
            case Phases.Reveal:
                EnterFinished(s);
                break;
            case Phases.Scores when s.QuestionIndex + 1 < s.Quiz.Questions.Count:
                s.QuestionIndex++;
                EnterQuestion(s);
                break;
            case Phases.Scores:
                EnterFinished(s);
                break;
        }
    }

    private void EnterQuestion(Session s)
    {
        foreach (var player in s.Players) player.Answer = null;
        s.LastRound = null;
        s.AnswerCounts = null;
        SetPhase(s, Phases.Question, s.CurrentQuestion.QuestionSeconds ?? _options.QuestionSeconds);
        Publish(s);
    }

    private void EnterReveal(Session s)
    {
        var question = s.CurrentQuestion;
        var previousRanks = s.Players.Where(p => p.HasPlayedRound).ToDictionary(p => p.Id, p => RankOf(s, p));
        var counts = new int[question.Answers.Count];
        var scored = new List<(Player Player, bool Correct, int Base, int Bonus, int Points)>(s.Players.Count);

        foreach (var player in s.Players)
        {
            var answer = player.Answer;
            if (answer is not null) counts[answer.Choice]++;
            if (answer?.Choice == question.CorrectIndex)
            {
                player.Streak++;
                player.BestStreak = Math.Max(player.BestStreak, player.Streak);
                player.CorrectCount++;
                var basePoints = Scoring.BasePoints(answer.ReceivedAt - s.PhaseStartedAt, s.AnswerLimit);
                var points = Scoring.Points(basePoints, player.Streak);
                player.Total += points;
                scored.Add((player, true, basePoints, Scoring.StreakBonus(player.Streak), points));
            }
            else
            {
                player.Streak = 0;
                scored.Add((player, false, 0, 0, 0));
            }
        }

        s.AnswerCounts = counts;
        // A player's first round (round 1 or a late join) reports previousRank = rank.
        s.LastRound = scored.Select(x =>
        {
            var rank = RankOf(s, x.Player);
            return new RoundResult(x.Player.Id, x.Player.Answer?.Choice, x.Correct, x.Base, x.Bonus, x.Points,
                x.Player.Streak, x.Player.Total, rank, previousRanks.GetValueOrDefault(x.Player.Id, rank));
        }).ToList();
        foreach (var player in s.Players) player.HasPlayedRound = true;
        SetPhase(s, Phases.Reveal, _options.RevealSeconds);
        Publish(s);
    }

    private void EnterFinished(Session s)
    {
        SetPhase(s, Phases.Finished, null);
        Publish(s);
    }

    private void SetPhase(Session s, string phase, int? seconds)
    {
        StopTimer(s);
        var now = Now;
        s.Phase = phase;
        s.PhaseStartedAt = now;
        s.Deadline = seconds is { } sec ? now.AddSeconds(sec) : null;
        if (seconds is { } due)
            s.Timer = _time.CreateTimer(OnTimer, _phaseToken, TimeSpan.FromSeconds(due), Timeout.InfiniteTimeSpan);
    }

    private void StopTimer(Session s)
    {
        _phaseToken++;
        s.Timer?.Dispose();
        s.Timer = null;
    }

    private void OnTimer(object? token)
    {
        lock (_gate)
        {
            // The token is engine-wide, so a timer from a closed session never matches a new one.
            if (_session is { } s && token is int t && t == _phaseToken) AdvancePhase(s);
        }
    }

    private void PublishOrReveal(Session s)
    {
        if (s.Phase == Phases.Answering && AllConnectedAnswered(s)) EnterReveal(s);
        else Publish(s);
    }

    private static bool AllConnectedAnswered(Session s) =>
        s.Players.Any(p => p.Connected) && s.Players.Where(p => p.Connected).All(p => p.Answer is not null);

    // snapshots
    private void Publish(Session s)
    {
        var seq = ++_seq;
        var players = BuildPlayers(s);
        _publisher.Publish(new Broadcast(
            BuildState(seq, s, players, null),
            s.Players.ToDictionary(p => p.Id, p => BuildState(seq, s, players, p))));
    }

    private static List<PlayerInfo> BuildPlayers(Session s)
    {
        var showAnswered = HasAnswers(s.Phase);
        return s.Players.Select(p => new PlayerInfo(p.Id, p.Nickname, p.Avatar, p.Connected,
            showAnswered && p.Answer is not null, p.Total, RankOf(s, p), p.Streak, p.BestStreak, p.CorrectCount)).ToList();
    }

    private GameState BuildState(long seq, Session s, IReadOnlyList<PlayerInfo> players, Player? me)
    {
        var revealed = s.Phase is Phases.Reveal or Phases.Scores;
        QuestionView? question = null;
        if (IsRunning(s.Phase))
        {
            var q = s.CurrentQuestion;
            question = new QuestionView(s.QuestionIndex, q.Text,
                q.Image is null ? null : $"/media/{s.Quiz.Slug}/{q.Image}",
                s.Phase == Phases.Question ? null : q.Answers,
                revealed ? q.CorrectIndex : null,
                revealed ? s.AnswerCounts : null,
                q.Translations?.ToDictionary(t => t.Key, t => new LocalizedQuestionView(
                    t.Value.Text, s.Phase == Phases.Question ? null : t.Value.Answers)),
                q.Kind);
        }

        var meView = me is null
            ? null
            : new MeView(me.Id, me.Nickname, me.Avatar, HasAnswers(s.Phase) ? me.Answer?.Choice : null);

        return new GameState(seq, Now.ToUnixTimeMilliseconds(), s.Phase, s.Code,
            new QuizInfo(s.Quiz.Slug, s.Quiz.Title, s.Quiz.Questions.Count, s.Quiz.Languages),
            s.PhaseStartedAt.ToUnixTimeMilliseconds(), s.Deadline?.ToUnixTimeMilliseconds(),
            players, question, revealed ? s.LastRound : null, meView);
    }

    private GameState NoneState(long seq) =>
        new(seq, Now.ToUnixTimeMilliseconds(), Phases.None, null, null, null, null, [], null, null, null);

    // helpers
    private DateTimeOffset Now => _time.GetUtcNow();

    private static bool IsRunning(string phase) =>
        phase is Phases.Question or Phases.Answering or Phases.Reveal or Phases.Scores;

    private static bool HasAnswers(string phase) =>
        phase is Phases.Answering or Phases.Reveal or Phases.Scores;

    private static int RankOf(Session s, Player player) => 1 + s.Players.Count(p => p.Total > player.Total);

    private bool CodeMatches(string code) =>
        _session is not null && string.Equals(_session.Code, code, StringComparison.OrdinalIgnoreCase);

    private static JoinResult JoinFail(string error) => new(false, error, null, null);

    private static string NormalizeNickname(string? nickname) =>
        string.Join(' ', (nickname ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private static bool SecretMatches(string expected, string? actual) =>
        CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(expected), Encoding.UTF8.GetBytes(actual ?? ""));

    private static string NewSecret() => RandomNumberGenerator.GetHexString(32, lowercase: true);

    private static string NewPlayerId(Session s)
    {
        string id;
        do id = RandomNumberGenerator.GetString(Alphabet, 8);
        while (s.FindPlayer(id) is not null);
        return id;
    }

    private static int LowestFreeAvatar(Session s)
    {
        var avatar = 0;
        while (s.Players.Any(p => p.Avatar == avatar)) avatar++;
        return avatar;
    }

    private static void Bind(Session s, Player player, string connectionId)
    {
        if (s.Connections.Remove(connectionId, out var previous)) previous.Connections.Remove(connectionId);
        s.Connections[connectionId] = player;
        player.Connections.Add(connectionId);
    }
}
