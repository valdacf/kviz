using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;

namespace Kviz.Tests.Server;

public sealed class ProgramTests : IDisposable
{
    private readonly ServerApp _app = new();
    private readonly List<IDisposable> _extra = [];

    public void Dispose()
    {
        foreach (var d in _extra) d.Dispose();
        _app.Dispose();
    }

    private HttpClient Client(Action<IWebHostBuilder> configure)
    {
        var factory = _app.WithWebHostBuilder(configure);
        _extra.Add(factory);
        return factory.CreateClient();
    }

    private static Action<IWebHostBuilder> Production(string? token) => b => b
        .UseEnvironment("Production")
        .ConfigureAppConfiguration((_, c) => c.AddInMemoryCollection(new Dictionary<string, string?> { ["Admin:Token"] = token }));

    [Fact]
    public async Task Healthz_answers_head()
    {
        var response = await _app.CreateClient().SendAsync(new HttpRequestMessage(HttpMethod.Head, "/healthz"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/admin")]
    [InlineData("/run/ABCDEFGH")]
    [InlineData("/healthz")]
    [InlineData("/js/play/main.js")]
    [InlineData("/api/quizzes")]
    [InlineData("/media/neznamy/obr.png")]
    public async Task Every_response_carries_the_security_headers(string url)
    {
        var response = await _app.CreateClient().GetAsync(url);

        Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));
        Assert.Equal("frame-ancestors 'none'", Assert.Single(response.Headers.GetValues("Content-Security-Policy")));
        Assert.Equal("DENY", Assert.Single(response.Headers.GetValues("X-Frame-Options")));
    }

    [Fact]
    public async Task Missing_page_file_is_404()
    {
        var client = Client(b => b.ConfigureServices((ctx, _) => ctx.HostingEnvironment.WebRootFileProvider = new NullFileProvider()));

        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/admin")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/run/ABCDEFGH")).StatusCode);
    }

    [Theory]
    [InlineData("zmen-me")]
    [InlineData("")]
    public void Production_refuses_to_start_with_the_default_or_empty_token(string token)
    {
        var ex = Assert.ThrowsAny<Exception>(() => Client(Production(token)));

        Assert.Contains("Admin__Token", ex.ToString());
    }

    [Fact]
    public async Task Production_starts_with_a_real_token()
    {
        var client = Client(Production("neco-tajneho"));

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/healthz")).StatusCode);
    }
}
