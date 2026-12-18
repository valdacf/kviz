using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Kviz.Tests.Server;

public sealed class AssetVersioningTests : IDisposable
{
    private readonly ServerApp _app = new();
    private HttpClient Client => _app.CreateClient();

    public void Dispose() => _app.Dispose();

    private static string Hash(byte[] body) => Convert.ToHexStringLower(SHA256.HashData(body))[..12];

    [Theory]
    [InlineData("/admin", "/css/admin.css", "/js/admin/main.js")]
    [InlineData("/run/ABCDEFGH", "/css/play.css", "/js/play/main.js")]
    [InlineData("/", "/css/play.css", "/js/play/landing.js")]
    public async Task Page_links_assets_with_a_content_hash(string page, string css, string entry)
    {
        var html = await Client.GetStringAsync(page);

        foreach (var asset in new[] { "/css/tokens.css", "/css/base.css", css, entry })
        {
            var expected = Hash(await Client.GetByteArrayAsync(asset));
            Assert.Contains($"\"{asset}?v={expected}\"", html);
        }
    }

    [Fact]
    public async Task Vendor_scripts_are_versioned()
    {
        var html = await Client.GetStringAsync("/admin");

        Assert.Matches("src=\"/vendor/signalr\\.min\\.js\\?v=[0-9a-f]{12}\"", html);
    }

    [Fact]
    public async Task Import_map_versions_every_module_before_the_first_module_script()
    {
        var html = await Client.GetStringAsync("/run/ABCDEFGH");

        var match = Regex.Match(html, "<script type=\"importmap\">(.*?)</script>", RegexOptions.Singleline);
        Assert.True(match.Success, "import map missing");
        Assert.True(match.Index < html.IndexOf("type=\"module\"", StringComparison.Ordinal));

        var imports = JsonDocument.Parse(match.Groups[1].Value).RootElement.GetProperty("imports");
        var ui = Hash(await Client.GetByteArrayAsync("/js/shared/ui.js"));
        Assert.Equal($"/js/shared/ui.js?v={ui}", imports.GetProperty("/js/shared/ui.js").GetString());
        Assert.True(imports.TryGetProperty("/js/admin/screens/round.js", out _));
    }

    [Fact]
    public async Task Versioned_asset_is_cached_for_a_year()
    {
        var response = await Client.GetAsync("/js/shared/ui.js?v=abc");

        var cache = response.Headers.CacheControl!;
        Assert.True(cache.Public);
        Assert.Equal(TimeSpan.FromDays(365), cache.MaxAge);
        Assert.Contains(cache.Extensions, e => e.Name == "immutable");
    }

    [Fact]
    public async Task Unversioned_asset_stays_no_cache()
    {
        var response = await Client.GetAsync("/js/shared/ui.js");

        Assert.True(response.Headers.CacheControl!.NoCache);
    }
}
