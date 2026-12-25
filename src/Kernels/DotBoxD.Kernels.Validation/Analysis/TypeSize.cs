using DotBoxD.Kernels.Model;
using DotBoxD.Kernels.Sandbox;

namespace DotBoxD.Kernels.Validation;

/// <summary>
/// Limits the size of a single type. Types are compared and checked as a whole wherever a value is used, so that work
/// is the size of the type times the number of uses.
/// </summary>
internal static class TypeSize
{
    /// <summary>Most nodes a type may have, itself included. JSON import accepts larger types than this.</summary>
    public const int MaxNodes = 1_024;

    /// <summary>
    /// Most characters in a type's name, the most an opaque id type may have. Longer names are never valid, but
    /// analysis would derive types that repeat them before it reports that.
    /// </summary>
    public const int MaxNameLength = 64;

    public static SandboxDiagnostic NameTooLong()
        => new("E-IR-LIMIT", $"a type name has more than {MaxNameLength} characters");

    public static SandboxDiagnostic TooLarge(SourceSpan? span = null)
        => new("E-IR-LIMIT", $"a type has more than {MaxNodes} nodes", Span: span);

    /// <summary>Stops counting at the limit, so its cost does not follow the size of the type.</summary>
    public static bool IsTooLarge(SandboxType type)
    {
        var remaining = MaxNodes;
        return !Fits(type, ref remaining);
    }

    // At most MaxNodes levels deep, and callers have checked the remaining stack.
    private static bool Fits(SandboxType type, ref int remaining)
    {
        if (--remaining < 0)
        {
            return false;
        }

        for (var i = 0; i < type.Arguments.Count; i++)
        {
            if (!Fits(type.Arguments[i], ref remaining))
            {
                return false;
            }
        }

        return true;
    }
}
