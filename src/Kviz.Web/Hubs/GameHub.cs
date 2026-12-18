using Kviz.Web.Api;
using Kviz.Web.Contracts;
using Kviz.Web.Game;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Options;

namespace Kviz.Web.Hubs;

// Thin adapter between SignalR and GameEngine (03-architektura.md §6). No game logic and no locks here.
public sealed class GameHub : Hub
{
    public const string AdminGroup = "admin";
    public const string StateMessage = "state";
    public const string KickedMessage = "kicked";
    private const string AdminKey = "admin";
    private const string PlayerKey = "player";
    private const string FailedAttachesKey = "failedAttaches";
    private const int MaxFailedAttaches = 5;

    private readonly GameEngine _engine;
    private readonly IQuizStore _quizzes;
    private readonly AdminOptions _admin;

    public GameHub(GameEngine engine, IQuizStore quizzes, IOptions<AdminOptions> admin)
    {
        _engine = engine;
        _quizzes = quizzes;
        _admin = admin.Value;
    }

    public static string PlayerGroup(string playerId) => "player:" + playerId;

    private bool IsAdmin => Context.Items.TryGetValue(AdminKey, out var value) && value is true;

    private static OpResult Unauthorized => OpResult.Fail(ErrorCodes.Unauthorized);

    private static string NormalizeCode(string? code) => (code ?? "").Trim().ToUpperInvariant();

    // admin
    public async Task<OpResult> AdminAttach(string token)
    {
        if (!AdminAuth.IsValid(token, _admin))
        {
            // Token guessing costs a fresh connection every few attempts.
            var failed = (Context.Items.TryGetValue(FailedAttachesKey, out var n) && n is int count ? count : 0) + 1;
            Context.Items[FailedAttachesKey] = failed;
            if (failed >= MaxFailedAttaches) Context.Abort();
            return Unauthorized;
        }
        Context.Items[AdminKey] = true;
        await Groups.AddToGroupAsync(Context.ConnectionId, AdminGroup);
        await Clients.Caller.SendAsync(StateMessage, _engine.GetAdminState());
        return OpResult.Success;
    }

    public OpResult AdminCreateSession(string slug)
    {
        if (!IsAdmin) return Unauthorized;
        var quiz = _quizzes.Load(slug ?? "");
        return quiz is null ? OpResult.Fail(ErrorCodes.QuizNotFound) : _engine.CreateSession(quiz);
    }

    public OpResult AdminStart() => IsAdmin ? _engine.Start() : Unauthorized;

    public OpResult AdminSkip() => IsAdmin ? _engine.Skip() : Unauthorized;

    public OpResult AdminFinishNow() => IsAdmin ? _engine.FinishNow() : Unauthorized;

    public OpResult AdminCloseSession() => IsAdmin ? _engine.CloseSession() : Unauthorized;

    public OpResult AdminKick(string playerId) => IsAdmin ? _engine.Kick(playerId ?? "") : Unauthorized;

    // players
    public PeekResult PlayerPeek(string code) => _engine.Peek(NormalizeCode(code));

    public async Task<JoinResult> PlayerJoin(string code, string nickname)
    {
        var result = _engine.Join(NormalizeCode(code), nickname ?? "", Context.ConnectionId);
        if (result.Ok) await BecomePlayer(result.PlayerId!);
        return result;
    }

    public async Task<OpResult> PlayerAttach(string code, string playerId, string secret)
    {
        var result = _engine.AttachPlayer(NormalizeCode(code), playerId ?? "", secret ?? "", Context.ConnectionId);
        if (result.Ok) await BecomePlayer(playerId!);
        return result;
    }

    public OpResult PlayerAnswer(int questionIndex, int choice) =>
        _engine.Answer(Context.ConnectionId, questionIndex, choice);

    public override Task OnDisconnectedAsync(Exception? exception)
    {
        _engine.ConnectionClosed(Context.ConnectionId);
        return base.OnDisconnectedAsync(exception);
    }

    // The engine binds a connection to one player at most, so the group membership follows it.
    private async Task BecomePlayer(string playerId)
    {
        if (Context.Items.TryGetValue(PlayerKey, out var previous) && previous is string old && old != playerId)
            await Groups.RemoveFromGroupAsync(Context.ConnectionId, PlayerGroup(old));
        Context.Items[PlayerKey] = playerId;
        await Groups.AddToGroupAsync(Context.ConnectionId, PlayerGroup(playerId));
        if (_engine.GetPlayerState(playerId) is { } state)
            await Clients.Caller.SendAsync(StateMessage, state);
    }
}
