using System.Net;
using System.Security.Cryptography;
using System.Text;
using DotArena.Server.Game;

namespace DotArena.Server.Operator;

/// <summary>
/// Trusted administration over HTTP. Every route requires the operator token (header <c>X-Admin-Token</c>);
/// player connections and plugin sessions never get these powers.
/// </summary>
public static class OperatorApi
{
    public static void Map(WebApplication app, ArenaRuntime runtime, string adminToken)
    {
        var state = new OperatorState(runtime);
        var api = app.MapGroup("/api/operator").AddEndpointFilter(async (ctx, next) =>
        {
            // The token is checked on every request, whatever the transport: the transport rule below can only
            // refuse a request, never let one through.
            var authorized = Authorized(ctx.HttpContext, adminToken);
            if (!Confidential(ctx.HttpContext))
            {
                return Results.Problem(InsecureTransport, statusCode: StatusCodes.Status403Forbidden);
            }

            return authorized ? await next(ctx) : Results.StatusCode(StatusCodes.Status401Unauthorized);
        });

        api.MapGet("/state", () => Results.Json(state.Build()));

        api.MapPost("/plugins/{name}/{action}", async (string name, string action) =>
        {
            if (runtime.Plugin(name) is not { } plugin)
            {
                return Results.NotFound();
            }

            runtime.Metrics.Lifecycle.Add($"operator: {action} {name}");
            var work = action switch
            {
                "start" => plugin.StartAsync(),
                "stop" => plugin.StopAsync(),
                "kill" => plugin.StopAsync(kill: true),
                "restart" => plugin.RestartAsync(),
                _ => null
            };
            if (work is null)
            {
                return Results.BadRequest();
            }

            await work.ConfigureAwait(false);
            return Results.Ok();
        });

        api.MapPost("/bots/{behavior}/{count:int}", (string behavior, int count) =>
        {
            if (behavior == "drifters")
            {
                runtime.World.Enqueue(new SetDriftersCommand(count));
            }
            else
            {
                runtime.Bots.SetDesired(behavior, count);
            }

            return Results.Ok();
        });

        api.MapPost("/sensing/{mode:int}", (int mode) =>
        {
            runtime.Bots.SetMode(mode);
            return Results.Ok();
        });

        api.MapPost("/compare", () => Results.Json(new { id = runtime.Bots.RequestComparison() }));

        api.MapPost("/perks/{id}/{approved:bool}", (string id, bool approved) =>
        {
            runtime.Perks.SetApproved(id, approved);
            runtime.World.Enqueue(new RecomputeModifiersCommand());
            runtime.Metrics.Lifecycle.Add($"operator: perk '{id}' {(approved ? "approved" : "revoked")}");
            return Results.Ok();
        });

        api.MapPost("/pause/{seconds:int}", (int seconds) =>
        {
            if (seconds <= 0)
            {
                runtime.Gate.Resume();
            }
            else
            {
                runtime.Gate.Pause("operator", TimeSpan.FromSeconds(Math.Min(seconds, 120)));
            }

            return Results.Ok();
        });
    }

    private const string InsecureTransport =
        "The operator API needs HTTPS when it is not called from this machine: the admin token would otherwise cross " +
        "the network in clear text.";

    // The token is a bearer secret in a header. Over plain HTTP it is only safe on the loopback interface (which also
    // covers a TLS-terminating reverse proxy on the same machine).
    internal static bool Confidential(HttpContext context)
        => context.Request.IsHttps || context.Connection.RemoteIpAddress is { } address &&
           IPAddress.IsLoopback(address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address);

    private static bool Authorized(HttpContext context, string adminToken)
    {
        var supplied = context.Request.Headers["X-Admin-Token"].ToString();
        return supplied.Length > 0 &&
               CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(supplied), Encoding.UTF8.GetBytes(adminToken));
    }
}
