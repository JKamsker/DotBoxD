namespace DotBoxD.Capabilities;

/// <summary>Resource budgets applied by brokered operations.</summary>
public sealed record CapabilityResourceLimits(
    long MaxBytesRead = 1_048_576,
    long MaxBytesWritten = 1_048_576,
    int MaxConcurrentOperations = 8,
    TimeSpan? OperationTimeout = null,
    long MaxStoredBytes = 16_777_216,
    int MaxStoredFiles = 256,
    int MaxHttpRequestsPerMinute = 60)
{
    public TimeSpan EffectiveOperationTimeout => OperationTimeout ?? TimeSpan.FromSeconds(30);
}

/// <summary>Bounded resource usage reported for one plugin identity.</summary>
public sealed record CapabilityUsage(
    long BytesRead = 0,
    long BytesWritten = 0,
    long StoredBytes = 0,
    int StoredFiles = 0,
    int ActiveOperations = 0);

/// <summary>Host-owned context supplied to a broker implementation.</summary>
public sealed record CapabilityBrokerContext(
    CapabilitySession Session,
    CapabilityPolicy Policy,
    CapabilityResourceLimits Limits,
    ICapabilityAuditSink? Audit = null)
{
    public CapabilityResourceLimits Limits { get; } =
        Limits.MaxBytesRead >= 0 && Limits.MaxBytesWritten >= 0 && Limits.MaxConcurrentOperations > 0 &&
        Limits.MaxStoredBytes >= 0 && Limits.MaxStoredFiles > 0 && Limits.MaxHttpRequestsPerMinute > 0 &&
        Limits.EffectiveOperationTimeout > TimeSpan.Zero && Limits.EffectiveOperationTimeout.TotalMilliseconds <= int.MaxValue
            ? Limits
            : throw new ArgumentOutOfRangeException(nameof(Limits));

    public ICapabilityAuditSink AuditSink => Audit ?? NullCapabilityAuditSink.Instance;
}

/// <summary>Bounded response from brokered HTTP GET.</summary>
public sealed record CapabilityHttpResponse(
    int StatusCode,
    IReadOnlyDictionary<string, string> Headers,
    byte[] Body);

/// <summary>Shared broker contract for worker and host-side capability calls.</summary>
public interface ICapabilityBroker
{
    ValueTask<CapabilityHttpResponse> GetHttpAsync(
        CapabilityBrokerContext context,
        Uri uri,
        CancellationToken cancellationToken = default);

    ValueTask<byte[]> ReadFileAsync(
        CapabilityBrokerContext context,
        string path,
        CancellationToken cancellationToken = default);

    ValueTask WriteFileAsync(
        CapabilityBrokerContext context,
        string path,
        ReadOnlyMemory<byte> contents,
        CancellationToken cancellationToken = default);
}
