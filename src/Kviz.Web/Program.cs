using Kviz.Web.Api;
using Kviz.Web.Assets;
using Kviz.Web.Contracts;
using Kviz.Web.Game;
using Kviz.Web.Hubs;
using Kviz.Web.Quizzes;
using Microsoft.Extensions.Options;

var builder = WebApplication.CreateBuilder(args);

builder.Services.Configure<AdminOptions>(builder.Configuration.GetSection("Admin"));
builder.Services.Configure<GameOptions>(builder.Configuration.GetSection("Game"));
builder.Services.Configure<QuizOptions>(builder.Configuration.GetSection("Quiz"));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<IGamePublisher, SignalRGamePublisher>();
builder.Services.AddSingleton<GameEngine>();
builder.Services.AddSingleton<IQuizStore, FileQuizStore>();
builder.Services.AddKvizRateLimiter();
builder.Services.AddSignalR(o =>
{
    o.KeepAliveInterval = TimeSpan.FromSeconds(5);
    o.ClientTimeoutInterval = TimeSpan.FromSeconds(15);
});

var app = builder.Build();

AdminAuth.EnsureConfigured(app.Services.GetRequiredService<IOptions<AdminOptions>>().Value, app.Environment);

app.Use((ctx, next) =>
{
    var headers = ctx.Response.Headers;
    headers.XContentTypeOptions = "nosniff";
    headers.XFrameOptions = "DENY";
    headers.ContentSecurityPolicy = "frame-ancestors 'none'";
    return next(ctx);
});

// Pages link assets with ?v=<content hash>, so those URLs never change content. Unversioned
// URLs revalidate; a proxy that rewrites max-age (Cloudflare Browser Cache TTL) cannot pin them.
app.UseStaticFiles(new StaticFileOptions
{
    OnPrepareResponse = ctx => ctx.Context.Response.Headers.CacheControl =
        ctx.Context.Request.Query.ContainsKey("v") ? AssetVersions.ImmutableCacheControl : "no-cache",
});

var webRoot = app.Environment.WebRootFileProvider;

IResult Page(HttpContext ctx, string file)
{
    ctx.Response.Headers.CacheControl = "no-cache";
    var info = webRoot.GetFileInfo(file);
    if (!info.Exists || info.PhysicalPath is null) return Results.NotFound();
    var html = AssetVersions.Rewrite(File.ReadAllText(info.PhysicalPath), webRoot);
    return Results.Content(html, "text/html; charset=utf-8");
}

// HEAD too, so `curl -I` and uptime probes get the same headers as GET.
string[] getHead = [HttpMethods.Get, HttpMethods.Head];
app.MapMethods("/", getHead, (HttpContext ctx) => Page(ctx, "index.html"));
app.MapMethods("/admin", getHead, (HttpContext ctx) => Page(ctx, "admin.html"));
app.MapMethods("/run/{code}", getHead, (HttpContext ctx, string code) => Page(ctx, "play.html"));
app.MapMethods("/healthz", getHead, () => Results.Text("ok"));

app.UseRateLimiter();
app.MapKvizApi();
app.MapHub<GameHub>("/hub");

app.Run();

public partial class Program;
