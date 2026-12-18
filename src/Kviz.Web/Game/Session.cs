using Kviz.Web.Contracts;

namespace Kviz.Web.Game;

internal sealed class Session(string code, Quiz quiz, DateTimeOffset now)
{
    public string Code { get; } = code;
    public Quiz Quiz { get; } = quiz;
    public string Phase { get; set; } = Phases.Lobby;
    public int QuestionIndex { get; set; }
    public DateTimeOffset PhaseStartedAt { get; set; } = now;
    public DateTimeOffset? Deadline { get; set; }
    public TimeSpan AnswerLimit { get; set; }
    public List<Player> Players { get; } = [];
    public Dictionary<string, Player> Connections { get; } = [];
    public ITimer? Timer { get; set; }
    public List<RoundResult>? LastRound { get; set; }
    public int[]? AnswerCounts { get; set; }

    public Question CurrentQuestion => Quiz.Questions[QuestionIndex];

    public Player? FindPlayer(string id) => Players.Find(p => p.Id == id);
}

internal sealed class Player(string id, string secret, string nickname, int avatar)
{
    public string Id { get; } = id;
    public string Secret { get; set; } = secret;
    public string Nickname { get; } = nickname;
    public int Avatar { get; } = avatar;
    public int Total { get; set; }
    public int Streak { get; set; }
    public int BestStreak { get; set; }
    public int CorrectCount { get; set; }
    public HashSet<string> Connections { get; } = [];
    public PlayerAnswer? Answer { get; set; }
    public bool HasPlayedRound { get; set; }

    public bool Connected => Connections.Count > 0;
}

internal sealed record PlayerAnswer(int Choice, DateTimeOffset ReceivedAt);
