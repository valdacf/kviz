using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.FileProviders;

namespace Kviz.Web.Assets;

// Cache busting without a build step: pages link assets as "/path?v=<content hash>",
// and an import map does the same for module imports, which the HTML never names.
public static partial class AssetVersions
{
    public const string ImmutableCacheControl = "public, max-age=31536000, immutable";

    private static readonly string[] Roots = ["css", "js", "vendor"];

    public static string Rewrite(string html, IFileProvider webRoot)
    {
        var versions = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var root in Roots) Collect(webRoot, root, versions);

        html = AssetRef().Replace(html, m =>
        {
            var path = m.Groups["path"].Value;
            return versions.TryGetValue(path, out var v) ? $"{m.Groups["attr"].Value}=\"{path}?v={v}\"" : m.Value;
        });

        var imports = versions
            .Where(kv => kv.Key.StartsWith("/js/", StringComparison.Ordinal) && kv.Key.EndsWith(".js", StringComparison.Ordinal))
            .ToDictionary(kv => kv.Key, kv => $"{kv.Key}?v={kv.Value}");
        var map = $"<script type=\"importmap\">{JsonSerializer.Serialize(new { imports })}</script>\n  ";

        // Module resolution reads the import map only if it precedes every module script.
        var at = html.IndexOf("<script", StringComparison.Ordinal);
        return at < 0 ? html : html.Insert(at, map);
    }

    private static void Collect(IFileProvider provider, string dir, Dictionary<string, string> versions)
    {
        foreach (var entry in provider.GetDirectoryContents(dir))
        {
            var path = $"{dir}/{entry.Name}";
            if (entry.IsDirectory)
            {
                Collect(provider, path, versions);
                continue;
            }
            using var stream = entry.CreateReadStream();
            versions[$"/{path}"] = Convert.ToHexStringLower(SHA256.HashData(stream))[..12];
        }
    }

    [GeneratedRegex("(?<attr>href|src)=\"(?<path>/(?:css|js|vendor)/[^\"?]+)\"")]
    private static partial Regex AssetRef();
}
