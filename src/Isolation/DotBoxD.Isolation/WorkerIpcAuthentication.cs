using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using DotBoxD.Capabilities;

namespace DotBoxD.Isolation;

/// <summary>Authenticated worker startup challenge bound to one plugin session.</summary>
public sealed record WorkerIpcChallenge(
    Guid CorrelationId,
    PluginIdentity Identity,
    long PolicyVersion,
    byte[] Nonce);

/// <summary>Worker proof returned for a startup challenge.</summary>
public sealed record WorkerIpcProof(
    Guid CorrelationId,
    PluginIdentity Identity,
    long PolicyVersion,
    byte[] Mac);

/// <summary>HMAC authenticator used to bind a worker's first IPC exchange to its host session.</summary>
public sealed class WorkerIpcAuthenticator
{
    private const int SecretBytes = 32;
    private readonly byte[] _secret;

    public WorkerIpcAuthenticator(ReadOnlySpan<byte> secret)
    {
        if (secret.Length < 16)
        {
            throw new ArgumentException("Worker authentication secrets must contain at least 16 bytes.", nameof(secret));
        }

        _secret = secret.ToArray();
    }

    public static WorkerIpcAuthenticator CreateRandom()
        => new(RandomNumberGenerator.GetBytes(SecretBytes));

    /// <summary>Creates a challenge that must be answered before worker RPC is admitted.</summary>
    public WorkerIpcChallenge CreateChallenge(CapabilitySession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        return new WorkerIpcChallenge(
            Guid.NewGuid(),
            session.Identity,
            session.PolicyVersion,
            RandomNumberGenerator.GetBytes(32));
    }

    /// <summary>Creates a proof using the secret held by the worker process.</summary>
    public WorkerIpcProof CreateProof(WorkerIpcChallenge challenge)
    {
        ArgumentNullException.ThrowIfNull(challenge);
        if (!WorkerIpcValidation.IsValid(challenge))
        {
            throw new WorkerIpcProtocolException("Worker challenge fields are invalid.");
        }

        return new WorkerIpcProof(
            challenge.CorrelationId,
            challenge.Identity,
            challenge.PolicyVersion,
            ComputeMac(_secret, challenge));
    }

    public bool Verify(
        WorkerIpcChallenge challenge,
        WorkerIpcProof proof,
        CapabilitySession session)
    {
        ArgumentNullException.ThrowIfNull(challenge);
        ArgumentNullException.ThrowIfNull(proof);
        ArgumentNullException.ThrowIfNull(session);
        if (!WorkerIpcValidation.IsValid(challenge) || !WorkerIpcValidation.IsValid(proof) ||
            proof.CorrelationId != challenge.CorrelationId ||
            proof.PolicyVersion != challenge.PolicyVersion ||
            !IdentityEquals(proof.Identity, challenge.Identity) ||
            !IdentityEquals(proof.Identity, session.Identity) ||
            proof.PolicyVersion != session.PolicyVersion)
        {
            return false;
        }

        return CryptographicOperations.FixedTimeEquals(
            proof.Mac,
            ComputeMac(_secret, challenge));
    }

    /// <summary>Exports a startup token for the worker's private environment.</summary>
    public string ExportToken() => Convert.ToBase64String(_secret);

    /// <summary>Loads a worker-side authenticator from the launch environment.</summary>
    public static WorkerIpcAuthenticator FromToken(string token)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(token);
        try
        {
            return new WorkerIpcAuthenticator(Convert.FromBase64String(token));
        }
        catch (FormatException ex)
        {
            throw new ArgumentException("Worker authentication token is not valid base64.", nameof(token), ex);
        }
    }

    private static byte[] ComputeMac(byte[] secret, WorkerIpcChallenge challenge)
    {
        var identity = Encoding.UTF8.GetBytes(challenge.Identity.Id + "\n" + challenge.Identity.Version);
        var version = new byte[sizeof(long)];
        BinaryPrimitives.WriteInt64LittleEndian(version, challenge.PolicyVersion);
        var payload = new byte[16 + 4 + challenge.Nonce.Length + identity.Length + version.Length];
        var offset = 0;
        challenge.CorrelationId.TryWriteBytes(payload.AsSpan(offset, 16));
        offset += 16;
        BinaryPrimitives.WriteInt32LittleEndian(payload.AsSpan(offset, 4), challenge.Nonce.Length);
        offset += 4;
        challenge.Nonce.CopyTo(payload, offset);
        offset += challenge.Nonce.Length;
        identity.CopyTo(payload, offset);
        offset += identity.Length;
        version.CopyTo(payload, offset);
        return HMACSHA256.HashData(secret, payload);
    }

    private static bool IdentityEquals(PluginIdentity left, PluginIdentity right)
        => string.Equals(left.Id, right.Id, StringComparison.Ordinal) &&
           string.Equals(left.Version, right.Version, StringComparison.Ordinal);
}

public sealed class WorkerIpcProtocolException(string message, Exception? innerException = null)
    : Exception(message, innerException);

internal static class WorkerIpcValidation
{
    public static bool IsValid(WorkerIpcChallenge? challenge)
        => challenge is not null && challenge.CorrelationId != Guid.Empty &&
           IsValidIdentity(challenge.Identity) && challenge.PolicyVersion > 0 &&
           challenge.Nonce is { Length: 32 };

    public static bool IsValid(WorkerIpcProof? proof)
        => proof is not null && proof.CorrelationId != Guid.Empty &&
           IsValidIdentity(proof.Identity) && proof.PolicyVersion > 0 &&
           proof.Mac is { Length: 32 };

    private static bool IsValidIdentity(PluginIdentity? identity)
        => identity is not null && !string.IsNullOrWhiteSpace(identity.Id) &&
           !string.IsNullOrWhiteSpace(identity.Version);
}
