namespace DotBoxD.Capabilities;

/// <summary>Bounded, credential-free audit information for a broker decision.</summary>
public sealed record CapabilityAuditEvent(
    DateTimeOffset Timestamp,
    Guid CorrelationId,
    PluginIdentity Identity,
    long PolicyVersion,
    string Operation,
    string Resource,
    bool Allowed,
    string Reason,
    long BytesRead = 0,
    long BytesWritten = 0,
    TimeSpan? Duration = null);

/// <summary>Receives capability decisions. Implementations must bound storage and redact values.</summary>
public interface ICapabilityAuditSink
{
    void Record(CapabilityAuditEvent auditEvent);
}

/// <summary>Audit sink that intentionally discards events.</summary>
public sealed class NullCapabilityAuditSink : ICapabilityAuditSink
{
    public static NullCapabilityAuditSink Instance { get; } = new();

    private NullCapabilityAuditSink() { }

    public void Record(CapabilityAuditEvent auditEvent) { }
}

/// <summary>Thread-safe rolling history for the administrative view of a broker.</summary>
public sealed class CapabilityAuditBuffer : ICapabilityAuditSink
{
    private readonly Queue<CapabilityAuditEvent> _entries = new();
    private readonly int _capacity;

    public CapabilityAuditBuffer(int capacity = 256)
        => _capacity = capacity > 0 ? capacity : throw new ArgumentOutOfRangeException(nameof(capacity));

    public void Record(CapabilityAuditEvent auditEvent)
    {
        lock (_entries)
        {
            if (_entries.Count == _capacity)
            {
                _entries.Dequeue();
            }
            _entries.Enqueue(auditEvent);
        }
    }

    public IReadOnlyList<CapabilityAuditEvent> Snapshot()
    {
        lock (_entries)
        {
            return _entries.ToArray();
        }
    }
}
