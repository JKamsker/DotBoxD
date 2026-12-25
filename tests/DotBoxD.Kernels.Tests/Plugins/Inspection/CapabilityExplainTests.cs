using DotBoxD.Capabilities;
using Grant = DotBoxD.Capabilities.CapabilityGrant;
using Request = DotBoxD.Capabilities.CapabilityRequest;

namespace DotBoxD.Kernels.Tests.Plugins.Inspection;

public sealed class CapabilityExplainTests
{
    private static readonly PluginIdentity Identity = new("shop", "1.0.0");
    private static readonly DateTimeOffset Now = DateTimeOffset.UnixEpoch.AddYears(50);

    private static readonly CapabilityPolicy Policy = new(
        Identity,
        3,
        [new Request("files.read"), new Request("mail.send"), new Request("clock"), new Request("ungranted")],
        [
            new Grant("files.*", "/data/*", ["read", "list"]),
            new Grant("files.read", "/tmp/*", ["read"], Now.AddDays(-1)),
            new Grant("mail.send", "team", ["send"], Now.AddDays(-2)),
            new Grant("mail.*", "team", ["send"], Now.AddDays(-1)),
            new Grant("clock"),
            new Grant("unrequested")
        ]);

    [Theory]
    [InlineData("files.read", "/data/a", "read", CapabilityDenialReason.None, "covers")]
    [InlineData("files.read", "/data/a", "write", CapabilityDenialReason.ActionNotGranted, "'list', 'read', not for 'write'")]
    [InlineData("files.read", "/tmp/a", "read", CapabilityDenialReason.GrantExpired, "2019-12-31T")]
    [InlineData("files.read", "/etc/a", "read", CapabilityDenialReason.ResourceNotGranted, "'/data/*', not for '/etc/a'")]
    [InlineData("mail.send", "team", "send", CapabilityDenialReason.GrantExpired, "2019-12-31T")]
    [InlineData("mail.send", "other", "send", CapabilityDenialReason.ResourceNotGranted, "was granted, until it expired, for 'team', not for 'other'")]
    [InlineData("mail.send", "team", "read", CapabilityDenialReason.ActionNotGranted, "'send', not for 'read'")]
    [InlineData("ungranted", "x", "y", CapabilityDenialReason.NotGranted, "policy version 3")]
    [InlineData("unrequested", "x", "y", CapabilityDenialReason.NotRequested, "did not request")]
    [InlineData("files.read", null, null, CapabilityDenialReason.None, "only for '/data/*' (actions: 'list', 'read')")]
    [InlineData("clock", null, null, CapabilityDenialReason.None, "does not limit its resource or action")]
    [InlineData("clock", " ", "y", CapabilityDenialReason.ResourceNotGranted, "blank")]
    [InlineData("clock", "x", " ", CapabilityDenialReason.ActionNotGranted, "blank")]
    [InlineData("mail.send", null, null, CapabilityDenialReason.GrantExpired, "expired")]
    public void Names_the_check_that_denied(
        string capability, string? resource, string? action, CapabilityDenialReason reason, string detail)
    {
        var explanation = CapabilityAuthorizer.Explain(Policy, Session(), capability, resource, action, Now);

        Assert.Equal(reason, explanation.Reason);
        Assert.Equal(reason == CapabilityDenialReason.None, explanation.Allowed);
        Assert.Contains(detail, explanation.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void Agrees_with_authorize_for_every_combination()
    {
        CapabilitySession[] sessions = [Session(), new(Identity, 2), new(new PluginIdentity("shop", "2.0.0"), 3)];
        CapabilityPolicy[] policies = [Policy, new CapabilityPolicy(Identity, 3, Policy.Requested, Policy.Grants) { Revoked = true }];
        string[] capabilities = ["files.read", "mail.send", "clock", "ungranted", "unrequested", "unknown", "*", ""];
        string[] resources = ["/data/a", "/data/", "/tmp/a", "team", "*", " "];
        string[] actions = ["read", "send", "*", " "];
        DateTimeOffset[] times = [Now, Now.AddDays(-1), Now.AddDays(-3)];

        foreach (var policy in policies)
            foreach (var session in sessions)
                foreach (var capability in capabilities)
                    foreach (var resource in resources)
                        foreach (var action in actions)
                            foreach (var time in times)
                            {
                                var decision = CapabilityAuthorizer.Authorize(policy, session, capability, resource, action, time);
                                var explanation = CapabilityAuthorizer.Explain(policy, session, capability, resource, action, time);
                                Assert.True(
                                    decision.Allowed == explanation.Allowed,
                                    $"{capability} {resource} {action}: {explanation}");
                                Assert.Equal(explanation.Allowed, explanation.Reason == CapabilityDenialReason.None);
                            }
    }

    [Fact]
    public void Agrees_with_operation_admission()
    {
        foreach (var session in new[] { Session(), new(Identity, 2) })
            foreach (var capability in new[] { "files.read", "mail.send", "clock", "ungranted", "unrequested", "unknown" })
            {
                Assert.Equal(
                    CapabilityAuthorizer.AllowsOperation(Policy, session, capability),
                    CapabilityAuthorizer.Explain(Policy, session, capability, null, null, DateTimeOffset.UtcNow).Allowed);
            }
    }

    [Fact]
    public void Session_problems_are_named_before_grants()
    {
        using var revoked = new CancellationTokenSource();
        revoked.Cancel();

        AssertReason(null, CapabilityDenialReason.SessionMissing, "none was supplied");
        AssertReason(new(new PluginIdentity("other", "1.0.0"), 3), CapabilityDenialReason.IdentityMismatch, "'other' version '1.0.0'");
        AssertReason(new(Identity, 2), CapabilityDenialReason.PolicyNotCurrent, "version 2, but the policy is version 3");
        AssertReason(new(Identity, 3, revoked.Token), CapabilityDenialReason.PolicyNotCurrent, "revoked");
    }

    [Fact]
    public void A_hand_built_session_without_the_policy_token_is_named()
    {
        using var store = new CapabilityPolicyStore();
        var policy = store.Publish(Identity, [new Request("clock")], [new Grant("clock")]);

        var explanation = CapabilityAuthorizer.Explain(
            policy, new CapabilitySession(Identity, policy.Version), "clock", null, null, Now);

        Assert.Equal(CapabilityDenialReason.PolicyNotCurrent, explanation.Reason);
        Assert.Contains("is not bound to this policy snapshot", explanation.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void A_resource_without_an_action_is_an_argument_error()
        => Assert.Throws<ArgumentException>(() => CapabilityAuthorizer.Explain(Policy, Session(), "clock", "x", null, Now));

    [Fact]
    public void A_resource_cannot_forge_a_log_line()
    {
        var explanation = CapabilityAuthorizer.Explain(Policy, Session(), "files.read", "x'\nallowed\u2028\U000E0041", "read", Now);

        Assert.Contains("not for 'x'\uFFFDallowed\uFFFD\uFFFD'", explanation.Detail, StringComparison.Ordinal);
        Assert.Equal("x'\nallowed\u2028\U000E0041", explanation.Resource);
    }

    [Fact]
    public void Runtime_denial_text_does_not_name_the_policy()
        => Assert.Equal(
            "capability, resource, or action is not granted",
            CapabilityAuthorizer.Authorize(Policy, Session(), "files.read", "/tmp/a", "read", Now).Reason);

    private static CapabilitySession Session() => new(Identity, 3);

    private static void AssertReason(CapabilitySession? session, CapabilityDenialReason reason, string detail)
    {
        var explanation = CapabilityAuthorizer.Explain(Policy, session, "clock", null, null, Now);
        Assert.Equal(reason, explanation.Reason);
        Assert.Contains(detail, explanation.Detail, StringComparison.Ordinal);
    }
}
