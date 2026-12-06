using DotBoxD.Kernels.Policies;
using DotBoxD.Kernels.Sandbox;

namespace DotBoxD.Kernels.Tests.Policy;

public sealed class SandboxPolicyBuilderGrantCallbackResultSurpriseTests
{
    [Fact]
    public void Grant_rejects_null_configure_limits_result_without_retaining_state()
    {
        var builder = SandboxPolicyBuilder.Create();

        var exception = Assert.Throws<ArgumentNullException>(() =>
            builder.Grant(
                "probe.read",
                new { },
                SandboxEffect.HostStateRead,
                configureLimits: _ => null!));

        var policy = builder.Build();

        Assert.Equal("configureLimits", exception.ParamName);
        Assert.Empty(policy.Grants);
        Assert.False(policy.AllowedEffects.HasFlag(SandboxEffect.HostStateRead));
        Assert.NotNull(policy.ResourceLimits);
    }

    [Fact]
    public void Grant_commits_non_null_configure_limits_result()
    {
        var policy = SandboxPolicyBuilder.Create()
            .Grant(
                "probe.read",
                new { },
                SandboxEffect.HostStateRead,
                configureLimits: limits => limits with { MaxHostCalls = 7 })
            .Build();

        Assert.Contains(policy.Grants, grant => grant.Id == "probe.read");
        Assert.True(policy.AllowedEffects.HasFlag(SandboxEffect.HostStateRead));
        Assert.Equal(7, policy.ResourceLimits.MaxHostCalls);
    }
}
