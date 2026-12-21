using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;

namespace Kviz.Tests.Server;

// One isolated server per test: its own temp quiz folder, admin token and fake clock.
public sealed class ServerApp : WebApplicationFactory<Program>
{
    public const string Token = "tajny-token";
    public static readonly DateTimeOffset T0 = new(2026, 12, 18, 20, 0, 0, TimeSpan.Zero);

    public string DataDir { get; } = Directory.CreateTempSubdirectory("kviz-tests-").FullName;
    public FakeTimeProvider Time { get; } = new(T0);

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Admin:Token"] = Token,
            ["Quiz:DataDir"] = DataDir,
            ["Game:QuestionSeconds"] = "5",
            ["Game:AnswerSeconds"] = "20",
            ["Game:RevealSeconds"] = "3",
            ["Game:ScoresSeconds"] = "4",
        }));
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(Time);
        });
    }

    public HttpClient Admin()
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", Token);
        return client;
    }

    // Writes data/<slug>/quiz.json; the JSON is passed as written so tests can break it on purpose.
    public string WriteQuiz(string slug, string json)
    {
        var folder = Path.Combine(DataDir, slug);
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "quiz.json"), json);
        return folder;
    }

    public string WriteQuiz(string slug, JsonNode quiz) =>
        WriteQuiz(slug, quiz.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));

    public static JsonObject QuizJson(string title = "Testovací kvíz", int questions = 2)
    {
        var list = new JsonArray();
        for (var i = 0; i < questions; i++)
        {
            list.Add(new JsonObject
            {
                ["text"] = $"Otázka {i + 1}?",
                ["answers"] = new JsonArray("A", "B", "C", "D"),
                ["correctIndex"] = i % 4,
            });
        }
        return new JsonObject { ["title"] = title, ["description"] = "Popis", ["questions"] = list };
    }

    public async Task<TestClient> Connect()
    {
        var connection = new HubConnectionBuilder()
            .WithUrl("http://localhost/hub", o =>
            {
                o.HttpMessageHandlerFactory = _ => Server.CreateHandler();
                o.Transports = HttpTransportType.LongPolling;
            })
            .Build();
        var client = new TestClient(connection);
        await connection.StartAsync();
        return client;
    }

    public async Task<TestClient> ConnectAdmin()
    {
        var admin = await Connect();
        Assert.True((await admin.Invoke<OpResultDto>("AdminAttach", Token)).Ok);
        await admin.NextState(s => true);
        return admin;
    }

    // Moves the fake clock to the current phase deadline so the engine timer fires at its own due time.
    public void AdvanceToDeadline(long deadline)
    {
        var due = DateTimeOffset.FromUnixTimeMilliseconds(deadline);
        if (due > Time.GetUtcNow()) Time.Advance(due - Time.GetUtcNow());
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        try { Directory.Delete(DataDir, recursive: true); } catch (IOException) { }
    }
}

public sealed record OpResultDto(bool Ok, string? Error);
public sealed record JoinResultDto(bool Ok, string? Error, string? PlayerId, string? Secret);
public sealed record PeekResultDto(bool Ok, string? Error, string? QuizTitle, string[]? Languages = null);
