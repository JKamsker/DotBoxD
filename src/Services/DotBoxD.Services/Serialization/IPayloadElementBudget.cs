namespace DotBoxD.Services.Serialization;

/// <summary>
/// Optional <see cref="ISerializer"/> capability: bounds how much an untrusted payload would expand when
/// decoded, without decoding it. A peer with <c>RpcPeerOptions.MaxInboundDecodedElements</c> set uses it
/// to reject a request, response, or stream item from the remote peer that declares more collection elements
/// than allowed before anything is materialized. Serializers that do not implement it are not element-budgeted.
/// </summary>
public interface IPayloadElementBudget
{
    /// <summary>
    /// Returns <see langword="false"/> when <paramref name="payload"/> declares more than
    /// <paramref name="maxElements"/> collection elements (array items and map entries, summed over all
    /// nesting levels). Malformed payloads return <see langword="true"/> and are left to the decoder to reject.
    /// </summary>
    bool IsWithinElementBudget(ReadOnlyMemory<byte> payload, long maxElements);
}
