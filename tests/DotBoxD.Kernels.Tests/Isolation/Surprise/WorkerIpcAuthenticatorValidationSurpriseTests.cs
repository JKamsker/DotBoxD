using DotBoxD.Capabilities;
using DotBoxD.Isolation;

namespace DotBoxD.Kernels.Tests.Isolation;

public sealed class WorkerIpcAuthenticatorValidationSurpriseTests
{
    public static IEnumerable<object[]> MalformedChallenges()
    {
        var identity = new PluginIdentity("worker.plugin", "1.0.0");
        yield return [new WorkerIpcChallenge(Guid.Empty, identity, 1, new byte[32])];
        yield return [new WorkerIpcChallenge(Guid.NewGuid(), identity, 0, new byte[32])];
        yield return [new WorkerIpcChallenge(Guid.NewGuid(), identity, -1, new byte[32])];
        yield return [new WorkerIpcChallenge(Guid.NewGuid(), identity, 1, Array.Empty<byte>())];
        yield return [new WorkerIpcChallenge(Guid.NewGuid(), identity, 1, new byte[31])];
        yield return [new WorkerIpcChallenge(Guid.NewGuid(), identity, 1, null!)];
        yield return [new WorkerIpcChallenge(Guid.NewGuid(), null!, 1, new byte[32])];
    }

    [Theory]
    [MemberData(nameof(MalformedChallenges))]
    public void CreateProofRejectsMalformedChallenges(WorkerIpcChallenge challenge)
    {
        var authenticator = WorkerIpcAuthenticator.CreateRandom();

        Assert.Throws<WorkerIpcProtocolException>(() => authenticator.CreateProof(challenge));
    }

    [Fact]
    public void CreateProofCreatesVerifiableProofForAValidChallenge()
    {
        var identity = new PluginIdentity("worker.plugin", "1.0.0");
        var session = new CapabilitySession(identity, 1);
        var authenticator = WorkerIpcAuthenticator.CreateRandom();
        var challenge = authenticator.CreateChallenge(session);

        var proof = authenticator.CreateProof(challenge);

        Assert.True(authenticator.Verify(challenge, proof, session));
    }
}
