namespace DotBoxD.Plugins;

using System.Buffers;
using System.Buffers.Binary;
using System.Text;
using DotBoxD.Kernels.Model;
using DotBoxD.Plugins.Runtime.Rpc;

/// <summary>
/// Encodes server extension IR values as a small binary payload: one value-kind byte followed by only the
/// active scalar or child sequence. The IPC layer transports the resulting bytes as an ordinary binary
/// argument, avoiding reflection-bound DTO maps and repeated string kind tags on the wire.
/// </summary>
/// <remarks>
/// The encode side writes into an <see cref="IBufferWriter{T}"/> so the hot push path can supply a pooled
/// buffer and hand its written span straight to the transport. The <c>byte[]</c>-returning overloads stay for
/// server-extension callers and tests; they encode through a pooled writer and copy once at the boundary.
/// </remarks>
public static partial class KernelRpcBinaryCodec
{
    private const int MaxDecodeDepth = 64;
    private const int MaxDecodeItems = 10_000;
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    public static byte[] EncodeArguments(IReadOnlyList<KernelRpcValue> arguments)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        using var writer = PooledRpcBufferWriter.Rent();
        EncodeArguments(arguments, writer);
        return writer.WrittenMemory.ToArray();
    }

    /// <summary>Encodes <paramref name="arguments"/> into <paramref name="writer"/> without an intermediate array.</summary>
    public static void EncodeArguments(IReadOnlyList<KernelRpcValue> arguments, IBufferWriter<byte> writer)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(writer);
        var itemCount = 0;
        ReserveEncodeItems(arguments.Count, ref itemCount);
        WriteLength(writer, arguments.Count);
        for (var i = 0; i < arguments.Count; i++)
        {
            WriteValue(writer, arguments[i], 0, ref itemCount);
        }
    }

    public static KernelRpcValue[] DecodeArguments(ReadOnlyMemory<byte> payload)
    {
        var reader = new Reader(payload.Span, budget: null);
        return DecodeArguments(ref reader);
    }

    /// <summary>
    /// Decodes untrusted server extension arguments under a kernel's <paramref name="limits"/>: a payload
    /// larger than those limits could encode is rejected before decoding, and string length, total string
    /// bytes, list length, map entries, collection depth and total elements are enforced while decoding,
    /// before each string or collection is allocated. Violations throw <see cref="FormatException"/>.
    /// </summary>
    public static KernelRpcValue[] DecodeArguments(ReadOnlyMemory<byte> payload, ResourceLimits limits)
    {
        ArgumentNullException.ThrowIfNull(limits);
        var budget = new DecodeBudget(limits);
        if (payload.Length > budget.MaxPayloadBytes(MaxDecodeItems))
        {
            throw new FormatException("Server extension payload is larger than the kernel's resource limits allow.");
        }

        var reader = new Reader(payload.Span, budget);
        return DecodeArguments(ref reader);
    }

    private static KernelRpcValue[] DecodeArguments(ref Reader reader)
    {
        var count = reader.ReadLength();
        reader.ReserveItems(count);
        var values = count == 0 ? Array.Empty<KernelRpcValue>() : new KernelRpcValue[count];
        for (var i = 0; i < count; i++)
        {
            values[i] = ReadValue(ref reader, 0);
        }

        reader.EnsureConsumed();
        return values;
    }

    public static byte[] EncodeValue(KernelRpcValue value)
    {
        using var writer = PooledRpcBufferWriter.Rent();
        EncodeValue(value, writer);
        return writer.WrittenMemory.ToArray();
    }

    /// <summary>Encodes <paramref name="value"/> into <paramref name="writer"/> without an intermediate array.</summary>
    public static void EncodeValue(KernelRpcValue value, IBufferWriter<byte> writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        var itemCount = 0;
        WriteValue(writer, value, 0, ref itemCount);
    }

    public static KernelRpcValue DecodeValue(ReadOnlyMemory<byte> payload)
    {
        var reader = new Reader(payload.Span, budget: null);
        var value = ReadValue(ref reader, 0);
        reader.EnsureConsumed();
        return value;
    }

    // Writes the UTF-8 bytes straight into the writer's span: GetByteCount sizes the rent and GetSpan/GetBytes
    // fills it in place, so there is no per-string transient byte[] (the array the old MemoryStream path leaked).
    private static void WriteString(IBufferWriter<byte> writer, string value)
    {
        try
        {
            var byteCount = StrictUtf8.GetByteCount(value);
            WriteLength(writer, byteCount);
            if (byteCount == 0)
            {
                return;
            }

            var span = writer.GetSpan(byteCount);
            var written = StrictUtf8.GetBytes(value, span);
            writer.Advance(written);
        }
        catch (EncoderFallbackException ex)
        {
            throw new ArgumentException("Server extension payload contains invalid UTF-16.", nameof(value), ex);
        }
    }

    private static void WriteGuid(IBufferWriter<byte> writer, Guid value)
    {
        value.TryWriteBytes(writer.GetSpan(16));   // 16 raw bytes; write/read share layout → order-symmetric
        writer.Advance(16);
    }

    private static void WriteInt32(IBufferWriter<byte> writer, int value)
    {
        var span = writer.GetSpan(sizeof(int));
        BinaryPrimitives.WriteInt32LittleEndian(span, value);
        writer.Advance(sizeof(int));
    }

    private static void WriteInt64(IBufferWriter<byte> writer, long value)
    {
        var span = writer.GetSpan(sizeof(long));
        BinaryPrimitives.WriteInt64LittleEndian(span, value);
        writer.Advance(sizeof(long));
    }

    private static void WriteLength(IBufferWriter<byte> writer, int value)
    {
        if (value < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(value), "Server extension payload lengths must be non-negative.");
        }

        var remaining = (uint)value;
        while (remaining >= 0x80)
        {
            WriteByte(writer, (byte)((remaining & 0x7F) | 0x80));
            remaining >>= 7;
        }

        WriteByte(writer, (byte)remaining);
    }

    private static void WriteByte(IBufferWriter<byte> writer, byte value)
    {
        var span = writer.GetSpan(1);
        span[0] = value;
        writer.Advance(1);
    }

    private ref struct Reader
    {
        private ReadOnlySpan<byte> _remaining;
        private readonly DecodeBudget? _budget;
        private int _items;

        public Reader(ReadOnlySpan<byte> payload, DecodeBudget? budget)
        {
            _remaining = payload;
            _items = 0;
            _budget = budget;
        }

        public byte ReadByte()
        {
            if (_remaining.IsEmpty)
            {
                throw new FormatException("Server extension payload ended unexpectedly.");
            }

            var value = _remaining[0];
            _remaining = _remaining[1..];
            return value;
        }

        public int ReadInt32()
        {
            var bytes = Read(sizeof(int));
            return BinaryPrimitives.ReadInt32LittleEndian(bytes);
        }

        public long ReadInt64()
        {
            var bytes = Read(sizeof(long));
            return BinaryPrimitives.ReadInt64LittleEndian(bytes);
        }

        public Guid ReadGuid() => new(Read(16));

        public int ReadLength()
        {
            ulong result = 0;
            var shift = 0;
            while (shift < 35)
            {
                var next = ReadByte();
                result |= (ulong)(next & 0x7F) << shift;
                if ((next & 0x80) == 0)
                {
                    if (result > int.MaxValue)
                    {
                        throw new FormatException("Server extension payload contains an invalid length prefix.");
                    }

                    return (int)result;
                }

                shift += 7;
            }

            throw new FormatException("Server extension payload contains an invalid length prefix.");
        }

        public string ReadString()
        {
            var length = ReadLength();
            try
            {
                var bytes = Read(length);
                _budget?.ChargeString(bytes);
                return StrictUtf8.GetString(bytes);
            }
            catch (DecoderFallbackException ex)
            {
                throw new FormatException("Server extension payload contains invalid UTF-8.", ex);
            }
        }

        public void ReserveItems(int count)
        {
            if (count < 0 || _items > MaxDecodeItems - count)
            {
                throw new FormatException("Server extension payload contains too many items.");
            }

            _items += count;
        }

        public readonly void ChargeCollection(KernelRpcValueKind kind, int count, int depth)
            => _budget?.ChargeCollection(kind, count, depth);

        public void EnsureConsumed()
        {
            if (!_remaining.IsEmpty)
            {
                throw new FormatException("Server extension payload contains trailing bytes.");
            }
        }

        private ReadOnlySpan<byte> Read(int length)
        {
            if (length < 0 || _remaining.Length < length)
            {
                throw new FormatException("Server extension payload ended unexpectedly.");
            }

            var bytes = _remaining[..length];
            _remaining = _remaining[length..];
            return bytes;
        }
    }
}
