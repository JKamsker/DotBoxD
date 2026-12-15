using MessagePack;

namespace DotBoxD.Codecs.MessagePack;

// MessagePackSecurity.UntrustedData bounds nesting depth but not collection length, so a one-byte element
// (for example an empty array, 0x90) per wire byte lets a frame decode into millions of host objects. This
// walks the token stream once, without allocating or decoding values, and sums every declared array length
// and map entry; it stops as soon as the budget is exceeded, typically at the first oversized header.
internal static class MessagePackElementBudget
{
    public static bool IsWithin(ReadOnlyMemory<byte> payload, long maxElements)
    {
        var reader = new MessagePackReader(payload);
        long elements = 0;
        try
        {
            while (!reader.End)
            {
                switch (reader.NextMessagePackType)
                {
                    case MessagePackType.Array:
                        elements += reader.ReadArrayHeader();
                        break;
                    case MessagePackType.Map:
                        elements += 2L * reader.ReadMapHeader();
                        break;
                    default:
                        reader.Skip();
                        break;
                }

                if (elements > maxElements)
                {
                    return false;
                }
            }
        }
        catch (Exception ex) when (ex is MessagePackSerializationException or EndOfStreamException)
        {
            // Malformed input: the real decoder rejects it with its normal error.
        }

        return true;
    }
}
