namespace DotBoxD.Kernels.Bindings;

public static class BindingAuditFields
{
    public static IReadOnlyDictionary<string, string> Create(
        string resourceKind,
        DateTimeOffset startedAt,
        string moduleHash,
        string policyHash,
        bool deterministic,
        long? bytesRead = null,
        long? bytesWritten = null)
    {
        ArgumentNullException.ThrowIfNull(moduleHash);
        ArgumentNullException.ThrowIfNull(policyHash);

        return CreateMap(resourceKind, startedAt, deterministic, bytesRead, bytesWritten, moduleHash, policyHash);
    }

    public static IReadOnlyDictionary<string, string> Create(
        string resourceKind,
        DateTimeOffset startedAt,
        bool deterministic = false,
        long? bytesRead = null,
        long? bytesWritten = null)
        => CreateMap(resourceKind, startedAt, deterministic, bytesRead, bytesWritten, moduleHash: null, policyHash: null);

    /// <summary>The fields of one sent plugin message: the standard binding fields plus <c>messageLength</c>.</summary>
    internal static IReadOnlyDictionary<string, string> CreateForPluginMessage(
        DateTimeOffset startedAt,
        string moduleHash,
        string policyHash,
        bool deterministic,
        int messageLength)
    {
        ArgumentNullException.ThrowIfNull(moduleHash);
        ArgumentNullException.ThrowIfNull(policyHash);
        ArgumentOutOfRangeException.ThrowIfNegative(messageLength);

        return CreateMap(
            "plugin-message",
            startedAt,
            deterministic,
            bytesRead: null,
            bytesWritten: null,
            moduleHash,
            policyHash,
            messageLength);
    }

    // One immutable object per audit event instead of a dictionary that SandboxAuditEvent would copy again.
    private static BindingAuditFieldMap CreateMap(
        string resourceKind,
        DateTimeOffset startedAt,
        bool deterministic,
        long? bytesRead,
        long? bytesWritten,
        string? moduleHash,
        string? policyHash,
        int? messageLength = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(resourceKind);
        RequireNonNegativeBytes(bytesRead, "bytesRead");
        RequireNonNegativeBytes(bytesWritten, "bytesWritten");
        var durationMs = deterministic ? 0 : ElapsedMs(startedAt);
        return new BindingAuditFieldMap(
            resourceKind, durationMs, deterministic, bytesRead, bytesWritten, moduleHash, policyHash, messageLength);
    }

    private static void RequireNonNegativeBytes(long? bytes, string key)
    {
        if (bytes is not null)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(bytes.Value, key);
        }
    }

    internal static Dictionary<string, string> CreateMutable(
        string resourceKind,
        DateTimeOffset startedAt,
        string moduleHash,
        string policyHash,
        bool deterministic,
        int extraCapacity,
        long? bytesRead = null,
        long? bytesWritten = null)
    {
        ArgumentNullException.ThrowIfNull(moduleHash);
        ArgumentNullException.ThrowIfNull(policyHash);

        var fields = BuildBaseFields(resourceKind, startedAt, deterministic, bytesRead, bytesWritten, extraCapacity + 2);
        fields["moduleHash"] = moduleHash;
        fields["policyHash"] = policyHash;
        return fields;
    }

    private static Dictionary<string, string> BuildBaseFields(
        string resourceKind,
        DateTimeOffset startedAt,
        bool deterministic,
        long? bytesRead,
        long? bytesWritten,
        int extraCapacity)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(resourceKind);

        const int baseFieldCount = 2;
        var optionalByteFields = (bytesRead is null ? 0 : 1) + (bytesWritten is null ? 0 : 1);
        var capacity = baseFieldCount + optionalByteFields + extraCapacity;

        var fields = new Dictionary<string, string>(capacity, StringComparer.Ordinal)
        {
            ["resourceKind"] = resourceKind,
            ["durationMs"] = deterministic ? "0.000" : DurationMs(startedAt)
        };

        AddBytes(fields, "bytesRead", bytesRead);
        AddBytes(fields, "bytesWritten", bytesWritten);
        return fields;
    }

    private static void AddBytes(IDictionary<string, string> fields, string key, long? bytes)
    {
        if (bytes is not null)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(bytes.Value, key);

            fields[key] = bytes.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
    }

    private static string DurationMs(DateTimeOffset startedAt)
        => ElapsedMs(startedAt).ToString("F3", System.Globalization.CultureInfo.InvariantCulture);

    private static double ElapsedMs(DateTimeOffset startedAt)
        => Math.Max(0, (DateTimeOffset.UtcNow - startedAt).TotalMilliseconds);
}
