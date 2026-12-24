using System.Globalization;
using DotArena.Reactions.Plugin;

namespace DotArena.Reactions;

/// <summary>
/// How long does a player wait for a plugin's reaction to something the player did?
/// <code>
/// player -&gt; server -&gt; event -&gt; plugin -&gt; the plugin reads the world -&gt; the plugin acts -&gt; server -&gt; player
/// </code>
/// Usage: <c>dotnet run -c Release [--player-ping 30] [--plugin-ping 0,30] [--rates 60,200,500] [--seconds 10]</c>.
/// </summary>
internal static class Program
{
    public const string WorkerArgument = "--worker";
    public const string FailurePrefix = "failed: ";

    private const int MostCandidates = 49;
    private static readonly int[] s_candidates = [4, 24, MostCandidates];

    public static async Task<int> Main(string[] args)
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        if (args is [WorkerArgument, var pipe, var reaction])
        {
            return await AdvisorPlugin.RunAsync(pipe, Enum.Parse<Reaction>(reaction));
        }

        var playerPing = Numbers(args, "--player-ping", "30")[0];
        var rates = Numbers(args, "--rates", "60,200,500");
        var seconds = Numbers(args, "--seconds", "10")[0];
        foreach (var pluginPing in Numbers(args, "--plugin-ping", "0,30"))
        {
            await MeasureAsync(TimeSpan.FromMilliseconds(playerPing), TimeSpan.FromMilliseconds(pluginPing), rates, TimeSpan.FromSeconds(seconds));
        }

        return 0;
    }

    private static async Task MeasureAsync(TimeSpan playerPing, TimeSpan pluginPing, int[] rates, TimeSpan duration)
    {
        Console.WriteLine($"\n## Player ping {playerPing.TotalMilliseconds} ms, plugin ping {pluginPing.TotalMilliseconds} ms\n");
        Console.WriteLine("reaction | load | median ms | p95 ms | answered | failed | server CPU ms | plugin CPU ms");
        Console.WriteLine("--- | --- | ---: | ---: | ---: | ---: | ---: | ---:");
        string? expected = null;
        foreach (var reaction in Enum.GetValues<Reaction>())
        {
            await using var session = await Session.StartAsync(reaction, playerPing, pluginPing);
            foreach (var candidates in s_candidates)
            {
                await session.OneByOneAsync(candidates, 400, TimeSpan.FromSeconds(5));
                Print(reaction, $"{Reads(candidates)} reads, one request at a time", await session.OneByOneAsync(candidates, 100, TimeSpan.FromSeconds(20)));
            }

            if (reaction != Reaction.None && (expected ??= session.LastAnswers) != session.LastAnswers)
            {
                throw new InvalidOperationException($"{reaction} gives other advice than the reactions before it.");
            }

            foreach (var rate in rates)
            {
                Print(reaction, $"{Reads(MostCandidates)} reads, {rate} requests/s", await session.AtRateAsync(MostCandidates, rate, duration));
            }
        }
    }

    private static void Print(Reaction reaction, string load, Result r)
        => Console.WriteLine(
            $"{reaction} | {load} | {r.Median:0.0} | {r.P95:0.0} | {r.Answered} | {r.Failed}{(r.Failure is null ? "" : " (" + r.Failure + ")")} | {r.ServerCpu:0.00} | {r.WorkerCpu:0.00}");

    // The player's own state, the ids nearby, and two reads per dot.
    private static int Reads(int candidates) => 2 + (2 * candidates);

    private static int[] Numbers(string[] args, string name, string defaults)
    {
        var at = Array.IndexOf(args, name);
        return Array.ConvertAll((at < 0 ? defaults : args[at + 1]).Split(','), n => int.Parse(n, CultureInfo.InvariantCulture));
    }
}
