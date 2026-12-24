using DotBoxD.Kernels.Bindings;
using DotBoxD.Kernels.Model;
using DotBoxD.Kernels.Sandbox;
using DotBoxD.Kernels.Sandbox.Values;

namespace DotBoxD.Kernels.Runtime;

internal static partial class CompiledBindingDispatcher
{
    private static void ValidateArguments(BindingCallSlot slot, IReadOnlyList<SandboxValue> args)
    {
        if (args.Count != slot.Parameters.Length)
        {
            throw ArgumentCountMismatch(slot.Descriptor);
        }

        for (var i = 0; i < slot.Parameters.Length; i++)
        {
            if (!TypeMatches(args[i], slot.Parameters[i]))
            {
                throw ArgumentTypeMismatch(slot.Descriptor);
            }
        }
    }

    internal static void ValidateArguments(BindingCallSlot slot, SandboxValue arg0)
    {
        if (slot.Parameters.Length != 1)
        {
            throw ArgumentCountMismatch(slot.Descriptor);
        }

        if (!TypeMatches(arg0, slot.Parameters[0]))
        {
            throw ArgumentTypeMismatch(slot.Descriptor);
        }
    }

    internal static void ValidateArguments(BindingCallSlot slot, SandboxValue arg0, SandboxValue arg1)
    {
        if (slot.Parameters.Length != 2)
        {
            throw ArgumentCountMismatch(slot.Descriptor);
        }

        if (!TypeMatches(arg0, slot.Parameters[0]) || !TypeMatches(arg1, slot.Parameters[1]))
        {
            throw ArgumentTypeMismatch(slot.Descriptor);
        }
    }

    internal static void ValidateArguments(
        BindingCallSlot slot,
        SandboxValue arg0,
        SandboxValue arg1,
        SandboxValue arg2)
    {
        if (slot.Parameters.Length != 3)
        {
            throw ArgumentCountMismatch(slot.Descriptor);
        }

        if (!TypeMatches(arg0, slot.Parameters[0]) ||
            !TypeMatches(arg1, slot.Parameters[1]) ||
            !TypeMatches(arg2, slot.Parameters[2]))
        {
            throw ArgumentTypeMismatch(slot.Descriptor);
        }
    }

    private static bool TypeMatches(SandboxValue value, SandboxType expected)
    {
        if (IsCommonScalar(value, expected))
        {
            return true;
        }

        if (expected.Arguments.Count == 0)
        {
            return ScalarTypeMatches(value, expected.Name);
        }

        if (IsListType(expected))
        {
            return value is ListValue list && list.ItemType.Equals(expected.Arguments[0]);
        }

        if (IsMapType(expected))
        {
            return value is MapValue map &&
                   map.KeyType.Equals(expected.Arguments[0]) &&
                   map.ValueType.Equals(expected.Arguments[1]);
        }

        if (expected.IsRecord && value is RecordValue record)
        {
            return RecordTypeMatches(record, expected);
        }

        return false;
    }

    // Nearly every binding argument is an id or a number declared with the shared scalar types.
    private static bool IsCommonScalar(SandboxValue value, SandboxType expected)
        => (value is StringValue && ReferenceEquals(expected, SandboxType.String)) ||
           (value is I32Value && ReferenceEquals(expected, SandboxType.I32));

    private static bool IsListType(SandboxType type)
        => type.Name == "List" && type.Arguments.Count == 1;

    private static bool IsMapType(SandboxType type)
        => type.Name == "Map" && type.Arguments.Count == 2;

    private static bool ScalarTypeMatches(SandboxValue value, string expectedName)
    {
        if (value is OpaqueIdValue opaque)
        {
            return string.Equals(opaque.TypeName, expectedName, StringComparison.Ordinal);
        }

        if (TryPrimitiveScalarName(value, out var scalarName))
        {
            return expectedName == scalarName;
        }

        return TryResourceScalarName(value, out scalarName) && expectedName == scalarName;
    }

    private static bool TryPrimitiveScalarName(SandboxValue value, out string name)
    {
        name = value switch
        {
            UnitValue => SandboxType.Unit.Name,
            BoolValue => SandboxType.Bool.Name,
            I32Value => SandboxType.I32.Name,
            I64Value => SandboxType.I64.Name,
            F64Value => SandboxType.F64.Name,
            StringValue => SandboxType.String.Name,
            GuidValue => SandboxType.Guid.Name,
            _ => string.Empty
        };
        return name.Length != 0;
    }

    private static bool TryResourceScalarName(SandboxValue value, out string name)
    {
        name = value switch
        {
            SandboxPathValue => SandboxType.SandboxPath.Name,
            SandboxUriValue => SandboxType.SandboxUri.Name,
            _ => string.Empty
        };
        return name.Length != 0;
    }

    private static bool RecordTypeMatches(RecordValue record, SandboxType expected)
    {
        if (record.Fields.Count != expected.Arguments.Count)
        {
            return false;
        }

        for (var i = 0; i < record.Fields.Count; i++)
        {
            if (!TypeMatches(record.Fields[i], expected.Arguments[i]))
            {
                return false;
            }
        }

        return true;
    }

    private static SandboxRuntimeException ArgumentCountMismatch(BindingDescriptor descriptor)
        => new(new SandboxError(
            SandboxErrorCode.ValidationError,
            $"binding '{descriptor.Id}' argument count does not match verified plan"));

    private static SandboxRuntimeException ArgumentTypeMismatch(BindingDescriptor descriptor)
        => new(new SandboxError(
            SandboxErrorCode.ValidationError,
            $"binding '{descriptor.Id}' argument type does not match verified plan"));
}
