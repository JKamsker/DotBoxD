using DotBoxD.Kernels.Model;

namespace DotBoxD.Kernels.Sandbox.Values;

/// <summary>
/// Type-checks a record of scalars, or a list of scalars or of such records, with direct loops instead of
/// <see cref="SandboxValueValidator"/>'s frame stack and cycle set. These values cannot contain a cycle, and the
/// checks run in the same depth-first order with the same errors, so the outcome is identical. A kernel's
/// result list of per-entity records is the common case. Anything nested deeper is left to the general walk.
/// </summary>
internal static class SandboxFlatValueValidator
{
    public static bool TryRequire(
        SandboxValue value,
        SandboxType expectedType,
        SandboxErrorCode errorCode,
        string message)
    {
        switch (value)
        {
            case RecordValue record when IsFlat(record.Fields):
                RequireRecord(record, expectedType, errorCode, message);
                return true;
            case ListValue list when HasFlatItems(list.Values):
                RequireCollectionFrame(list, expectedType, errorCode, message);
                for (var i = 0; i < list.Values.Count; i++)
                {
                    if (list.Values[i] is RecordValue item)
                    {
                        RequireRecord(item, list.ItemType, errorCode, message);
                    }
                    else
                    {
                        RequireScalar(list.Values[i], list.ItemType, errorCode, message);
                    }
                }

                return true;
            default:
                return false;
        }
    }

    private static void RequireRecord(
        RecordValue record,
        SandboxType expectedType,
        SandboxErrorCode errorCode,
        string message)
    {
        RequireCollectionFrame(record, expectedType, errorCode, message);
        if (!expectedType.IsRecord || expectedType.Arguments.Count != record.Fields.Count)
        {
            throw Error(errorCode, message);
        }

        for (var i = 0; i < record.Fields.Count; i++)
        {
            RequireScalar(record.Fields[i], expectedType.Arguments[i], errorCode, message);
        }
    }

    private static void RequireCollectionFrame(
        SandboxValue value,
        SandboxType expectedType,
        SandboxErrorCode errorCode,
        string message)
    {
        if (!SandboxValueTypeMatcher.MatchesValidationFrame(value, expectedType))
        {
            throw Error(errorCode, message);
        }

        SandboxScalarValueValidator.RequireScalarInvariants(value, errorCode, message);
    }

    private static void RequireScalar(
        SandboxValue value,
        SandboxType expectedType,
        SandboxErrorCode errorCode,
        string message)
    {
        if (!SandboxValueTypeMatcher.MatchesValidationFrame(value, expectedType))
        {
            throw Error(errorCode, message);
        }

        SandboxScalarValueValidator.RequireScalarInvariants(value, errorCode, message);
        if (value is OpaqueIdValue id)
        {
            SandboxScalarValueValidator.RequireOpaqueId(id, errorCode, message);
        }
    }

    private static bool HasFlatItems(IReadOnlyList<SandboxValue> items)
    {
        for (var i = 0; i < items.Count; i++)
        {
            switch (items[i])
            {
                case ListValue or MapValue:
                case RecordValue record when !IsFlat(record.Fields):
                    return false;
            }
        }

        return true;
    }

    private static bool IsFlat(IReadOnlyList<SandboxValue> members)
    {
        for (var i = 0; i < members.Count; i++)
        {
            if (members[i] is ListValue or MapValue or RecordValue)
            {
                return false;
            }
        }

        return true;
    }

    private static SandboxRuntimeException Error(SandboxErrorCode code, string message)
        => new(new SandboxError(code, message));
}
