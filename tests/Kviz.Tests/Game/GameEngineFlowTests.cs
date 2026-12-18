using Kviz.Web.Contracts;

namespace Kviz.Tests.Game;

public sealed class GameEngineFlowTests
{
    private static void AssertPhase(GameHarness h, string phase, long phaseStartedAt, long? deadline)
    {
        var state = h.Admin;
        Assert.Equal(phase, state.Phase);
        Assert.Equal(phaseStartedAt, state.PhaseStartedAt);
        Assert.Equal(deadline, state.Deadline);
        Assert.Equal(phase, h.Publisher.Last.Admin.Phase);
    }

    [Fact]
    public void Full_run_of_two_questions_follows_the_timers()
    {
        var h = new GameHarness().WithSession();
        var t0 = h.NowMs;
        AssertPhase(h, Phases.Lobby, t0, null);
        h.Join("Pepa");
        h.Join("Jana");

        h.Ok(h.Engine.Start());
        AssertPhase(h, Phases.Question, t0, t0 + 10_000);
        Assert.Equal(0, h.Admin.Question!.Index);

        h.Advance(10);
        AssertPhase(h, Phases.Answering, t0 + 10_000, t0 + 40_000);
        h.Advance(30);
        AssertPhase(h, Phases.Reveal, t0 + 40_000, t0 + 43_000);
        h.Advance(3);
        AssertPhase(h, Phases.Scores, t0 + 43_000, t0 + 53_000);
        h.Advance(10);
        AssertPhase(h, Phases.Question, t0 + 53_000, t0 + 63_000);
        Assert.Equal(1, h.Admin.Question!.Index);

        h.Advance(10);
        AssertPhase(h, Phases.Answering, t0 + 63_000, t0 + 93_000);
        h.Advance(30);
        AssertPhase(h, Phases.Reveal, t0 + 93_000, t0 + 96_000);
        h.Advance(3);
        AssertPhase(h, Phases.Scores, t0 + 96_000, t0 + 106_000);
        h.Advance(10);
        AssertPhase(h, Phases.Finished, t0 + 106_000, null);
        Assert.Null(h.Admin.Question);
        Assert.Null(h.Admin.Round);

        var count = h.Publisher.Broadcasts.Count;
        h.Advance(3600);
        Assert.Equal(Phases.Finished, h.Phase);
        Assert.Equal(count, h.Publisher.Broadcasts.Count);
    }

    [Fact]
    public void Per_question_seconds_override_defaults()
    {
        var h = new GameHarness().WithSession(GameHarness.MakeQuiz(2, (5, 7), (null, 12)));
        h.Join("Pepa");
        var t0 = h.NowMs;

        h.Ok(h.Engine.Start());
        Assert.Equal(t0 + 5_000, h.Admin.Deadline);
        h.Advance(5);
        Assert.Equal(Phases.Answering, h.Phase);
        Assert.Equal(t0 + 12_000, h.Admin.Deadline);
        h.Advance(7);
        Assert.Equal(Phases.Reveal, h.Phase);
        h.Advance(3 + 10);
        Assert.Equal(Phases.Question, h.Phase);
        Assert.Equal(t0 + 25_000 + 10_000, h.Admin.Deadline);
        h.Advance(10);
        Assert.Equal(t0 + 35_000 + 12_000, h.Admin.Deadline);
    }

    [Fact]
    public void Configured_defaults_are_used()
    {
        var h = new GameHarness(new GameOptions { QuestionSeconds = 2, AnswerSeconds = 4, RevealSeconds = 1, ScoresSeconds = 5 })
            .WithSession(GameHarness.MakeQuiz(1));
        h.Join("Pepa");
        var t0 = h.NowMs;
        h.Ok(h.Engine.Start());
        Assert.Equal(t0 + 2_000, h.Admin.Deadline);
        h.Advance(2);
        Assert.Equal(t0 + 6_000, h.Admin.Deadline);
        h.Advance(4);
        Assert.Equal(t0 + 7_000, h.Admin.Deadline);
        h.Advance(1);
        Assert.Equal(t0 + 12_000, h.Admin.Deadline);
        h.Advance(5);
        Assert.Equal(Phases.Finished, h.Phase);
    }

    private static GameHarness InAnswering(out string a, out string b)
    {
        var h = new GameHarness().WithSession();
        a = h.Join("Pepa").Id;
        b = h.Join("Jana").Id;
        h.Ok(h.Engine.Start());
        h.Advance(10);
        Assert.Equal(Phases.Answering, h.Phase);
        return h;
    }

    [Fact]
    public void All_connected_answered_reveals_immediately()
    {
        var h = InAnswering(out _, out _);
        h.Advance(2);
        h.Ok(h.Engine.Answer("conn-Pepa", 0, 0));
        Assert.Equal(Phases.Answering, h.Phase);
        h.Ok(h.Engine.Answer("conn-Jana", 0, 1));
        Assert.Equal(Phases.Reveal, h.Phase);
        Assert.Equal(h.NowMs + 3_000, h.Admin.Deadline);
    }

    [Fact]
    public void Disconnected_player_is_not_waited_for()
    {
        var h = InAnswering(out _, out _);
        h.Engine.ConnectionClosed("conn-Jana");
        h.Ok(h.Engine.Answer("conn-Pepa", 0, 0));
        Assert.Equal(Phases.Reveal, h.Phase);
    }

    [Fact]
    public void Disconnect_of_last_unanswered_player_reveals()
    {
        var h = InAnswering(out _, out _);
        h.Ok(h.Engine.Answer("conn-Pepa", 0, 0));
        Assert.Equal(Phases.Answering, h.Phase);
        h.Engine.ConnectionClosed("conn-Jana");
        Assert.Equal(Phases.Reveal, h.Phase);
    }

    [Fact]
    public void Without_connected_players_the_timer_decides()
    {
        var h = InAnswering(out _, out _);
        h.Ok(h.Engine.Answer("conn-Pepa", 0, 0));
        h.Engine.ConnectionClosed("conn-Pepa");
        Assert.Equal(Phases.Answering, h.Phase);
        h.Engine.ConnectionClosed("conn-Jana");
        Assert.Equal(Phases.Answering, h.Phase);
        h.Advance(30);
        Assert.Equal(Phases.Reveal, h.Phase);
    }

    [Fact]
    public void Points_and_streak_over_three_rounds()
    {
        var h = new GameHarness().WithSession(GameHarness.MakeQuiz(4));
        var a = h.Join("Pepa").Id;
        var b = h.Join("Jana").Id;
        h.Ok(h.Engine.Start());

        // Round 1: Pepa correct at 3 s, Jana silent.
        h.Advance(10);
        h.Advance(3);
        h.Ok(h.Engine.Answer("conn-Pepa", 0, 0));
        h.Advance(27);
        Assert.Equal(Phases.Reveal, h.Phase);
        var round = h.Admin.Round!;
        Assert.Equal(new RoundResult(a, 0, true, 90, 0, 90, 1, 90, 1, 1), round[0]);
        Assert.Equal(new RoundResult(b, null, false, 0, 0, 0, 0, 0, 2, 2), round[1]);

        // Round 2: Pepa correct at 15 s, Jana correct at 0 s.
        h.Advance(13 + 10);
        h.Ok(h.Engine.Answer("conn-Jana", 1, 1));
        h.Advance(15);
        h.Ok(h.Engine.Answer("conn-Pepa", 1, 1));
        Assert.Equal(Phases.Reveal, h.Phase);
        round = h.Admin.Round!;
        Assert.Equal(new RoundResult(a, 1, true, 50, 50, 75, 2, 165, 1, 1), round[0]);
        Assert.Equal(new RoundResult(b, 1, true, 100, 0, 100, 1, 100, 2, 2), round[1]);

        // Round 3: Pepa wrong, Jana correct at 0 s.
        h.Advance(13 + 10);
        h.Ok(h.Engine.Answer("conn-Pepa", 2, 0));
        h.Ok(h.Engine.Answer("conn-Jana", 2, 2));
        round = h.Admin.Round!;
        Assert.Equal(new RoundResult(a, 0, false, 0, 0, 0, 0, 165, 2, 1), round[0]);
        Assert.Equal(new RoundResult(b, 2, true, 100, 50, 150, 2, 250, 1, 2), round[1]);

        Assert.Equal(new PlayerInfo(a, "Pepa", 0, true, true, 165, 2, 0, 2, 2), h.Player(a));
        Assert.Equal(new PlayerInfo(b, "Jana", 1, true, true, 250, 1, 2, 2, 2), h.Player(b));
        Assert.Equal([1, 0, 1, 0], h.Admin.Question!.AnswerCounts);

        // Round 4: nobody answers -> Jana's streak resets.
        h.Advance(13 + 10 + 30);
        Assert.Equal(Phases.Reveal, h.Phase);
        Assert.Equal(0, h.Player(b).Streak);
        Assert.Equal(2, h.Player(b).BestStreak);
        Assert.Equal(250, h.Player(b).Total);
    }

    [Fact]
    public void Equal_totals_share_rank_and_order_stays_by_join()
    {
        var h = new GameHarness().WithSession();
        var a = h.Join("Pepa").Id;
        var b = h.Join("Jana").Id;
        var c = h.Join("Kuba").Id;
        Assert.All(h.Admin.Players, p => Assert.Equal(1, p.Rank));
        h.Ok(h.Engine.Start());
        h.Advance(10);
        h.Ok(h.Engine.Answer("conn-Kuba", 0, 0));
        h.Ok(h.Engine.Answer("conn-Jana", 0, 0));
        h.Ok(h.Engine.Answer("conn-Pepa", 0, 3));
        var players = h.Admin.Players;
        Assert.Equal([a, b, c], players.Select(p => p.Id));
        Assert.Equal([3, 1, 1], players.Select(p => p.Rank));
        Assert.Equal([3, 1, 1], h.Admin.Round!.Select(r => r.PreviousRank));
    }

    [Fact]
    public void Skip_behaves_like_the_timer_in_every_phase()
    {
        var h = new GameHarness().WithSession(GameHarness.MakeQuiz(1));
        h.Join("Pepa");
        h.Ok(h.Engine.Start());
        h.Advance(1);
        h.Ok(h.Engine.Skip());
        Assert.Equal(Phases.Answering, h.Phase);
        Assert.Equal(h.NowMs + 30_000, h.Admin.Deadline);
        h.Advance(1);
        h.Ok(h.Engine.Skip());
        Assert.Equal(Phases.Reveal, h.Phase);
        Assert.NotNull(h.Admin.Round);
        Assert.Equal(h.NowMs + 3_000, h.Admin.Deadline);
        h.Ok(h.Engine.Skip());
        Assert.Equal(Phases.Scores, h.Phase);
        Assert.Equal(h.NowMs + 10_000, h.Admin.Deadline);
        h.Ok(h.Engine.Skip());
        Assert.Equal(Phases.Finished, h.Phase);
        Assert.Equal(ErrorCodes.BadPhase, h.Engine.Skip().Error);
    }

    [Fact]
    public void Skip_from_scores_moves_to_next_question()
    {
        var h = new GameHarness().WithSession();
        h.Join("Pepa");
        h.Ok(h.Engine.Start());
        for (var i = 0; i < 4; i++) h.Ok(h.Engine.Skip());
        Assert.Equal(Phases.Question, h.Phase);
        Assert.Equal(1, h.Admin.Question!.Index);
    }

    [Fact]
    public void Old_timer_after_skip_changes_nothing()
    {
        var h = new GameHarness().WithSession();
        h.Join("Pepa");
        h.Ok(h.Engine.Start());
        h.Advance(5);
        h.Ok(h.Engine.Skip());
        h.Advance(5);
        Assert.Equal(Phases.Answering, h.Phase);
        h.Advance(24.9);
        Assert.Equal(Phases.Answering, h.Phase);
        h.Advance(0.1);
        Assert.Equal(Phases.Reveal, h.Phase);
    }

    [Fact]
    public void FinishNow_from_reveal_keeps_round_points()
    {
        var h = new GameHarness().WithSession(GameHarness.MakeQuiz(3));
        var a = h.Join("Pepa").Id;
        h.Ok(h.Engine.Start());
        h.Advance(10);
        h.Ok(h.Engine.Answer("conn-Pepa", 0, 0));
        h.Advance(3 + 10 + 10);
        h.Ok(h.Engine.Answer("conn-Pepa", 1, 1));
        Assert.Equal(Phases.Reveal, h.Phase);
        h.Advance(3 + 10 + 10);
        Assert.Equal(Phases.Answering, h.Phase);
        var before = h.Player(a);
        Assert.Equal(250, before.Total);

        h.Ok(h.Engine.Answer("conn-Pepa", 2, 2));
        Assert.Equal(Phases.Reveal, h.Phase);
        h.Ok(h.Engine.FinishNow());
        Assert.Equal(Phases.Finished, h.Phase);
        Assert.Equal(450, h.Player(a).Total);
    }

    [Fact]
    public void FinishNow_in_answering_keeps_total_and_streak()
    {
        var h = new GameHarness().WithSession(GameHarness.MakeQuiz(3));
        var a = h.Join("Pepa").Id;
        h.Join("Jana");
        h.Ok(h.Engine.Start());
        h.Advance(10);
        h.Ok(h.Engine.Answer("conn-Pepa", 0, 0));
        h.Advance(30 + 3 + 10 + 10);
        Assert.Equal(Phases.Answering, h.Phase);
        h.Ok(h.Engine.Answer("conn-Pepa", 1, 1));
        var before = h.Player(a);

        h.Ok(h.Engine.FinishNow());
        var state = h.Admin;
        Assert.Equal(Phases.Finished, state.Phase);
        Assert.Null(state.Deadline);
        var after = state.Players.Single(p => p.Id == a);
        Assert.Equal(before.Total, after.Total);
        Assert.Equal(before.Streak, after.Streak);
        Assert.False(after.Answered);

        var count = h.Publisher.Broadcasts.Count;
        h.Advance(600);
        Assert.Equal(count, h.Publisher.Broadcasts.Count);
    }

    [Fact]
    public void Admin_commands_check_errors_in_order()
    {
        var h = new GameHarness();
        Assert.Equal(ErrorCodes.NoSession, h.Engine.Start().Error);
        Assert.Equal(ErrorCodes.NoSession, h.Engine.Skip().Error);
        Assert.Equal(ErrorCodes.NoSession, h.Engine.FinishNow().Error);
        Assert.Equal(ErrorCodes.NoSession, h.Engine.CloseSession().Error);
        Assert.Equal(ErrorCodes.NoSession, h.Engine.Kick("NOPE").Error);

        h.WithSession();
        Assert.Equal(ErrorCodes.NoPlayers, h.Engine.Start().Error);
        Assert.Equal(ErrorCodes.BadPhase, h.Engine.Skip().Error);
        Assert.Equal(ErrorCodes.BadPhase, h.Engine.FinishNow().Error);
        h.Join("Pepa");
        h.Ok(h.Engine.Start());
        Assert.Equal(ErrorCodes.BadPhase, h.Engine.Start().Error);
        Assert.Equal(ErrorCodes.BadPhase, h.Engine.Kick("NOPE").Error);
        h.Ok(h.Engine.FinishNow());
        Assert.Equal(ErrorCodes.BadPhase, h.Engine.FinishNow().Error);
        Assert.Equal(ErrorCodes.BadPhase, h.Engine.Start().Error);
    }

    [Fact]
    public void CloseSession_sends_none_to_admin_and_every_player()
    {
        var h = new GameHarness().WithSession();
        var a = h.Join("Pepa").Id;
        var b = h.Join("Jana").Id;
        h.Engine.ConnectionClosed("conn-Jana");
        h.Ok(h.Engine.Start());

        h.Ok(h.Engine.CloseSession());
        var last = h.Publisher.Last;
        Assert.Equal(Phases.None, last.Admin.Phase);
        Assert.Equal(new[] { a, b }.Order(), last.Players.Keys.Order());
        foreach (var state in last.Players.Values.Append(last.Admin))
        {
            Assert.Equal(Phases.None, state.Phase);
            Assert.Null(state.Code);
            Assert.Null(state.Quiz);
            Assert.Null(state.PhaseStartedAt);
            Assert.Null(state.Deadline);
            Assert.Empty(state.Players);
            Assert.Null(state.Question);
            Assert.Null(state.Round);
            Assert.Null(state.Me);
        }

        Assert.Null(h.Engine.GetPlayerState(a));
        Assert.Equal(Phases.None, h.Phase);
        var count = h.Publisher.Broadcasts.Count;
        h.Advance(600);
        Assert.Equal(count, h.Publisher.Broadcasts.Count);

        h.Ok(h.Engine.CreateSession(GameHarness.MakeQuiz()));
        Assert.Equal(Phases.Lobby, h.Phase);
        Assert.Equal(ErrorCodes.SessionExists, h.Engine.CreateSession(GameHarness.MakeQuiz()).Error);
    }

    [Fact]
    public void Late_joiner_first_round_previous_rank_equals_rank()
    {
        var h = new GameHarness().WithSession();
        var a = h.Join("Pepa").Id;
        h.Ok(h.Engine.Start());
        h.Advance(10);
        h.Ok(h.Engine.Answer("conn-Pepa", 0, 0));
        var b = h.Join("Jana").Id;
        h.Advance(3 + 10 + 10);
        h.Ok(h.Engine.Answer("conn-Pepa", 1, 0));
        h.Ok(h.Engine.Answer("conn-Jana", 1, 1));
        var round = h.Admin.Round!;
        Assert.Equal((a, 1, 1), (round[0].PlayerId, round[0].Rank, round[0].PreviousRank));
        Assert.Equal((b, 1, 1), (round[1].PlayerId, round[1].Rank, round[1].PreviousRank));
    }

    [Fact]
    public void FinishNow_in_question_keeps_total_and_streak()
    {
        var h = new GameHarness().WithSession(GameHarness.MakeQuiz(3));
        var a = h.Join("Pepa").Id;
        h.Ok(h.Engine.Start());
        h.Advance(10);
        h.Ok(h.Engine.Answer("conn-Pepa", 0, 0));
        h.Advance(3 + 10);
        Assert.Equal(Phases.Question, h.Phase);
        var before = h.Player(a);

        h.Ok(h.Engine.FinishNow());
        var after = h.Player(a);
        Assert.Equal(Phases.Finished, h.Phase);
        Assert.Equal((100, 1, 1), (after.Total, after.Streak, after.BestStreak));
        Assert.Equal((before.Total, before.Streak), (after.Total, after.Streak));
    }

    [Fact]
    public void Answer_at_or_after_deadline_is_bad_phase_even_if_timer_is_late()
    {
        var time = new ManualTimeProvider(GameHarness.T0);
        var engine = new Kviz.Web.Game.GameEngine(time, Microsoft.Extensions.Options.Options.Create(new GameOptions()), new FakePublisher());
        engine.CreateSession(GameHarness.MakeQuiz());
        var code = engine.GetAdminState().Code!;
        engine.Join(code, "Pepa", "c1");
        engine.Join(code, "Jana", "c2");
        engine.Start();
        time.Now += TimeSpan.FromSeconds(10);
        time.FireLast();
        Assert.Equal(Phases.Answering, engine.GetAdminState().Phase);

        time.Now += TimeSpan.FromSeconds(30) - TimeSpan.FromMilliseconds(1);
        Assert.True(engine.Answer("c1", 0, 0).Ok);
        time.Now += TimeSpan.FromMilliseconds(1);
        Assert.Equal(ErrorCodes.BadPhase, engine.Answer("c2", 0, 0).Error);
        Assert.Equal(ErrorCodes.NotAttached, engine.Answer("ghost", 0, 0).Error);
        Assert.Equal(Phases.Answering, engine.GetAdminState().Phase);
    }

    [Fact]
    public void Stale_timer_callbacks_are_ignored()
    {
        var time = new ManualTimeProvider(GameHarness.T0);
        var engine = new Kviz.Web.Game.GameEngine(time, Microsoft.Extensions.Options.Options.Create(new GameOptions()), new FakePublisher());
        engine.CreateSession(GameHarness.MakeQuiz());
        engine.Join(engine.GetAdminState().Code!, "Pepa", "c1");
        engine.Start();
        var oldQuestionTimer = time.Timers[^1];

        // Skip leaves the old question timer behind; firing it must not skip answering.
        engine.Skip();
        oldQuestionTimer.Fire();
        Assert.Equal(Phases.Answering, engine.GetAdminState().Phase);

        // A timer of a closed session must not drive the next session.
        engine.CloseSession();
        engine.CreateSession(GameHarness.MakeQuiz());
        engine.Join(engine.GetAdminState().Code!, "Jana", "c2");
        engine.Start();
        oldQuestionTimer.Fire();
        time.Timers[^2].Fire();
        Assert.Equal(Phases.Question, engine.GetAdminState().Phase);
    }

    [Fact]
    public void CreateSession_issues_a_code_from_the_alphabet()
    {
        var h = new GameHarness().WithSession();
        Assert.Matches("^[ABCDEFGHJKLMNPQRSTUVWXYZ23456789]{8}$", h.Code);
        Assert.Equal(new QuizInfo("testovaci", "Testovací kvíz", 2), h.Admin.Quiz);
        Assert.Equal(Phases.Lobby, h.Publisher.Last.Admin.Phase);
    }
}
