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
    public ushort MinimumVersion { get; init; } = CurrentVersion;
    /// <summary>
    /// Newest wire version this endpoint accepts. Raise it above <see cref="CurrentVersion"/> only when the
    /// application supplies its own channel for that version.
    /// </summary>
    public ushort MaximumVersion { get; init; } = CurrentVersion;
    /// <summary>Application-assigned codec identifier; 1 is DotBoxD MessagePack.</summary>
    public uint CodecId { get; init; } = 1;
    /// <summary>Application-assigned feature bits this endpoint understands. DotBoxD assigns none.</summary>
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

/// <summary>Agreed connection settings. Apply the frame limit when constructing the channel.</summary>
public sealed record RpcProtocolAgreement(ushort Version, uint CodecId, ulong Features, int MaximumFrameSize);
