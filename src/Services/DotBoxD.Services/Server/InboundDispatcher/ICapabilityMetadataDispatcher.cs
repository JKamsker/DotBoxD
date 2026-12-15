namespace DotBoxD.Services.Server;

/// <summary>
/// Exposes capability metadata emitted by a generated service dispatcher.
/// </summary>
public interface ICapabilityMetadataDispatcher
{
    /// <summary>Gets the capability identifier declared for a wire method.</summary>
    bool TryGetCapabilityId(string methodName, out string? capabilityId);
}
