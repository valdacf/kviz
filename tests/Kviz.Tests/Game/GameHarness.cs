using Kviz.Web.Contracts;
using Kviz.Web.Game;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace Kviz.Tests.Game;

internal sealed class FakePublisher : IGamePublisher
{
    public List<Broadcast> Broadcasts { get; } = [];
    public List<string> KickedIds { get; } = [];
    public Broadcast Last => Broadcasts[^1];

    public void Publish(Broadcast broadcast) => Broadcasts.Add(broadcast);
    public void Kicked(string playerId) => KickedIds.Add(playerId);
}

// Records timers without firing them and ignores Dispose, so tests can fire stale or late callbacks by hand.
internal sealed class ManualTimeProvider(DateTimeOffset now) : TimeProvider
{
    public DateTimeOffset Now { get; set; } = now;
    public List<ManualTimer> Timers { get; } = [];

    public override DateTimeOffset GetUtcNow() => Now;

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var timer = new ManualTimer(callback, state);
        Timers.Add(timer);
        return timer;
    }

    public void FireLast() => Timers[^1].Fire();
}

internal sealed class ManualTimer(TimerCallback callback, object? state) : ITimer
{
    public void Fire() => callback(state);
    public bool Change(TimeSpan dueTime, TimeSpan period) => true;
    public void Dispose() { }
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}

internal sealed class GameHarness
{
    public static readonly DateTimeOffset T0 = new(2026, 12, 18, 20, 0, 0, TimeSpan.Zero);

    public FakeTimeProvider Time { get; } = new(T0);
    public FakePublisher Publisher { get; } = new();
    public GameEngine Engine { get; }

    public GameHarness(GameOptions? options = null)
    {
        Engine = new GameEngine(Time, Options.Create(options ?? new GameOptions()), Publisher);
    }

    public long NowMs => Time.GetUtcNow().ToUnixTimeMilliseconds();
    public GameState Admin => Engine.GetAdminState();
    public string Phase => Admin.Phase;
    public string Code => Admin.Code!;

    // Correct answers cycle 0, 1, 2, 3, 0, …
    public static Quiz MakeQuiz(int count = 2, params (int? q, int? a)[] seconds)
    {
        var questions = Enumerable.Range(0, count).Select(i => new Question(
            $"Otázka {i + 1}", i == 0 ? "obrazek.jpg" : null, ["A", "B", "C", "D"], i % 4,
            i < seconds.Length ? seconds[i].q : null,
            i < seconds.Length ? seconds[i].a : null)).ToList();
        return new Quiz("testovaci", "Testovací kvíz", "", questions);
    }

    public GameHarness WithSession(Quiz? quiz = null)
    {
        Assert.True(Engine.CreateSession(quiz ?? MakeQuiz()).Ok);
        return this;
    }

    public (string Id, string Secret) Join(string nickname, string? connectionId = null)
    {
        var result = Engine.Join(Code, nickname, connectionId ?? "conn-" + nickname);
        Assert.True(result.Ok, result.Error);
        return (result.PlayerId!, result.Secret!);
    }

    // FakeTimeProvider runs due callbacks at the target time, so step through each phase deadline
    // to let every timer fire at its own due time, like a real clock would.
    public void Advance(double seconds)
    {
        var target = Time.GetUtcNow() + TimeSpan.FromSeconds(seconds);
        while (Time.GetUtcNow() < target)
        {
            var next = target;
            if (Engine.GetAdminState().Deadline is { } deadline)
            {
                var due = DateTimeOffset.FromUnixTimeMilliseconds(deadline);
                if (due > Time.GetUtcNow() && due < next) next = due;
            }
            Time.Advance(next - Time.GetUtcNow());
        }
    }

    public void Ok(OpResult result) => Assert.True(result.Ok, result.Error);

    public PlayerInfo Player(string id) => Admin.Players.Single(p => p.Id == id);
}
