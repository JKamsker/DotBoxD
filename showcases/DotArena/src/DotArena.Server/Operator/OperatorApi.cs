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
            Authorized(ctx.HttpContext, adminToken) ? await next(ctx) : Results.Unauthorized());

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

    private static bool Authorized(HttpContext context, string adminToken)
    {
        var supplied = context.Request.Headers["X-Admin-Token"].ToString();
        return supplied.Length > 0 &&
               CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(supplied), Encoding.UTF8.GetBytes(adminToken));
    }
}
