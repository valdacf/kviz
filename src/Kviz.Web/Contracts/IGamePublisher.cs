namespace Kviz.Web.Contracts;

public sealed record Broadcast(GameState Admin, IReadOnlyDictionary<string, GameState> Players); // key = playerId
public interface IGamePublisher
{
    void Publish(Broadcast broadcast);   // must not block; SendAsync is fire-and-forget
    void Kicked(string playerId);
}
