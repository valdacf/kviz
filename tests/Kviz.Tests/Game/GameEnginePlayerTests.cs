using Kviz.Web.Contracts;

namespace Kviz.Tests.Game;

public sealed class GameEnginePlayerTests
{
    [Fact]
    public void Peek_checks_code_and_phase_without_broadcasting()
    {
        var h = new GameHarness();
        Assert.Equal(new PeekResult(false, ErrorCodes.BadCode, null), h.Engine.Peek("ABCDEFGH"));

        h.WithSession();
        var code = h.Code;
        var count = h.Publisher.Broadcasts.Count;
        Assert.Equal(new PeekResult(false, ErrorCodes.BadCode, null), h.Engine.Peek("ZZZZZZZZ"));
        Assert.Equal(new PeekResult(true, null, "Testovací kvíz"), h.Engine.Peek(code));
        Assert.Equal(new PeekResult(true, null, "Testovací kvíz"), h.Engine.Peek(code.ToLowerInvariant()));
        Assert.Equal(count, h.Publisher.Broadcasts.Count);

        h.Join("Pepa");
        h.Ok(h.Engine.Start());
        h.Ok(h.Engine.FinishNow());
        count = h.Publisher.Broadcasts.Count;
        Assert.Equal(new PeekResult(false, ErrorCodes.GameOver, null), h.Engine.Peek(code));
        Assert.Equal(count, h.Publisher.Broadcasts.Count);
    }

    [Fact]
    public void Join_rejects_bad_code_even_without_session()
    {
        var h = new GameHarness();
        Assert.Equal(ErrorCodes.BadCode, h.Engine.Join("ABCDEFGH", "Pepa", "c1").Error);
        h.WithSession();
        Assert.Equal(ErrorCodes.BadCode, h.Engine.Join("ZZZZZZZZ", "", "c1").Error);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("12345678901234567")]
    public void Join_rejects_invalid_nickname(string nickname)
    {
        var h = new GameHarness().WithSession();
        var result = h.Engine.Join(h.Code, nickname, "c1");
        Assert.Equal(new JoinResult(false, ErrorCodes.NicknameInvalid, null, null), result);
    }

    [Fact]
    public void Join_normalizes_whitespace_and_accepts_16_chars()
    {
        var h = new GameHarness().WithSession();
        var pepa = h.Join("  Pepa \t  Novák ");
        Assert.Equal("Pepa Novák", h.Player(pepa.Id).Nickname);
        Assert.Matches("^[ABCDEFGHJKLMNPQRSTUVWXYZ23456789]{8}$", pepa.Id);
        Assert.Matches("^[0-9a-f]{32}$", pepa.Secret);

        var longOne = h.Join("1234567890123456");
        Assert.Equal("1234567890123456", h.Player(longOne.Id).Nickname);
        Assert.True(h.Engine.Join(h.Code.ToLowerInvariant(), "Jana", "c9").Ok);
    }

    [Fact]
    public void Join_publishes_and_marks_player_connected()
    {
        var h = new GameHarness().WithSession();
        var count = h.Publisher.Broadcasts.Count;
        var pepa = h.Join("Pepa");
        Assert.Equal(count + 1, h.Publisher.Broadcasts.Count);
        Assert.Equal(new PlayerInfo(pepa.Id, "Pepa", 0, true, false, 0, 1, 0, 0, 0), h.Publisher.Last.Admin.Players.Single());
        Assert.Equal(new MeView(pepa.Id, "Pepa", 0, null), h.Publisher.Last.Players[pepa.Id].Me);
    }

    [Fact]
    public void Join_with_connected_nickname_is_taken()
    {
        var h = new GameHarness().WithSession();
        h.Join("Pepa");
        Assert.Equal(new JoinResult(false, ErrorCodes.NicknameTaken, null, null), h.Engine.Join(h.Code, " pEPA ", "c2"));
    }

    [Fact]
    public void Join_takes_over_disconnected_player()
    {
        var h = new GameHarness().WithSession();
        var pepa = h.Join("Pepa");
        h.Join("Jana");
        h.Ok(h.Engine.Start());
        h.Advance(10);
        h.Ok(h.Engine.Answer("conn-Pepa", 0, 0));
        h.Engine.ConnectionClosed("conn-Pepa");
        Assert.False(h.Player(pepa.Id).Connected);
        h.Advance(30);
        Assert.Equal(100, h.Player(pepa.Id).Total);

        var result = h.Engine.Join(h.Code, "PEPA", "conn-new");
        Assert.True(result.Ok);
        Assert.Equal(pepa.Id, result.PlayerId);
        Assert.NotEqual(pepa.Secret, result.Secret);
        var player = h.Player(pepa.Id);
        Assert.True(player.Connected);
        Assert.Equal(100, player.Total);
        Assert.Equal(1, player.Streak);
        Assert.Equal(2, h.Admin.Players.Count);
        Assert.Equal(ErrorCodes.UnknownPlayer, h.Engine.AttachPlayer(h.Code, pepa.Id, pepa.Secret, "c3").Error);
        h.Ok(h.Engine.AttachPlayer(h.Code, pepa.Id, result.Secret!, "c3"));
    }

    [Fact]
    public void Ninth_player_gets_game_full_but_takeover_still_works()
    {
        var h = new GameHarness().WithSession();
        for (var i = 1; i <= 8; i++) h.Join("Hrac" + i);
        Assert.Equal(new JoinResult(false, ErrorCodes.GameFull, null, null), h.Engine.Join(h.Code, "Devaty", "c9"));
        Assert.Equal(ErrorCodes.NicknameTaken, h.Engine.Join(h.Code, "Hrac3", "c9").Error);

        h.Engine.ConnectionClosed("conn-Hrac3");
        Assert.True(h.Engine.Join(h.Code, "hrac3", "c9").Ok);
        Assert.Equal(8, h.Admin.Players.Count);
    }

    [Fact]
    public void Join_in_finished_is_game_over_and_checked_before_nickname()
    {
        var h = new GameHarness().WithSession();
        h.Join("Pepa");
        h.Ok(h.Engine.Start());
        h.Ok(h.Engine.FinishNow());
        Assert.Equal(ErrorCodes.GameOver, h.Engine.Join(h.Code, "", "c2").Error);
        Assert.Equal(ErrorCodes.GameOver, h.Engine.Join(h.Code, "Jana", "c2").Error);
    }

    [Fact]
    public void Late_joiner_during_answering_can_answer()
    {
        var h = new GameHarness().WithSession();
        h.Join("Pepa");
        h.Ok(h.Engine.Start());
        h.Advance(10 + 6);
        var jana = h.Join("Jana");
        Assert.False(h.Player(jana.Id).Answered);
        h.Ok(h.Engine.Answer("conn-Jana", 0, 0));
        h.Ok(h.Engine.Answer("conn-Pepa", 0, 1));
        Assert.Equal(Phases.Reveal, h.Phase);
        var round = h.Admin.Round!.Single(r => r.PlayerId == jana.Id);
        Assert.Equal(80, round.BasePoints);
    }

    [Fact]
    public void Player_joined_during_reveal_is_not_in_that_round_but_plays_the_next()
    {
        var h = new GameHarness().WithSession();
        h.Join("Pepa");
        h.Ok(h.Engine.Start());
        h.Advance(10);
        h.Ok(h.Engine.Answer("conn-Pepa", 0, 0));
        var jana = h.Join("Jana");
        Assert.Single(h.Admin.Round!);
        Assert.Null(h.Engine.GetPlayerState(jana.Id)!.Me!.Choice);
        h.Advance(3);
        Assert.Single(h.Admin.Round!);
        h.Advance(10 + 10 + 30);
        Assert.Equal(Phases.Reveal, h.Phase);
        Assert.Equal(2, h.Admin.Round!.Count);
    }

    [Fact]
    public void AttachPlayer_checks_code_then_identity()
    {
        var h = new GameHarness();
        Assert.Equal(ErrorCodes.BadCode, h.Engine.AttachPlayer("ABCDEFGH", "X", "Y", "c1").Error);
        h.WithSession();
        var pepa = h.Join("Pepa");
        Assert.Equal(ErrorCodes.BadCode, h.Engine.AttachPlayer("ZZZZZZZZ", pepa.Id, pepa.Secret, "c1").Error);
        Assert.Equal(ErrorCodes.UnknownPlayer, h.Engine.AttachPlayer(h.Code, pepa.Id, "0000", "c1").Error);
        Assert.Equal(ErrorCodes.UnknownPlayer, h.Engine.AttachPlayer(h.Code, "NOPE2345", pepa.Secret, "c1").Error);
    }

    [Fact]
    public void Connection_tracking_follows_attach_and_close()
    {
        var h = new GameHarness().WithSession();
        var pepa = h.Join("Pepa", "c1");
        h.Engine.ConnectionClosed("c1");
        Assert.False(h.Player(pepa.Id).Connected);
        Assert.False(h.Publisher.Last.Admin.Players.Single().Connected);

        var count = h.Publisher.Broadcasts.Count;
        h.Ok(h.Engine.AttachPlayer(h.Code.ToLowerInvariant(), pepa.Id, pepa.Secret, "c2"));
        Assert.Equal(count + 1, h.Publisher.Broadcasts.Count);
        Assert.True(h.Player(pepa.Id).Connected);

        h.Ok(h.Engine.AttachPlayer(h.Code, pepa.Id, pepa.Secret, "c3"));
        h.Engine.ConnectionClosed("c2");
        Assert.True(h.Player(pepa.Id).Connected);
        h.Engine.ConnectionClosed("c3");
        Assert.False(h.Player(pepa.Id).Connected);

        count = h.Publisher.Broadcasts.Count;
        h.Engine.ConnectionClosed("unknown");
        Assert.Equal(count, h.Publisher.Broadcasts.Count);
    }

    [Fact]
    public void A_connection_belongs_to_at_most_one_player()
    {
        var h = new GameHarness().WithSession();
        var pepa = h.Join("Pepa", "c1");
        var jana = h.Join("Jana", "c2");
        h.Ok(h.Engine.AttachPlayer(h.Code, jana.Id, jana.Secret, "c1"));
        Assert.False(h.Player(pepa.Id).Connected);
        h.Engine.ConnectionClosed("c2");
        Assert.True(h.Player(jana.Id).Connected);
    }

    [Fact]
    public void Kick_only_in_lobby_and_notifies_publisher()
    {
        var h = new GameHarness().WithSession();
        var pepa = h.Join("Pepa");
        var jana = h.Join("Jana");
        Assert.Equal(ErrorCodes.UnknownPlayer, h.Engine.Kick("NOPE2345").Error);

        h.Ok(h.Engine.Kick(pepa.Id));
        Assert.Equal([pepa.Id], h.Publisher.KickedIds);
        Assert.Equal([jana.Id], h.Publisher.Last.Admin.Players.Select(p => p.Id));
        Assert.Null(h.Engine.GetPlayerState(pepa.Id));
        Assert.Equal(ErrorCodes.UnknownPlayer, h.Engine.AttachPlayer(h.Code, pepa.Id, pepa.Secret, "c5").Error);
        Assert.Equal(ErrorCodes.NotAttached, h.Engine.Answer("conn-Pepa", 0, 0).Error);

        h.Ok(h.Engine.Start());
        Assert.Equal(ErrorCodes.BadPhase, h.Engine.Kick(jana.Id).Error);
        Assert.Single(h.Publisher.KickedIds);
    }

    [Fact]
    public void Avatar_is_lowest_free_index_and_freed_by_kick()
    {
        var h = new GameHarness().WithSession();
        var a = h.Join("A");
        var b = h.Join("B");
        var c = h.Join("C");
        Assert.Equal([0, 1, 2], h.Admin.Players.Select(p => p.Avatar));
        h.Ok(h.Engine.Kick(b.Id));
        var d = h.Join("D");
        Assert.Equal(1, h.Player(d.Id).Avatar);
        Assert.Equal([a.Id, c.Id, d.Id], h.Admin.Players.Select(p => p.Id));
        Assert.Equal(3, h.Player(h.Join("E").Id).Avatar);
    }

    [Fact]
    public void Answer_errors()
    {
        var h = new GameHarness();
        Assert.Equal(ErrorCodes.NoSession, h.Engine.Answer("c1", 0, 0).Error);
        h.WithSession();
        h.Join("Pepa");
        h.Join("Jana");
        Assert.Equal(ErrorCodes.NotAttached, h.Engine.Answer("ghost", 0, 0).Error);
        Assert.Equal(ErrorCodes.BadPhase, h.Engine.Answer("conn-Pepa", 0, 0).Error);
        h.Ok(h.Engine.Start());
        Assert.Equal(ErrorCodes.BadPhase, h.Engine.Answer("conn-Pepa", 0, 0).Error);
        h.Advance(10);
        Assert.Equal(ErrorCodes.StaleQuestion, h.Engine.Answer("conn-Pepa", 1, 0).Error);
        Assert.Equal(ErrorCodes.BadChoice, h.Engine.Answer("conn-Pepa", 0, 4).Error);
        Assert.Equal(ErrorCodes.BadChoice, h.Engine.Answer("conn-Pepa", 0, -1).Error);
        h.Ok(h.Engine.Answer("conn-Pepa", 0, 3));
        Assert.Equal(ErrorCodes.AlreadyAnswered, h.Engine.Answer("conn-Pepa", 0, 0).Error);
        Assert.Equal(3, h.Engine.GetPlayerState(h.Admin.Players[0].Id)!.Me!.Choice);
    }

    [Fact]
    public void Answer_error_order_is_binding()
    {
        var h = new GameHarness().WithSession();
        h.Join("Pepa");
        h.Join("Jana");
        Assert.Equal(ErrorCodes.NotAttached, h.Engine.Answer("ghost", 5, 9).Error);
        h.Ok(h.Engine.Start());
        Assert.Equal(ErrorCodes.BadPhase, h.Engine.Answer("conn-Pepa", 5, 9).Error);
        h.Advance(10);
        Assert.Equal(ErrorCodes.StaleQuestion, h.Engine.Answer("conn-Pepa", 1, 9).Error);
        h.Ok(h.Engine.Answer("conn-Pepa", 0, 0));
        Assert.Equal(ErrorCodes.BadChoice, h.Engine.Answer("conn-Pepa", 0, 9).Error);
        Assert.Equal(ErrorCodes.StaleQuestion, h.Engine.Answer("conn-Pepa", 1, 0).Error);
    }

    [Fact]
    public void Answer_from_disconnected_connection_is_not_attached()
    {
        var h = new GameHarness().WithSession();
        h.Join("Pepa");
        h.Join("Jana");
        h.Ok(h.Engine.Start());
        h.Advance(10);
        h.Engine.ConnectionClosed("conn-Jana");
        Assert.Equal(ErrorCodes.NotAttached, h.Engine.Answer("conn-Jana", 0, 0).Error);
    }

    [Fact]
    public void Answer_survives_disconnect_and_counts()
    {
        var h = new GameHarness().WithSession();
        var pepa = h.Join("Pepa");
        h.Join("Jana");
        h.Ok(h.Engine.Start());
        h.Advance(10);
        h.Ok(h.Engine.Answer("conn-Pepa", 0, 0));
        h.Engine.ConnectionClosed("conn-Pepa");
        h.Advance(30);
        Assert.Equal(Phases.Reveal, h.Phase);
        Assert.Equal(100, h.Player(pepa.Id).Total);
    }
}
