using DotArena.Server;
using DotArena.Server.Clients;
using DotArena.Server.Game;
using DotArena.Server.Plugins.Lifecycle;
using DotArena.Tests.Engine.TestSupport;

namespace DotArena.Tests.Server.Clients;

// Anyone can load the page, so everything an anonymous browser can make the server hold is bounded.
public sealed class ClientLimitTests
{
    [Fact]
    public async Task Unused_tokens_are_capped()
    {
        await using var runtime = Runtime();
        for (var i = 0; i < PlayerRegistry.MaxIssuedTokens + 100; i++)
        {
            runtime.Players.IssueToken();
        }

        Assert.InRange(runtime.Players.PendingTokens, 1, PlayerRegistry.MaxIssuedTokens);
    }

    [Fact]
    public async Task Players_are_capped_in_total_and_per_address()
    {
        await using var runtime = Runtime(maxPlayers: 2, maxPerAddress: 1);
        var players = runtime.Players;

        Assert.NotNull(players.Join(players.IssueToken(), "a", "10.0.0.1", out _));
        Assert.Null(players.Join(players.IssueToken(), "a2", "10.0.0.1", out var sameAddress));
        Assert.NotNull(players.Join(players.IssueToken(), "b", "10.0.0.2", out _));
        Assert.Null(players.Join(players.IssueToken(), "c", "10.0.0.3", out var full));
        Assert.Null(players.Join("not-a-token", "d", "10.0.0.4", out var unknown));

        Assert.Equal("the arena is full", sameAddress);
        Assert.Equal("the arena is full", full);
        Assert.Equal("unknown or expired token", unknown);
    }

    [Fact]
    public async Task A_player_that_stops_reading_frames_is_disconnected()
    {
        await using var runtime = Runtime();
        var player = runtime.Players.Join(runtime.Players.IssueToken(), "idle", "10.0.0.1", out _)!;

        for (var tick = 0; tick < 100 && !player.Closing.IsCancellationRequested; tick++)
        {
            await runtime.Loop.StepAsync();
        }

        Assert.True(player.Closing.IsCancellationRequested);
    }

    [Fact]
    public async Task A_player_has_at_most_one_live_plugin_panel()
    {
        await using var runtime = Runtime();
        var player = runtime.Players.Join(runtime.Players.IssueToken(), "p", "10.0.0.1", out _)!;
        object first = new(), second = new();

        Assert.True(player.TryClaimPanel(first));
        Assert.True(player.TryClaimPanel(first));
        Assert.False(player.TryClaimPanel(second));
        player.ReleasePanel(first);
        Assert.True(player.TryClaimPanel(second));
    }

    [Fact]
    public void Connections_are_capped_in_total_and_per_address()
    {
        var limiter = new ConnectionLimiter(maxTotal: 3, maxPerAddress: 2);

        Assert.True(limiter.TryEnter("a"));
        Assert.True(limiter.TryEnter("a"));
        Assert.False(limiter.TryEnter("a"));
        Assert.True(limiter.TryEnter("b"));
        Assert.False(limiter.TryEnter("c"));
        limiter.Exit("a");
        Assert.True(limiter.TryEnter("c"));
        Assert.Equal(3, limiter.Open);
    }

    private static ArenaRuntime Runtime(int maxPlayers = 64, int maxPerAddress = 8)
        => new(ArenaHarness.Quiet, new DotArenaOptions
        {
            AutoStartPlugins = false,
            WorkerIsolation = WorkerIsolationMode.Off,
            Bots = new(StringComparer.Ordinal),
            MaxPlayers = maxPlayers,
            MaxPlayersPerAddress = maxPerAddress
        });
}
