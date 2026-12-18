using System.Text.Json;
using System.Threading.Channels;
using Microsoft.AspNetCore.SignalR.Client;

namespace Kviz.Tests.Server;

// Records every "state" as raw JSON so tests can check exactly what went over the wire.
public sealed class TestClient : IAsyncDisposable
{
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    private readonly Channel<JsonElement> _states = Channel.CreateUnbounded<JsonElement>();
    private readonly TaskCompletionSource _kicked = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public HubConnection Connection { get; }
    public List<JsonElement> AllStates { get; } = [];

    public TestClient(HubConnection connection)
    {
        Connection = connection;
        connection.On<JsonElement>("state", state =>
        {
            lock (AllStates) AllStates.Add(state.Clone());
            _states.Writer.TryWrite(state.Clone());
        });
        connection.On("kicked", () => _kicked.TrySetResult());
    }

    public Task Kicked => _kicked.Task.WaitAsync(Timeout);

    public bool HasPendingState => _states.Reader.TryPeek(out _);

    public Task<T> Invoke<T>(string method, params object?[] args) =>
        Connection.InvokeCoreAsync<T>(method, args).WaitAsync(Timeout);

    // Skips states until one matches; fails after 5 s.
    public async Task<JsonElement> NextState(Func<JsonElement, bool> match)
    {
        using var cts = new CancellationTokenSource(Timeout);
        try
        {
            while (true)
            {
                var state = await _states.Reader.ReadAsync(cts.Token);
                if (match(state)) return state;
            }
        }
        catch (OperationCanceledException)
        {
            throw new TimeoutException("No matching state within 5 s.");
        }
    }

    public Task<JsonElement> NextPhase(string phase, int? questionIndex = null) =>
        NextState(s => s.Phase() == phase &&
                       (questionIndex is null || s.GetProperty("question").GetProperty("index").GetInt32() == questionIndex));

    public ValueTask DisposeAsync() => Connection.DisposeAsync();
}

public static class StateJson
{
    public static string Phase(this JsonElement state) => state.GetProperty("phase").GetString()!;
    public static long Deadline(this JsonElement state) => state.GetProperty("deadline").GetInt64();
    public static JsonElement[] Players(this JsonElement state) => state.GetProperty("players").EnumerateArray().ToArray();
    public static JsonElement Player(this JsonElement state, string id) =>
        state.Players().Single(p => p.GetProperty("id").GetString() == id);
    public static bool IsNull(this JsonElement state, string property) =>
        state.GetProperty(property).ValueKind == JsonValueKind.Null;
}
