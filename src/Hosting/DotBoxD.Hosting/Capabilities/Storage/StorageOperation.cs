using DotBoxD.Capabilities;

namespace DotBoxD.Hosting.Capabilities.Storage;

/// <summary>Admission and byte accounting for one brokered storage operation.</summary>
internal sealed class StorageOperation(CapabilityOperationAdmission admission, CapabilityBrokerContext context) : IDisposable
{
    private bool _admitted;

    public DateTimeOffset Started { get; } = DateTimeOffset.UtcNow;

    public long BytesRead { get; set; }

    public long BytesWritten { get; set; }

    public void Admit()
    {
        if (!admission.TryEnter(context.Session.Identity.Id, context.Limits.MaxConcurrentOperations))
        {
            throw new CapabilityStorageException("Storage operation concurrency limit was exceeded.");
        }

        _admitted = true;
    }

    public void Dispose()
    {
        if (_admitted)
        {
            _admitted = false;
            admission.Exit(context.Session.Identity.Id);
        }
    }
}
