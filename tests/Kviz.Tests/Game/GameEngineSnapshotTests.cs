using Kviz.Web.Contracts;

namespace Kviz.Tests.Game;

public sealed class GameEngineSnapshotTests
{
    // Plays a whole 3-question game with answers, a late joiner and a reconnect.
    private static (GameHarness H, List<GameState> Pulled) PlayWholeGame()
    {
        var h = new GameHarness().WithSession(GameHarness.MakeQuiz(3));
        var pulled = new List<GameState>();
        var pepa = h.Join("Pepa");
        var jana = h.Join("Jana");
        var kuba = h.Join("Kuba");
        h.Ok(h.Engine.Start());

        for (var q = 0; q < 3; q++)
        {
            pulled.Add(h.Engine.GetPlayerState(pepa.Id)!);
            h.Advance(10);
            h.Advance(2);
            h.Ok(h.Engine.Answer("conn-Pepa", q, q));
            pulled.Add(h.Engine.GetPlayerState(pepa.Id)!);
            pulled.Add(h.Engine.GetPlayerState(jana.Id)!);
            pulled.Add(h.Engine.GetAdminState());
            if (q == 1) h.Join("Late");
            h.Advance(3);
            h.Engine.ConnectionClosed("conn-Kuba");
            h.Ok(h.Engine.AttachPlayer(h.Code, kuba.Id, kuba.Secret, "conn-Kuba"));
            h.Ok(h.Engine.Answer("conn-Jana", q, (q + 1) % 4));
            h.Advance(25);
            pulled.Add(h.Engine.GetPlayerState(pepa.Id)!);
            h.Advance(3 + 10);
        }

        Assert.Equal(Phases.Finished, h.Phase);
        return (h, pulled);
    }

    private static IEnumerable<(GameState State, string? PlayerId)> AllSnapshots(GameHarness h, List<GameState> pulled) =>
        h.Publisher.Broadcasts.SelectMany(b =>
                b.Players.Select(p => (p.Value, (string?)p.Key)).Append((b.Admin, null)))
            .Concat(pulled.Select(s => (s, s.Me?.Id)));

    [Fact]
    public void Anti_cheat_rules_hold_for_every_snapshot()
    {
        var (h, pulled) = PlayWholeGame();
        var snapshots = AllSnapshots(h, pulled).ToList();
        Assert.Contains(snapshots, s => s.State.Phase == Phases.Question);
        Assert.Contains(snapshots, s => s.State.Phase == Phases.Answering && s.State.Me?.Choice is not null);

        foreach (var (state, playerId) in snapshots)
        {
            switch (state.Phase)
            {
                case Phases.Lobby:
                case Phases.Finished:
                    Assert.Null(state.Question);
                    Assert.Null(state.Round);
                    Assert.Null(state.Me?.Choice);
                    break;
                case Phases.Question:
                    Assert.Null(state.Question!.Answers);
                    Assert.Null(state.Question.CorrectIndex);
                    Assert.Null(state.Question.AnswerCounts);
                    Assert.Null(state.Round);
                    Assert.Null(state.Me?.Choice);
                    Assert.All(state.Players, p => Assert.False(p.Answered));
                    break;
                case Phases.Answering:
                    Assert.NotNull(state.Question!.Answers);
                    Assert.Null(state.Question.CorrectIndex);
                    Assert.Null(state.Question.AnswerCounts);
                    Assert.Null(state.Round);
                    if (playerId is null)
                    {
                        Assert.Null(state.Me);
                    }
                    else
                    {
                        Assert.Equal(playerId, state.Me!.Id);
                        var answered = state.Players.Single(p => p.Id == playerId).Answered;
                        Assert.Equal(answered, state.Me.Choice is not null);
                    }
                    break;
                case Phases.Reveal:
                case Phases.Scores:
                    Assert.NotNull(state.Question!.CorrectIndex);
                    Assert.NotNull(state.Question.AnswerCounts);
                    Assert.NotNull(state.Round);
                    break;
            }

            if (state.Phase != Phases.Answering && state.Phase != Phases.Reveal && state.Phase != Phases.Scores)
                Assert.All(state.Players, p => Assert.False(p.Answered));
            if (state.Phase is Phases.Question or Phases.Answering or Phases.Reveal or Phases.Scores)
                Assert.NotNull(state.Deadline);
            if (playerId is null) Assert.Null(state.Me);
            Assert.Equal(state.Phase != Phases.None, state.Code is not null);
            Assert.Equal(state.Phase != Phases.None, state.PhaseStartedAt is not null);
        }
    }

    [Fact]
    public void Player_sees_only_own_choice_during_answering()
    {
        var h = new GameHarness().WithSession();
        var pepa = h.Join("Pepa");
        var jana = h.Join("Jana");
        h.Join("Kuba");
        h.Ok(h.Engine.Start());
        h.Advance(10);
        h.Ok(h.Engine.Answer("conn-Pepa", 0, 2));
        var last = h.Publisher.Last;
        Assert.Equal(2, last.Players[pepa.Id].Me!.Choice);
        Assert.Null(last.Players[jana.Id].Me!.Choice);
        Assert.Equal([true, false, false], last.Admin.Players.Select(p => p.Answered));
        Assert.Equal(["A", "B", "C", "D"], last.Admin.Question!.Answers);

        h.Ok(h.Engine.Answer("conn-Jana", 0, 0));
        h.Ok(h.Engine.Answer("conn-Kuba", 0, 0));
        last = h.Publisher.Last;
        Assert.Equal(Phases.Reveal, last.Admin.Phase);
        Assert.Equal(2, last.Players[pepa.Id].Me!.Choice);
        Assert.Equal(0, last.Players[jana.Id].Me!.Choice);
        Assert.Equal(0, last.Admin.Question!.CorrectIndex);
        Assert.Equal([2, 0, 1, 0], last.Admin.Question.AnswerCounts);
        h.Advance(3);
        Assert.Equal(2, h.Engine.GetPlayerState(pepa.Id)!.Me!.Choice);
        Assert.NotNull(h.Admin.Round);
    }

    [Fact]
    public void Question_view_carries_image_url_and_index()
    {
        var h = new GameHarness().WithSession();
        h.Join("Pepa");
        h.Ok(h.Engine.Start());
        Assert.Equal(new QuestionView(0, "Otázka 1", "/media/testovaci/obrazek.jpg", null, null, null, null, QuestionKinds.Choice), h.Admin.Question);
        for (var i = 0; i < 4; i++) h.Ok(h.Engine.Skip());
        Assert.Equal(new QuestionView(1, "Otázka 2", null, null, null, null, null, QuestionKinds.Choice), h.Admin.Question);
    }

    [Fact]
    public void Seq_grows_strictly_across_broadcasts_and_pulls()
    {
        var h = new GameHarness();
        var seqs = new List<long> { h.Engine.GetAdminState().Seq };
        var start = h.Publisher.Broadcasts.Count;
        h.WithSession();
        var pepa = h.Join("Pepa");
        seqs.Add(h.Engine.GetPlayerState(pepa.Id)!.Seq);
        h.Ok(h.Engine.Start());
        seqs.Add(h.Engine.GetAdminState().Seq);
        h.Advance(10);
        h.Ok(h.Engine.Answer("conn-Pepa", 0, 0));
        seqs.Add(h.Engine.GetPlayerState(pepa.Id)!.Seq);
        h.Ok(h.Engine.CloseSession());
        seqs.Add(h.Engine.GetAdminState().Seq);

        var all = h.Publisher.Broadcasts.Select(b => b.Admin.Seq).Concat(seqs).Order().ToList();
        Assert.Equal(all.Count, all.Distinct().Count());
        foreach (var b in h.Publisher.Broadcasts)
            Assert.All(b.Players.Values, p => Assert.Equal(b.Admin.Seq, p.Seq));
        var broadcastSeqs = h.Publisher.Broadcasts.Select(b => b.Admin.Seq).ToList();
        Assert.Equal(broadcastSeqs.Order(), broadcastSeqs);
        Assert.True(seqs.Zip(seqs.Skip(1)).All(p => p.First < p.Second));
    }

    [Fact]
    public void Server_now_reflects_the_time_provider()
    {
        var h = new GameHarness().WithSession();
        h.Advance(1.5);
        Assert.Equal(h.NowMs, h.Admin.ServerNow);
        Assert.Equal(h.NowMs - 1_500, h.Admin.PhaseStartedAt);
    }

    [Fact]
    public void None_state_without_session()
    {
        var h = new GameHarness();
        var state = h.Admin;
        Assert.Equal(new GameState(state.Seq, h.NowMs, Phases.None, null, null, null, null, state.Players, null, null, null), state);
        Assert.Empty(state.Players);
        Assert.Null(h.Engine.GetPlayerState("NOPE2345"));
        Assert.Empty(h.Publisher.Broadcasts);
    }
}
