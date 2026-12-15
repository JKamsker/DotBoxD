namespace DotBoxD.Hosting.Capabilities;

/// <summary>Outcome of <see cref="CapabilityStorageBroker.ReconcileAsync"/>.</summary>
/// <param name="RemovedTemporaryFiles">Stale temporary files removed from the private roots.</param>
/// <param name="StoredBytes">Bytes stored in the private roots after cleanup.</param>
/// <param name="StoredFiles">Entries counted toward the file quota after cleanup.</param>
public sealed record CapabilityStorageReconcileResult(int RemovedTemporaryFiles, long StoredBytes, int StoredFiles);
