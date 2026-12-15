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
    private const int MaxTextLength = 256;
    private readonly Queue<CapabilityAuditEvent> _entries = new();
    private readonly int _capacity;

    public CapabilityAuditBuffer(int capacity = 256)
        => _capacity = capacity > 0 ? capacity : throw new ArgumentOutOfRangeException(nameof(capacity));

    public void Record(CapabilityAuditEvent auditEvent)
    {
        if (auditEvent is null)
        {
            throw new ArgumentNullException(nameof(auditEvent));
        }
        var bounded = auditEvent with
        {
            Operation = Bound(auditEvent.Operation),
            Resource = Bound(auditEvent.Resource),
            Reason = Bound(auditEvent.Reason)
        };
        lock (_entries)
        {
            if (_entries.Count == _capacity)
            {
                _entries.Dequeue();
            }
            _entries.Enqueue(bounded);
        }
    }

    public IReadOnlyList<CapabilityAuditEvent> Snapshot()
    {
        lock (_entries)
        {
            return _entries.ToArray();
        }
    }

    private static string Bound(string? value)
        => string.IsNullOrEmpty(value) || value.Length <= MaxTextLength
            ? value ?? string.Empty
            : value[..MaxTextLength];
}
