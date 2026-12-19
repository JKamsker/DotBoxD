using DotArena.Contracts;
using DotArena.Engine.Simulation;
using DotArena.Server.Plugins.Hosting;
using DotBoxD.Kernels;

namespace DotArena.Tests.Server.Security;

public sealed class ScannerAndPolicyTests
{
    [Fact]
    public async Task Reveal_requires_owned_scanner_an_equipped_observer_and_range()
    {
        var fixture = await ServerFixture.CreateAsync(("me", 100, 100, 100), ("weak", 300, 100, 50), ("far", 900, 100, 50));
        var world = fixture.RpcWorld("perks", ArenaCapabilities.ScanReveal);

        // Scanner is not offered by anyone yet.
        Assert.False(await world.Dots.RevealBandAsync("weak", "me"));

        fixture.Perks.Offer("perks", [ServerFixture.Scanner]);
        Assert.False(await world.Dots.RevealBandAsync("weak", "me")); // observer has not equipped it

        await fixture.Harness.StepAsync(new LoadoutCommand("me", ["scanner"]));
        Assert.True(await world.Dots.RevealBandAsync("weak", "me"));
        Assert.False(await world.Dots.RevealBandAsync("far", "me"));   // beyond scan radius
        Assert.False(await world.Dots.RevealBandAsync("me", "me"));    // never about yourself

        var hints = fixture.Services.Hints.For("me", fixture.Harness.Tick);
        Assert.Equal(("weak", -1), Assert.Single(hints));
        Assert.Empty(fixture.Services.Hints.For("weak", fixture.Harness.Tick));
    }

    [Fact]
    public async Task Another_plugin_cannot_publish_hints_for_a_perk_it_does_not_own()
    {
        var fixture = await ServerFixture.CreateAsync(("me", 100, 100, 100), ("weak", 300, 100, 50));
        fixture.Perks.Offer("perks", [ServerFixture.Scanner]);
        await fixture.Harness.StepAsync(new LoadoutCommand("me", ["scanner"]));

        var intruder = fixture.RpcWorld("bots", ArenaCapabilities.ScanReveal);

        Assert.False(await intruder.Dots.RevealBandAsync("weak", "me"));
    }

    [Fact]
    public void Policy_grants_only_what_the_ir_needs_and_the_plugin_is_allowed()
    {
        var grants = new PluginGrants("perks", [ArenaCapabilities.DotNearby, ArenaCapabilities.ScanReveal]);
        string[] required = [ArenaCapabilities.DotNearby, ArenaCapabilities.ExactPower, RuntimeCapabilityIds.Async];

        var policy = ArenaPolicy.For(grants, required, new ArenaLimits().Extension);

        Assert.True(policy.GrantsCapability(ArenaCapabilities.DotNearby, policy.GrantClock));
        Assert.False(policy.GrantsCapability(ArenaCapabilities.ScanReveal, policy.GrantClock));
        Assert.False(policy.GrantsCapability(ArenaCapabilities.ExactPower, policy.GrantClock));
        Assert.Equal([ArenaCapabilities.ExactPower], ArenaPolicy.Missing(grants, required));
    }

    [Theory]
    [InlineData(-5000, -100)]
    [InlineData(5000, 100)]
    [InlineData(33, 33)]
    public void Each_perk_answer_is_bounded_before_composition(int answer, int expected)
        => Assert.Equal(expected, PerkHookRules.Bound(answer));

    [Fact]
    public async Task Hints_are_capped_per_observer()
    {
        var dots = new List<(string, int, int, int)> { ("me", 1000, 1000, 100) };
        dots.AddRange(Enumerable.Range(0, 80).Select(i => ("t" + i, 1000 + i, 1010, 100)));
        var fixture = await ServerFixture.CreateAsync([.. dots]);
        fixture.Perks.Offer("perks", [ServerFixture.Scanner]);
        await fixture.Harness.StepAsync(new LoadoutCommand("me", ["scanner"]));
        var world = fixture.RpcWorld("perks", ArenaCapabilities.ScanReveal);

        for (var i = 0; i < 80; i++)
        {
            await world.Dots.RevealBandAsync("t" + i, "me");
        }

        Assert.Equal(64, fixture.Services.Hints.For("me", fixture.Harness.Tick).Count);
    }
}
