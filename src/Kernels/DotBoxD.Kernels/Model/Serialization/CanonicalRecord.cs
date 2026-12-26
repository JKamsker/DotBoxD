namespace DotBoxD.Kernels.Model;

/// <summary>One field of a <see cref="CanonicalRecord"/>: text, a nested record, or nothing.</summary>
internal readonly struct CanonicalField
{
    private CanonicalField(string? text, CanonicalRecord? record)
    {
        Text = text;
        Record = record;
    }

    public string? Text { get; }

    public CanonicalRecord? Record { get; }

    public static implicit operator CanonicalField(string? text) => new(text, record: null);

    public static implicit operator CanonicalField(CanonicalRecord? record) => new(text: null, record);

    /// <summary>Length and backslash count of this field once escaped, as its record contains it.</summary>
    public (long Length, long Backslashes) MeasureEscaped()
        => Record is not null
            ? (Record.Length + Record.Backslashes, 2 * Record.Backslashes)
            : CanonicalTextWriter.MeasureEscaped(Text ?? "");
}

/// <summary>
/// A record of the canonical form that <see cref="CanonicalEncoding.Record(string?[])"/> would build as a string,
/// kept as a tree whose text length is known. A field contains its nested record's text escaped once more, so each
/// backslash doubles per level; building those strings needs memory for every level, while the tree does not.
/// </summary>
internal sealed class CanonicalRecord
{
    /// <summary>
    /// Most characters the canonical form of one module may have: about as many as a string can hold, so no module
    /// that could be hashed as one string is refused for its total length. Only text with backslashes or control
    /// characters (escaped to a backslash sequence) under many levels of expressions comes near it.
    /// </summary>
    public const long MaxLength = 1_073_741_824;

    private readonly CanonicalField[] _fields;

    public CanonicalRecord(params CanonicalField[] fields)
    {
        _fields = fields;
        foreach (var field in fields)
        {
            if (field.Text is null && field.Record is null)
            {
                Length += 2;
                continue;
            }

            var (length, backslashes) = field.MeasureEscaped();
            Length += length + CanonicalTextWriter.HeaderLength(length) + 1;
            Backslashes += backslashes;
            ThrowIfTooLong(Length);
        }
    }

    public ReadOnlySpan<CanonicalField> Fields => _fields;

    public long Length { get; }

    public long Backslashes { get; }

    public static void ThrowIfTooLong(long length)
    {
        if (length > MaxLength)
        {
            throw new SandboxValidationException([new SandboxDiagnostic(
                "E-IR-LIMIT",
                $"canonical form of the module has more than {MaxLength} characters; backslashes and control " +
                "characters in text double on each level of nesting, so assign such text to a local first")]);
        }
    }
}
