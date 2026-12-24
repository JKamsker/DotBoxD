using System.Buffers.Binary;
using System.Text.Json;

namespace DotBoxD.Isolation;

/// <summary>Length-bounded JSON framing for worker startup messages.</summary>
public static class WorkerIpcProtocol
{
    private const int HeaderSize = 9;
    private static readonly byte[] Magic = "DBWI"u8.ToArray();

    public const int DefaultMaxFrameBytes = 1_048_576;

    public static async ValueTask WriteChallengeAsync(
        Stream stream,
        WorkerIpcChallenge challenge,
        CancellationToken cancellationToken = default)
    {
        Validate(challenge);
        await WriteAsync(stream, challenge, cancellationToken).ConfigureAwait(false);
    }

    public static async ValueTask WriteProofAsync(
        Stream stream,
        WorkerIpcProof proof,
        CancellationToken cancellationToken = default)
    {
        Validate(proof);
        await WriteAsync(stream, proof, cancellationToken).ConfigureAwait(false);
    }

    public static async ValueTask<WorkerIpcChallenge> ReadChallengeAsync(
        Stream stream,
        int maxFrameBytes = DefaultMaxFrameBytes,
        CancellationToken cancellationToken = default)
    {
        var challenge = await ReadAsync<WorkerIpcChallenge>(stream, maxFrameBytes, cancellationToken).ConfigureAwait(false);
        Validate(challenge);
        return challenge;
    }

    public static async ValueTask<WorkerIpcProof> ReadProofAsync(
        Stream stream,
        int maxFrameBytes = DefaultMaxFrameBytes,
        CancellationToken cancellationToken = default)
    {
        var proof = await ReadAsync<WorkerIpcProof>(stream, maxFrameBytes, cancellationToken).ConfigureAwait(false);
        Validate(proof);
        return proof;
    }

    private static async ValueTask WriteAsync<T>(Stream stream, T value, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(stream);
        var payload = JsonSerializer.SerializeToUtf8Bytes(value);
        if (payload.Length > DefaultMaxFrameBytes)
        {
            throw new WorkerIpcProtocolException("Worker IPC payload exceeds the default frame limit.");
        }

        var header = new byte[HeaderSize];
        Magic.CopyTo(header, 0);
        header[4] = 1;
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(5), payload.Length);
        await stream.WriteAsync(header, cancellationToken).ConfigureAwait(false);
        await stream.WriteAsync(payload, cancellationToken).ConfigureAwait(false);
        await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async ValueTask<T> ReadAsync<T>(
        Stream stream,
        int maxFrameBytes,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (maxFrameBytes < 1 || maxFrameBytes > DefaultMaxFrameBytes)
        {
            throw new ArgumentOutOfRangeException(nameof(maxFrameBytes));
        }

        var header = new byte[HeaderSize];
        await ReadExactlyAsync(stream, header, cancellationToken).ConfigureAwait(false);
        if (!header.AsSpan(0, 4).SequenceEqual(Magic) || header[4] != 1)
        {
            throw new WorkerIpcProtocolException("Worker IPC frame header is invalid.");
        }

        var length = BinaryPrimitives.ReadInt32LittleEndian(header.AsSpan(5));
        if (length < 1 || length > maxFrameBytes)
        {
            throw new WorkerIpcProtocolException("Worker IPC frame length is invalid.");
        }

        var payload = new byte[length];
        await ReadExactlyAsync(stream, payload, cancellationToken).ConfigureAwait(false);
        try
        {
            return JsonSerializer.Deserialize<T>(payload) ?? throw new WorkerIpcProtocolException("Worker IPC payload is empty.");
        }
        catch (JsonException ex)
        {
            throw new WorkerIpcProtocolException("Worker IPC payload is malformed.", ex);
        }
    }

    private static void Validate(WorkerIpcChallenge challenge)
    {
        if (!WorkerIpcValidation.IsValid(challenge))
        {
            throw new WorkerIpcProtocolException("Worker challenge fields are invalid.");
        }
    }

    private static void Validate(WorkerIpcProof proof)
    {
        if (!WorkerIpcValidation.IsValid(proof))
        {
            throw new WorkerIpcProtocolException("Worker proof fields are invalid.");
        }
    }

    private static async ValueTask ReadExactlyAsync(Stream stream, Memory<byte> destination, CancellationToken cancellationToken)
    {
        var offset = 0;
        while (offset < destination.Length)
        {
            var read = await stream.ReadAsync(destination[offset..], cancellationToken).ConfigureAwait(false);
            if (read == 0)
            {
                throw new WorkerIpcProtocolException("Worker IPC ended before a complete frame was received.");
            }

            offset += read;
        }
    }
}
