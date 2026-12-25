namespace DotBoxD.Services.Protocol;

/// <summary>Public inputs to optional connection negotiation, before any RPC frame is sent.</summary>
public sealed record RpcProtocolOffer
{
    /// <summary>
    /// The wire version this library implements. Version 1 is the frame layout and envelopes that peers
    /// without negotiation already use.
    /// </summary>
    public const ushort CurrentVersion = 1;

    /// <summary>Oldest wire version this endpoint accepts.</summary>
    public ushort MinimumVersion { get; init; } = 1;
    /// <summary>
    /// Newest wire version this endpoint accepts. DotBoxD assigns wire versions. An application with its own
    /// frame layout or payload format announces that with its own <see cref="CodecId"/> instead.
    /// </summary>
    public ushort MaximumVersion { get; init; } = CurrentVersion;
    /// <summary>
    /// Codec identifier; 1 is DotBoxD MessagePack. IDs below 1024 are reserved for DotBoxD, and applications
    /// assign the others.
    /// </summary>
    public uint CodecId { get; init; } = 1;
    /// <summary>
    /// Feature bits this endpoint understands. Applications assign the low 32 bits. The high 32 bits are
    /// reserved for DotBoxD, which assigns none yet.
    /// </summary>
    public ulong SupportedFeatures { get; init; }
    /// <summary>Feature bits the remote must support; a subset of <see cref="SupportedFeatures"/>.</summary>
    public ulong RequiredFeatures { get; init; }
    /// <summary>Largest whole frame, header included, this endpoint accepts.</summary>
    public int MaximumFrameSize { get; init; } = MessageFramer.MaxMessageSize;
    /// <summary>
    /// Optional 64-character SHA-256 hex contract fingerprint, such as <c>RpcContractManifest.Fingerprint</c>.
    /// If either endpoint sets it, both must set the same value.
    /// </summary>
    public string? ContractFingerprint { get; init; }
}

/// <summary>Agreed connection settings. Apply them when constructing the channel.</summary>
public sealed record RpcProtocolAgreement
{
    /// <summary>Wire version both endpoints use from the first frame on.</summary>
    public ushort Version { get; init; }
    /// <summary>Codec both endpoints use.</summary>
    public uint CodecId { get; init; }
    /// <summary>Feature bits both endpoints support.</summary>
    public ulong Features { get; init; }
    /// <summary>Largest whole frame, header included, either endpoint may send.</summary>
    public int MaximumFrameSize { get; init; }
}
