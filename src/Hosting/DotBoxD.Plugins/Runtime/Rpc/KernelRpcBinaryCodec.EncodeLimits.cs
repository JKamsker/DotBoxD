namespace DotBoxD.Plugins;

using System.Buffers;
using System.Text;
using DotBoxD.Kernels.Model;

public static partial class KernelRpcBinaryCodec
{
    private static void WriteItems(
        IBufferWriter<byte> writer,
        ReadOnlySpan<KernelRpcValue> items,
        int depth,
        ref int itemCount)
    {
        var nextDepth = EnterEncodeCollection(depth);
        ReserveEncodeItems(items.Length, ref itemCount);
        WriteLength(writer, items.Length);
        foreach (var item in items)
        {
            WriteValue(writer, item, nextDepth, ref itemCount);
        }
    }

    private static int EnterEncodeCollection(int depth)
    {
        var nextDepth = depth + 1;
        if (nextDepth > MaxDecodeDepth)
        {
            throw new ArgumentException("Server extension payload exceeds the maximum nesting depth.");
        }

        return nextDepth;
    }

    private static void ReserveEncodeItems(int count, ref int itemCount)
    {
        if (count < 0 || itemCount > MaxDecodeItems - count)
        {
            throw new ArgumentException("Server extension payload contains too many items.");
        }

        itemCount += count;
    }
}

// Mirrors the sandbox's input shape accounting (SandboxValueShapeMeter) so an argument payload that the
// kernel would reject anyway is refused while decoding, before its strings and arrays are allocated.
internal sealed class DecodeBudget(ResourceLimits limits)
{
    // Worst-case wire bytes per decoded node: kind byte plus a 16-byte GUID (larger than any prefix).
    private const long MaxNodeBytes = 17;
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);
    private long _stringBytes;
    private long _elements;

    // Strings dominate legitimate payloads: UTF-8 needs at most 3 bytes per UTF-16 char, and the
    // sandbox charges 2 bytes per char, so MaxTotalStringBytes allows at most 1.5x that many wire bytes.
    public long MaxPayloadBytes(int maxNodes)
    {
        var strings = limits.MaxTotalStringBytes > long.MaxValue / 2
            ? long.MaxValue / 2
            : limits.MaxTotalStringBytes + (limits.MaxTotalStringBytes / 2);
        return strings + (MaxNodeBytes * (maxNodes + 1L));
    }

    public void ChargeString(ReadOnlySpan<byte> utf8)
    {
        // A string's UTF-16 length is at most its UTF-8 byte count, and at least a third of it.
        if (utf8.Length / 3 > limits.MaxStringLength)
        {
            throw Exhausted("string length");
        }

        var chars = StrictUtf8.GetCharCount(utf8);
        _stringBytes += chars * 2L;
        if (chars > limits.MaxStringLength)
        {
            throw Exhausted("string length");
        }

        if (_stringBytes > limits.MaxTotalStringBytes)
        {
            throw Exhausted("total string byte");
        }
    }

    public void ChargeCollection(KernelRpcValueKind kind, int count, int depth)
    {
        if (depth > limits.MaxCollectionDepth)
        {
            throw Exhausted("collection depth");
        }

        var elements = kind == KernelRpcValueKind.Map ? count / 2 : count;
        if (kind == KernelRpcValueKind.Map ? elements > limits.MaxMapEntries : elements > limits.MaxListLength)
        {
            throw Exhausted(kind == KernelRpcValueKind.Map ? "map entry" : "list length");
        }

        _elements += elements;
        if (_elements > limits.MaxTotalCollectionElements)
        {
            throw Exhausted("collection element");
        }
    }

    private static FormatException Exhausted(string limit)
        => new($"Server extension payload exceeds the kernel's {limit} limit.");
}
