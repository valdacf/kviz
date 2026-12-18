using System.Text.Json;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Kviz.Web.Contracts;
using Kviz.Web.Quizzes;
using Microsoft.Extensions.Options;

namespace Kviz.Web.Api;

public static class Endpoints
{
    public const string LoginRateLimit = "login";
    public const string QuizzesRateLimit = "quizzes";
    private const int LoginPermitsPerMinute = 10;
    private const int QuizzesPermitsPerMinute = 60;
    private const long LoginMaxBodyBytes = 4096;

    // Behind a reverse proxy or tunnel every request comes from the proxy, so the client IP is taken from CF-Connecting-IP when present.
    public static IServiceCollection AddKvizRateLimiter(this IServiceCollection services) =>
        services.AddRateLimiter(o =>
        {
            o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            o.AddPolicy(LoginRateLimit, ctx => PerMinute(ctx, LoginPermitsPerMinute));
            o.AddPolicy(QuizzesRateLimit, ctx => PerMinute(ctx, QuizzesPermitsPerMinute));
        });

    private static RateLimitPartition<string> PerMinute(HttpContext ctx, int permits) =>
        RateLimitPartition.GetFixedWindowLimiter(
            ClientIp(ctx),
            _ => new FixedWindowRateLimiterOptions { PermitLimit = permits, Window = TimeSpan.FromMinutes(1) });

    private static string ClientIp(HttpContext ctx) =>
        ctx.Request.Headers["CF-Connecting-IP"].FirstOrDefault() is { Length: > 0 } ip
            ? ip
            : ctx.Connection.RemoteIpAddress?.ToString() ?? "";

    private static IResult Unauthorized() =>
        Results.Json(OpResult.Fail(ErrorCodes.Unauthorized), statusCode: StatusCodes.Status401Unauthorized);

    public static IEndpointRouteBuilder MapKvizApi(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/admin/login", async (HttpRequest request, IOptions<AdminOptions> admin) =>
        {
            if (request.ContentLength > LoginMaxBodyBytes) return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
            string? token = null;
            try
            {
                var body = await request.ReadFromJsonAsync<LoginRequest>();
                token = body?.Token;
            }
            catch (Exception ex) when (ex is JsonException or InvalidOperationException) { }
            catch (BadHttpRequestException ex) when (ex.StatusCode == StatusCodes.Status413PayloadTooLarge)
            {
                return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
            }

            return AdminAuth.IsValid(token, admin.Value) ? Results.Json(new { ok = true }) : Unauthorized();
        })
        .RequireRateLimiting(LoginRateLimit)
        .WithMetadata(new RequestSizeLimitAttribute(LoginMaxBodyBytes));

        app.MapGet("/api/quizzes", (HttpRequest request, IOptions<AdminOptions> admin, IQuizStore store) =>
            AdminAuth.IsValidRequest(request, admin.Value)
                ? Results.Json(new { quizzes = store.List() })
                : Unauthorized())
            .RequireRateLimiting(QuizzesRateLimit);

        app.MapGet("/media/{slug}/{file}", (string slug, string file, HttpResponse response, IQuizStore store) =>
        {
            if (store.ResolveMediaPath(slug, file) is not { } path) return Results.NotFound();
            response.Headers.CacheControl = "public, max-age=3600";
            return Results.File(path, FileQuizStore.ImageContentTypes[Path.GetExtension(path)]);
        });

        return app;
    }

    private sealed record LoginRequest(string? Token);
}
