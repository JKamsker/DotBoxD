using DotBoxD.Hosting;
using DotBoxD.Kernels.Model;
using DotBoxD.Kernels.Sandbox;

namespace DotBoxD.Kernels.Tests.Hosting;

public sealed class RunGrantWindowTests
{
    private static readonly DateTimeOffset Start = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Every_grant_the_run_could_have_used_is_offered_in_order()
    {
        var policy = Policy(
            Grant("game.read", Start.AddMinutes(1), "first"),
            Grant("game.*", Start.AddMinutes(2), "second"),
            Grant("*", null, "third"));

        Assert.Equal(["first", "second", "third"], Offered(policy, Start, Start.AddMinutes(3)));
        Assert.Equal(["first", "second"], Offered(policy, Start, Start.AddMinutes(1)));
        Assert.Equal(["first"], Offered(policy, Start, Start));
    }

    [Fact]
    public void Grants_that_no_call_could_have_used_are_not_offered()
    {
        var policy = Policy(
            Grant("game.read", Start, "expired before the run"),
            Grant("game.read", null, "used"),
            Grant("game.*", null, "shadowed for the whole run"));

        Assert.Equal(["used"], Offered(policy, Start, Start.AddMinutes(1)));
    }

    private static List<string> Offered(SandboxPolicy policy, DateTimeOffset start, DateTimeOffset end)
    {
        var offered = new List<string>();
        Assert.False(new RunGrantWindow(start, end).AnyGrantMatches(policy, "game.read", offered, static (grant, seen) =>
        {
            seen.Add(grant.Reason);
            return false;
        }));
        return offered;
    }

    private static CapabilityGrant Grant(string id, DateTimeOffset? expiresAt, string reason)
        => new(id, new Dictionary<string, string>(), expiresAt, Reason: reason);

    private static SandboxPolicy Policy(params CapabilityGrant[] grants)
        => new("grant-window-test", SandboxEffect.None, grants, new ResourceLimits(MaxFuel: 1));
}
