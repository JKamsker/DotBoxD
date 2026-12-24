using DotBoxD.Capabilities;
using DotBoxD.Isolation;

namespace DotBoxD.Kernels.Tests.Isolation;

public sealed class WorkerIpcProtocolAuthenticationValidationSurpriseTests
{
    public static TheoryData<WorkerIpcChallenge> InvalidChallenges => new()
    {
        new WorkerIpcChallenge(Guid.Empty, Identity, 1, new byte[32]),
        new WorkerIpcChallenge(Guid.NewGuid(), Identity, 0, new byte[32]),
        new WorkerIpcChallenge(Guid.NewGuid(), Identity, 1, Array.Empty<byte>()),
    };

    public static TheoryData<WorkerIpcProof> InvalidProofs => new()
    {
        new WorkerIpcProof(Guid.Empty, Identity, 1, new byte[32]),
        new WorkerIpcProof(Guid.NewGuid(), Identity, 0, new byte[32]),
        new WorkerIpcProof(Guid.NewGuid(), Identity, 1, Array.Empty<byte>()),
    };

    [Theory]
    [MemberData(nameof(InvalidChallenges))]
    public async Task WriteChallengeAsync_rejects_invalid_fields_before_writing(WorkerIpcChallenge challenge)
    {
        await using var stream = new MemoryStream();

        await Assert.ThrowsAsync<WorkerIpcProtocolException>(() =>
            WorkerIpcProtocol.WriteChallengeAsync(stream, challenge).AsTask());

        Assert.Empty(stream.ToArray());
    }

    [Theory]
    [MemberData(nameof(InvalidProofs))]
    public async Task WriteProofAsync_rejects_invalid_fields_before_writing(WorkerIpcProof proof)
    {
        await using var stream = new MemoryStream();

        await Assert.ThrowsAsync<WorkerIpcProtocolException>(() =>
            WorkerIpcProtocol.WriteProofAsync(stream, proof).AsTask());

        Assert.Empty(stream.ToArray());
    }

    [Fact]
    public async Task Valid_authentication_messages_round_trip()
    {
        var challenge = new WorkerIpcChallenge(Guid.NewGuid(), Identity, 1, CreatePayload(1));
        var proof = new WorkerIpcProof(Guid.NewGuid(), Identity, 1, CreatePayload(33));

        await using var challengeStream = new MemoryStream();
        await WorkerIpcProtocol.WriteChallengeAsync(challengeStream, challenge);
        challengeStream.Position = 0;
        var roundTrippedChallenge = await WorkerIpcProtocol.ReadChallengeAsync(challengeStream);

        await using var proofStream = new MemoryStream();
        await WorkerIpcProtocol.WriteProofAsync(proofStream, proof);
        proofStream.Position = 0;
        var roundTrippedProof = await WorkerIpcProtocol.ReadProofAsync(proofStream);

        Assert.Equal(challenge.CorrelationId, roundTrippedChallenge.CorrelationId);
        Assert.Equal(challenge.Identity, roundTrippedChallenge.Identity);
        Assert.Equal(challenge.PolicyVersion, roundTrippedChallenge.PolicyVersion);
        Assert.Equal(challenge.Nonce, roundTrippedChallenge.Nonce);
        Assert.Equal(proof.CorrelationId, roundTrippedProof.CorrelationId);
        Assert.Equal(proof.Identity, roundTrippedProof.Identity);
        Assert.Equal(proof.PolicyVersion, roundTrippedProof.PolicyVersion);
        Assert.Equal(proof.Mac, roundTrippedProof.Mac);
    }

    private static byte[] CreatePayload(int start)
    {
        return Enumerable.Range(start, 32).Select(static value => (byte)value).ToArray();
    }

    private static PluginIdentity Identity { get; } = new("worker.protocol", "1");
}
