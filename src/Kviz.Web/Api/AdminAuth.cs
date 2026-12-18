using System.Security.Cryptography;
using System.Text;
using Kviz.Web.Contracts;

namespace Kviz.Web.Api;

public static class AdminAuth
{
    public static bool IsValid(string? token, AdminOptions options)
    {
        if (string.IsNullOrEmpty(token) || string.IsNullOrEmpty(options.Token)) return false;
        // Hashing first gives equal lengths, so the comparison does not leak the token length.
        return CryptographicOperations.FixedTimeEquals(
            SHA256.HashData(Encoding.UTF8.GetBytes(token)), SHA256.HashData(Encoding.UTF8.GetBytes(options.Token)));
    }

    // The default token ships in the public appsettings.json, so outside Development it must be replaced.
    public const string DefaultToken = "zmen-me";

    public static void EnsureConfigured(AdminOptions options, IHostEnvironment env)
    {
        if (env.IsDevelopment()) return;
        if (string.IsNullOrWhiteSpace(options.Token) || options.Token == DefaultToken)
            throw new InvalidOperationException(
                "Admin token is empty or the public default \"zmen-me\". Set the Admin__Token environment variable to a secret value.");
    }

    public static bool IsValidRequest(HttpRequest request, AdminOptions options)
    {
        const string prefix = "Bearer ";
        var header = request.Headers.Authorization.ToString();
        if (!header.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return false;
        return IsValid(header[prefix.Length..].Trim(), options);
    }
}
