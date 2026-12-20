using DotBoxD.Kernels.Sandbox;

namespace DotBoxD.Kernels.Compiler.Emitters.Records;

using DotBoxD.Kernels;

/// <summary>
/// Tracks the static record type of locals so <c>record.get</c> with a literal index has a known field type. The
/// compiler keeps one IL local per name, so a name only keeps a record type when every assignment to it (in any
/// scope) infers that same type; any other assignment, an unknown type, or a loop variable of the same name
/// forgets it for good. The validator already guarantees each assignment's type, so a remembered type is exact.
/// </summary>
internal sealed class RecordLocalTypes
{
    // A null value marks a name whose assignments disagree or are not all known records.
    private readonly Dictionary<string, SandboxType?> _types = new(StringComparer.Ordinal);

    public void Observe(string name, SandboxType? type)
    {
        var record = type is { IsRecord: true } ? type : null;
        _types[name] = _types.TryGetValue(name, out var existing)
            ? existing is not null && existing.Equals(record) ? existing : null
            : record;
    }

    public SandboxType? TypeOf(string name)
        => _types.TryGetValue(name, out var type) ? type : null;

    public static SandboxType? FieldType(CallExpression call, Func<Expression, SandboxType?> infer)
    {
        if (call.Arguments.Count != 2 ||
            call.Arguments[1] is not LiteralExpression { Value: I32Value index } ||
            infer(call.Arguments[0]) is not { IsRecord: true } recordType)
        {
            return null;
        }

        return (uint)index.Value < (uint)recordType.Arguments.Count ? recordType.Arguments[index.Value] : null;
    }
}
