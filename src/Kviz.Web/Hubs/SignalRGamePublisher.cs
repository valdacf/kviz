using Kviz.Web.Contracts;
using Microsoft.AspNetCore.SignalR;

namespace Kviz.Web.Hubs;

// The engine calls this under its lock, so every send is fire-and-forget and failures only get logged.
public sealed class SignalRGamePublisher : IGamePublisher
{
    private readonly IHubContext<GameHub> _hub;
    private readonly ILogger<SignalRGamePublisher> _logger;

    public SignalRGamePublisher(IHubContext<GameHub> hub, ILogger<SignalRGamePublisher> logger)
    {
        _hub = hub;
        _logger = logger;
    }

    public void Publish(Broadcast broadcast)
    {
        Send(GameHub.AdminGroup, GameHub.StateMessage, [broadcast.Admin]);
        foreach (var (playerId, state) in broadcast.Players)
            Send(GameHub.PlayerGroup(playerId), GameHub.StateMessage, [state]);
    }

    public void Kicked(string playerId) => Send(GameHub.PlayerGroup(playerId), GameHub.KickedMessage, []);

    private void Send(string group, string method, object?[] args)
    {
        Task task;
        try
        {
            task = _hub.Clients.Group(group).SendCoreAsync(method, args);
        }
        catch (Exception ex)
        {
            Log(ex, method, group);
            return;
        }
        if (!task.IsCompletedSuccessfully)
            task.ContinueWith(t => Log(t.Exception!, method, group), TaskContinuationOptions.OnlyOnFaulted);
    }

    private void Log(Exception ex, string method, string group) =>
        _logger.LogWarning(ex, "Sending {Method} to {Group} failed", method, group);
}
