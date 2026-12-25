using System.Diagnostics;
using DotArena.Reactions.Client;
using DotArena.Reactions.Host;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace DotArena.Reactions;

/// <summary>What a series of requests took. Times are in milliseconds and cover answered requests only.</summary>
internal sealed record Result(double Median, double P95, int Answered, int Failed, double ServerCpu, double WorkerCpu, string? Failure);

/// <summary>One server, one plugin that reacts in one way, and one player.</summary>
internal sealed class Session : IAsyncDisposable
{
    private readonly WebApplication _web;
    private readonly ArenaHost _arena;
    private readonly PlayerMessages _messages;
    private readonly Player _player;

    private Session(WebApplication web, ArenaHost arena, PlayerMessages messages, Player player)
        => (_web, _arena, _messages, _player) = (web, arena, messages, player);

    /// <summary>The answers of the last latency run, to check that every way of reacting gives the same ones.</summary>
    public string LastAnswers { get; private set; } = "";

    public static async Task<Session> StartAsync(Reaction reaction, TimeSpan playerPing, TimeSpan pluginPing)
    {
        var messages = new PlayerMessages();
        var arena = await ArenaHost.StartAsync(reaction, pluginPing, messages);
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        var web = builder.Build();
        web.UseWebSockets();
        web.Map("/ws", new PlayerEndpoint(arena, messages, answersItself: reaction == Reaction.None).RunAsync);
        await web.StartAsync();
        var address = web.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
        var player = await Player.ConnectAsync(new Uri(address.Replace("http", "ws", StringComparison.Ordinal) + "/ws"), playerPing);
        return new Session(web, arena, messages, player);
    }

    /// <summary>
    /// One request after another, until there are enough of them or time is up, but at least one from every place in the
    /// arena, so that <see cref="LastAnswers"/> is complete.
    /// </summary>
    public async Task<Result> OneByOneAsync(int candidates, int requests, TimeSpan limit)
    {
        var started = Stopwatch.GetTimestamp();
        var asked = new List<Task<(TimeSpan, string)>>();
        var cpu = Cpu();
        while (asked.Count < requests && (asked.Count < ArenaHost.Places || Stopwatch.GetElapsedTime(started) < limit))
        {
            var ask = _player.AskAsync(candidates);
            asked.Add(ask);
            await ((Task)ask).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }

        return await SummarizeAsync(asked, cpu);
    }

    /// <summary>Requests at a steady rate, whether or not earlier ones have been answered.</summary>
    public async Task<Result> AtRateAsync(int candidates, int perSecond, TimeSpan duration)
    {
        var asked = new List<Task<(TimeSpan, string)>>();
        var cpu = Cpu();
        var started = Stopwatch.GetTimestamp();
        for (var i = 0; i < perSecond * duration.TotalSeconds; i++)
        {
            var wait = TimeSpan.FromSeconds((double)i / perSecond) - Stopwatch.GetElapsedTime(started);
            if (wait > TimeSpan.Zero)
            {
                await Task.Delay(wait);
            }

            asked.Add(_player.AskAsync(candidates));
        }

        return await SummarizeAsync(asked, cpu);
    }

    public async ValueTask DisposeAsync()
    {
        await _player.DisposeAsync();
        await _web.StopAsync();
        await _web.DisposeAsync();
        await _arena.DisposeAsync();
    }

    private async Task<Result> SummarizeAsync(List<Task<(TimeSpan Elapsed, string Text)>> asked, (TimeSpan Server, TimeSpan Worker) before)
    {
        await Task.WhenAll(asked).ContinueWith(static _ => { }, TaskScheduler.Default);
        var after = Cpu();
        var answered = asked.Where(t => t.IsCompletedSuccessfully).Select(t => t.Result).ToArray();
        LastAnswers = string.Join('\n', answered.Select(a => a.Text).Distinct().Order(StringComparer.Ordinal));
        var times = answered.Select(a => a.Elapsed.TotalMilliseconds).Order().ToArray();
        return new Result(
            Quantile(times, 0.5),
            Quantile(times, 0.95),
            answered.Length,
            asked.Count - answered.Length,
            (after.Server - before.Server).TotalMilliseconds / asked.Count,
            (after.Worker - before.Worker).TotalMilliseconds / asked.Count,
            asked.FirstOrDefault(t => t.IsFaulted) is { } failed ? _messages.LastEventFailure ?? failed.Exception!.InnerException!.Message : null);
    }

    private (TimeSpan Server, TimeSpan Worker) Cpu() => (Environment.CpuUsage.TotalTime, _arena.WorkerCpu);

    private static double Quantile(double[] sorted, double q)
        => sorted.Length == 0 ? double.NaN : sorted[Math.Min(sorted.Length - 1, (int)(sorted.Length * q))];
}
