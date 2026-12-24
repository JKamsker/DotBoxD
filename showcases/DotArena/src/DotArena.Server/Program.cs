using System.Security.Cryptography;
using DotArena.Server;
using DotArena.Server.Clients;
using DotArena.Server.Components;
using DotArena.Server.Game;
using DotArena.Server.Modes;
using DotArena.Server.Operator;
using DotArena.Server.Web;

// DotArena host. Modes:
//   (default)    web game + operator panel + plugin workers
//   --headless   engine-only stress run, prints tick statistics (see Modes/HeadlessRunner.cs)
//   --smoke      starts both plugin workers without a web server and verifies the showcase end to end
var mode = LaunchModes.Parse(args, out var hostArgs);
var builder = WebApplication.CreateBuilder(hostArgs);
var config = builder.Configuration.GetSection("Arena").Get<ArenaConfig>() ?? new ArenaConfig();
var options = builder.Configuration.GetSection("DotArena").Get<DotArenaOptions>() ?? new DotArenaOptions();

if (mode == LaunchMode.Headless)
{
    return await HeadlessRunner.RunAsync(config, builder.Configuration);
}

ArenaRuntime created;
try
{
    if (mode == LaunchMode.Smoke)
    {
        return await SmokeRunner.RunAsync(config, options);
    }

    created = new ArenaRuntime(config, options);
}
catch (DotBoxD.Isolation.WorkerIsolationUnavailableException ex)
{
    // Fail closed: without the OS sandbox the default (Required) starts no plugin worker at all.
    Console.Error.WriteLine("[dotarena] " + ex.Message);
    return 1;
}
catch (ArgumentException ex)
{
    // Invalid configuration, such as one perk id reserved for two plugins.
    Console.Error.WriteLine("[dotarena] configuration error: " + ex.Message);
    return 1;
}

await using var runtime = created;
var adminToken = string.IsNullOrWhiteSpace(options.AdminToken)
    ? Convert.ToHexString(RandomNumberGenerator.GetBytes(12))
    : options.AdminToken;

builder.WebHost.UseStaticWebAssets();
builder.Services.AddSingleton(runtime);
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents()
    .AddHubOptions(o => o.MaximumReceiveMessageSize = 32 * 1024);

var app = builder.Build();
SecurityHeaders.Use(app);
app.UseWebSockets();
new ConnectionLimiter(options.MaxConnections, options.MaxConnectionsPerAddress).Use(app);
app.UseAntiforgery();
app.MapStaticAssets();
app.Map("/ws", context => PlayerSocket.RunAsync(context, runtime));
app.MapGet("/operator", () => Results.Redirect("/operator.html"));
OperatorApi.Map(app, runtime, adminToken);
// SecurityHeaders already sends frame-ancestors 'none', the stricter form of the 'self' Blazor would add for its
// compressed WebSockets in a second policy header.
app.MapRazorComponents<App>().AddInteractiveServerRenderMode(o => o.ContentSecurityFrameAncestorsPolicy = null);

var loop = runtime.Loop.RunAsync(app.Lifetime.ApplicationStopping);
app.Lifetime.ApplicationStarted.Register(() =>
{
    foreach (var url in app.Urls)
    {
        Console.WriteLine($"[dotarena] play:     {url}/");
        Console.WriteLine($"[dotarena] operator: {url}/operator.html#token={adminToken}");
    }

    if (options.AutoStartPlugins)
    {
        _ = runtime.StartPluginsAsync();
    }
});

await app.RunAsync();
try
{
    await loop;
}
catch (OperationCanceledException)
{
}

return 0;
