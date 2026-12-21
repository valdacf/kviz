using System.Text.Json;

namespace Kviz.Tests.Server;

public sealed class HubTests : IAsyncLifetime
{
    private readonly ServerApp _app = new();
    private readonly List<TestClient> _clients = [];

    public Task InitializeAsync()
    {
        _app.WriteQuiz("dve", ServerApp.QuizJson("Dvě otázky", questions: 2));
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        foreach (var client in _clients) await client.DisposeAsync();
        await _app.DisposeAsync();
    }

    private async Task<TestClient> Connect()
    {
        var client = await _app.Connect();
        _clients.Add(client);
        return client;
    }

    private async Task<TestClient> Admin()
    {
        var client = await _app.ConnectAdmin();
        _clients.Add(client);
        return client;
    }

    private async Task<string> CreateSession(TestClient admin, string slug = "dve")
    {
        Assert.True((await admin.Invoke<OpResultDto>("AdminCreateSession", slug)).Ok);
        var lobby = await admin.NextPhase("lobby");
        return lobby.GetProperty("code").GetString()!;
    }

    private async Task<(TestClient Client, JoinResultDto Join)> Join(string code, string nickname)
    {
        var client = await Connect();
        var join = await client.Invoke<JoinResultDto>("PlayerJoin", code, nickname);
        Assert.True(join.Ok, join.Error);
        return (client, join);
    }

    private static void AssertNoSecrets(JsonElement state)
    {
        var phase = state.Phase();
        if (phase is not ("question" or "answering")) return;
        Assert.True(state.IsNull("round"), $"round leaked in {phase}: {state.GetRawText()}");
        var question = state.GetProperty("question");
        Assert.Equal(JsonValueKind.Null, question.GetProperty("correctIndex").ValueKind);
        Assert.Equal(JsonValueKind.Null, question.GetProperty("answerCounts").ValueKind);
        if (phase == "question") Assert.Equal(JsonValueKind.Null, question.GetProperty("answers").ValueKind);
    }

    [Fact]
    public async Task AdminAttach_with_a_wrong_token_is_unauthorized_and_sends_no_state()
    {
        var client = await Connect();

        var result = await client.Invoke<OpResultDto>("AdminAttach", "spatny");
        // A round trip after the failed attach proves no state was queued before its result.
        await client.Invoke<PeekResultDto>("PlayerPeek", "XXXXXXXX");

        Assert.Equal(new OpResultDto(false, "unauthorized"), result);
        Assert.False(client.HasPendingState);
    }

    [Fact]
    public async Task AdminAttach_with_the_right_token_sends_the_none_state()
    {
        var client = await Connect();

        var result = await client.Invoke<OpResultDto>("AdminAttach", ServerApp.Token);
        var state = await client.NextState(_ => true);

        Assert.Equal(new OpResultDto(true, null), result);
        Assert.Equal("none", state.Phase());
        Assert.True(state.IsNull("code"));
        Assert.True(state.IsNull("me"));
        Assert.Empty(state.Players());
    }

    [Theory]
    [InlineData("AdminCreateSession", "dve")]
    [InlineData("AdminStart")]
    [InlineData("AdminSkip")]
    [InlineData("AdminFinishNow")]
    [InlineData("AdminCloseSession")]
    [InlineData("AdminKick", "ABCDEFGH")]
    public async Task Admin_methods_without_attach_are_unauthorized(string method, params object[] args)
    {
        var client = await Connect();

        Assert.Equal(new OpResultDto(false, "unauthorized"), await client.Invoke<OpResultDto>(method, args));
    }

    [Fact]
    public async Task Failed_attach_does_not_grant_the_admin_role()
    {
        var client = await Connect();
        await client.Invoke<OpResultDto>("AdminAttach", "spatny");

        Assert.Equal("unauthorized", (await client.Invoke<OpResultDto>("AdminCreateSession", "dve")).Error);
    }

    [Fact]
    public async Task AdminCreateSession_with_an_unknown_or_invalid_quiz_is_quiz_not_found()
    {
        _app.WriteQuiz("rozbity", "{");
        var admin = await Admin();

        Assert.Equal("quiz_not_found", (await admin.Invoke<OpResultDto>("AdminCreateSession", "neexistuje")).Error);
        Assert.Equal("quiz_not_found", (await admin.Invoke<OpResultDto>("AdminCreateSession", "rozbity")).Error);
        Assert.Equal("quiz_not_found", (await admin.Invoke<OpResultDto>("AdminCreateSession", "../dve")).Error);
    }

    [Fact]
    public async Task AdminCreateSession_twice_is_session_exists()
    {
        var admin = await Admin();
        await CreateSession(admin);

        Assert.Equal("session_exists", (await admin.Invoke<OpResultDto>("AdminCreateSession", "dve")).Error);
    }

    [Fact]
    public async Task Whole_game_runs_from_lobby_to_none()
    {
        var admin = await Admin();
        var code = await CreateSession(admin);
        var (pepa, pepaJoin) = await Join(code, "Pepa");
        var (jana, janaJoin) = await Join(code.ToLowerInvariant() + " ", "Jana");

        Assert.Matches("^[0-9a-f]{32}$", pepaJoin.Secret);
        foreach (var client in new[] { admin, pepa, jana })
        {
            var lobby = await client.NextState(s => s.Phase() == "lobby" && s.Players().Length == 2);
            Assert.Equal(code, lobby.GetProperty("code").GetString());
            var me = client == admin ? null : client == pepa ? pepaJoin.PlayerId : janaJoin.PlayerId;
            Assert.Equal(me, me is null ? null : lobby.GetProperty("me").GetProperty("id").GetString());
            if (me is null) Assert.True(lobby.IsNull("me"));
        }

        Assert.True((await admin.Invoke<OpResultDto>("AdminStart")).Ok);
        for (var index = 0; index < 2; index++)
        {
            var question = await admin.NextPhase("question", index);
            await pepa.NextPhase("question", index);
            _app.AdvanceToDeadline(question.Deadline());

            await admin.NextPhase("answering", index);
            await pepa.NextPhase("answering", index);
            await jana.NextPhase("answering", index);
            Assert.True((await pepa.Invoke<OpResultDto>("PlayerAnswer", index, index % 4)).Ok);
            Assert.True((await jana.Invoke<OpResultDto>("PlayerAnswer", index, 3 - index % 4)).Ok);

            // Both answered, so the reveal comes without moving the clock.
            var reveal = await admin.NextPhase("reveal", index);
            Assert.Equal(index % 4, reveal.GetProperty("question").GetProperty("correctIndex").GetInt32());
            var pepaReveal = await pepa.NextPhase("reveal", index);
            Assert.Equal(index % 4, pepaReveal.GetProperty("me").GetProperty("choice").GetInt32());
            Assert.Equal(2, pepaReveal.GetProperty("round").GetArrayLength());

            Assert.True((await admin.Invoke<OpResultDto>("AdminSkip")).Ok);
            if (index == 1) break; // the last reveal goes straight to the podium
            var scores = await admin.NextPhase("scores", index);
            _app.AdvanceToDeadline(scores.Deadline());
        }

        var finished = await admin.NextPhase("finished");
        Assert.True(finished.IsNull("question"));
        Assert.True(finished.Player(pepaJoin.PlayerId!).GetProperty("total").GetInt32() > 0);
        Assert.Equal(0, finished.Player(janaJoin.PlayerId!).GetProperty("total").GetInt32());
        await pepa.NextPhase("finished");
        await jana.NextPhase("finished");

        Assert.True((await admin.Invoke<OpResultDto>("AdminCloseSession")).Ok);
        foreach (var client in new[] { admin, pepa, jana })
        {
            var none = await client.NextPhase("none");
            Assert.True(none.IsNull("code"));
            Assert.True(none.IsNull("me"));
        }

        foreach (var state in admin.AllStates.Concat(pepa.AllStates).Concat(jana.AllStates)) AssertNoSecrets(state);
        Assert.Contains(pepa.AllStates, s => s.Phase() == "question");
        Assert.Contains(admin.AllStates, s => s.Phase() == "answering");
    }

    [Fact]
    public async Task No_state_before_reveal_carries_the_answer_even_on_attach()
    {
        var admin = await Admin();
        var code = await CreateSession(admin);
        var (pepa, join) = await Join(code, "Pepa");
        Assert.True((await admin.Invoke<OpResultDto>("AdminStart")).Ok);
        var question = await admin.NextPhase("question");

        // Late admin attach and player re-attach in both secret phases.
        var lateAdmin = await Admin();
        var second = await Connect();
        Assert.True((await second.Invoke<OpResultDto>("PlayerAttach", code, join.PlayerId, join.Secret)).Ok);
        await second.NextPhase("question");
        _app.AdvanceToDeadline(question.Deadline());
        await second.NextPhase("answering");
        var third = await Connect();
        Assert.True((await third.Invoke<OpResultDto>("PlayerAttach", code, join.PlayerId, join.Secret)).Ok);
        await third.NextPhase("answering");
        Assert.True((await lateAdmin.Invoke<OpResultDto>("AdminAttach", ServerApp.Token)).Ok);
        await lateAdmin.NextPhase("answering");

        var all = new[] { admin, pepa, lateAdmin, second, third }.SelectMany(c => c.AllStates).ToList();
        Assert.Contains(all, s => s.Phase() == "question");
        Assert.Contains(all, s => s.Phase() == "answering");
        foreach (var state in all) AssertNoSecrets(state);
    }

    [Fact]
    public async Task Reconnected_player_gets_the_original_total_and_admin_sees_the_drop()
    {
        var admin = await Admin();
        var code = await CreateSession(admin);
        var (pepa, join) = await Join(code, "Pepa");
        Assert.True((await admin.Invoke<OpResultDto>("AdminStart")).Ok);
        _app.AdvanceToDeadline((await admin.NextPhase("question")).Deadline());
        await pepa.NextPhase("answering");
        Assert.True((await pepa.Invoke<OpResultDto>("PlayerAnswer", 0, 0)).Ok);
        var reveal = await admin.NextPhase("reveal");
        var total = reveal.Player(join.PlayerId!).GetProperty("total").GetInt32();
        Assert.True(total > 0);

        await pepa.Connection.StopAsync();
        await admin.NextState(s => !s.Player(join.PlayerId!).GetProperty("connected").GetBoolean());

        var again = await Connect();
        Assert.True((await again.Invoke<OpResultDto>("PlayerAttach", code.ToLowerInvariant(), join.PlayerId, join.Secret)).Ok);
        var state = await again.NextState(_ => true);
        Assert.Equal(join.PlayerId, state.GetProperty("me").GetProperty("id").GetString());
        Assert.Equal("reveal", state.Phase());
        Assert.Equal(total, state.Player(join.PlayerId!).GetProperty("total").GetInt32());
        await admin.NextState(s => s.Player(join.PlayerId!).GetProperty("connected").GetBoolean());
    }

    [Fact]
    public async Task PlayerAttach_with_a_wrong_secret_or_code_fails()
    {
        var admin = await Admin();
        var code = await CreateSession(admin);
        var (_, join) = await Join(code, "Pepa");
        var other = await Connect();

        Assert.Equal("unknown_player", (await other.Invoke<OpResultDto>("PlayerAttach", code, join.PlayerId, "0".PadLeft(32, '0'))).Error);
        Assert.Equal("bad_code", (await other.Invoke<OpResultDto>("PlayerAttach", "ZZZZZZZZ", join.PlayerId, join.Secret)).Error);
        Assert.False(other.HasPendingState);
    }

    [Fact]
    public async Task Kicked_player_gets_kicked()
    {
        var admin = await Admin();
        var code = await CreateSession(admin);
        var (pepa, join) = await Join(code, "Pepa");

        Assert.True((await admin.Invoke<OpResultDto>("AdminKick", join.PlayerId)).Ok);

        await pepa.Kicked;
        await admin.NextState(s => s.Phase() == "lobby" && s.Players().Length == 0);
    }

    [Fact]
    public async Task Peek_checks_the_code_without_sending_state()
    {
        var admin = await Admin();
        var peeker = await Connect();

        Assert.Equal(new PeekResultDto(false, "bad_code", null), await peeker.Invoke<PeekResultDto>("PlayerPeek", "ABCDEFGH"));

        var code = await CreateSession(admin);
        var peek = await peeker.Invoke<PeekResultDto>("PlayerPeek", " " + code.ToLowerInvariant());
        Assert.Equal((true, "Dvě otázky"), (peek.Ok, peek.QuizTitle));
        Assert.Equal(["cs"], peek.Languages);

        var (pepa, _) = await Join(code, "Pepa");
        await admin.NextState(s => s.Players().Length == 1);
        Assert.True((await admin.Invoke<OpResultDto>("AdminStart")).Ok);
        await admin.NextPhase("question");
        Assert.True((await admin.Invoke<OpResultDto>("AdminFinishNow")).Ok);
        await admin.NextPhase("finished");
        await pepa.NextPhase("finished");

        Assert.Equal(new PeekResultDto(false, "game_over", null), await peeker.Invoke<PeekResultDto>("PlayerPeek", code));
        Assert.Empty(peeker.AllStates);
    }

    [Fact]
    public async Task Player_role_does_not_grant_admin_methods()
    {
        var admin = await Admin();
        var code = await CreateSession(admin);
        var (pepa, join) = await Join(code, "Pepa");

        foreach (var (method, args) in new (string, object[])[]
                 {
                     ("AdminCreateSession", ["dve"]), ("AdminStart", []), ("AdminSkip", []), ("AdminFinishNow", []),
                     ("AdminCloseSession", []), ("AdminKick", [join.PlayerId!]),
                 })
            Assert.Equal(new OpResultDto(false, "unauthorized"), await pepa.Invoke<OpResultDto>(method, args));
        Assert.Equal("lobby", (await admin.Invoke<OpResultDto>("AdminAttach", ServerApp.Token)).Ok ? (await admin.NextState(_ => true)).Phase() : "");
    }

    [Fact]
    public async Task In_answering_each_player_sees_only_its_own_choice()
    {
        var admin = await Admin();
        var code = await CreateSession(admin);
        var (pepa, pepaJoin) = await Join(code, "Pepa");
        var (jana, janaJoin) = await Join(code, "Jana");
        var (kuba, _) = await Join(code, "Kuba");
        await admin.NextState(s => s.Players().Length == 3);
        Assert.True((await admin.Invoke<OpResultDto>("AdminStart")).Ok);
        _app.AdvanceToDeadline((await admin.NextPhase("question")).Deadline());
        await admin.NextPhase("answering");

        Assert.True((await pepa.Invoke<OpResultDto>("PlayerAnswer", 0, 2)).Ok);
        Assert.True((await jana.Invoke<OpResultDto>("PlayerAnswer", 0, 1)).Ok);

        var pepaState = await pepa.NextState(s => s.Phase() == "answering" && s.Player(janaJoin.PlayerId!).GetProperty("answered").GetBoolean());
        var janaState = await jana.NextState(s => s.Phase() == "answering" && s.GetProperty("me").GetProperty("choice").ValueKind == JsonValueKind.Number);
        var kubaState = await kuba.NextState(s => s.Phase() == "answering" && s.Player(janaJoin.PlayerId!).GetProperty("answered").GetBoolean());

        Assert.Equal(2, pepaState.GetProperty("me").GetProperty("choice").GetInt32());
        Assert.Equal(1, janaState.GetProperty("me").GetProperty("choice").GetInt32());
        Assert.Equal(JsonValueKind.Null, kubaState.GetProperty("me").GetProperty("choice").ValueKind);
        Assert.True(kubaState.Player(pepaJoin.PlayerId!).GetProperty("answered").GetBoolean());
        foreach (var state in new[] { pepaState, janaState, kubaState })
        {
            Assert.True(state.IsNull("round"));
            Assert.Equal(JsonValueKind.Null, state.GetProperty("question").GetProperty("answerCounts").ValueKind);
        }
    }

    [Fact]
    public async Task Fifth_failed_AdminAttach_closes_the_connection()
    {
        var client = await Connect();
        var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        client.Connection.Closed += _ => { closed.TrySetResult(); return Task.CompletedTask; };

        for (var i = 0; i < 4; i++)
            Assert.Equal("unauthorized", (await client.Invoke<OpResultDto>("AdminAttach", "hadam" + i)).Error);
        try { await client.Invoke<OpResultDto>("AdminAttach", "hadam5"); } catch (Exception) { }

        await closed.Task.WaitAsync(TestClient.Timeout);
        var fresh = await Connect();
        Assert.True((await fresh.Invoke<OpResultDto>("AdminAttach", ServerApp.Token)).Ok);
    }

    [Fact]
    public async Task Answer_without_attach_is_not_attached()
    {
        var admin = await Admin();
        await CreateSession(admin);
        var stranger = await Connect();

        Assert.Equal("not_attached", (await stranger.Invoke<OpResultDto>("PlayerAnswer", 0, 0)).Error);
    }
}
