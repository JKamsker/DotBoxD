using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;
using DotBoxD.Kernels.Sandbox;
using LinqExpression = System.Linq.Expressions.Expression;

namespace DotBoxD.Plugins.Runtime.Rpc;

public static partial class KernelRpcMarshaller
{
    private static readonly ConditionalWeakTable<Type, Func<object?, SandboxValue>> OutboundConverters = new();

    private static readonly Dictionary<Type, MethodInfo> TypedScalarFactories = new()
    {
        [typeof(bool)] = typeof(SandboxValue).GetMethod(nameof(SandboxValue.FromBool))!,
        [typeof(int)] = typeof(SandboxValue).GetMethod(nameof(SandboxValue.FromInt32))!,
        [typeof(long)] = typeof(SandboxValue).GetMethod(nameof(SandboxValue.FromInt64))!,
        [typeof(double)] = typeof(SandboxValue).GetMethod(nameof(SandboxValue.FromDouble))!,
        [typeof(Guid)] = typeof(SandboxValue).GetMethod(nameof(SandboxValue.FromGuid))!,
    };

    /// <summary>
    /// A converter that returns exactly what <see cref="ToSandboxValue(object?, Type)"/> returns for
    /// <paramref name="type"/>, built once per type. Host bindings marshal every return through it: flat
    /// DTOs read their fields typed instead of boxing them and dispatching each one on its runtime type,
    /// and lists reuse their element's converter. Every other shape uses <see cref="ToSandboxValue"/>.
    /// </summary>
    internal static Func<object?, SandboxValue> OutboundConverterFor(Type type)
    {
        ArgumentNullException.ThrowIfNull(type);
        return OutboundConverters.GetValue(type, CreateOutboundConverter);
    }

    private static Func<object?, SandboxValue> CreateOutboundConverter(Type type)
        => TryCreateScalarConverter(type) ??
           TryCreateListConverter(type) ??
           TryCreateDtoConverter(type) ??
           (value => ToSandboxValue(value, type));

    // For a non-null value of a scalar-table type, ToSandboxValue reaches the table entry directly: its nullable branch
    // only takes Nullable<T>, which is never a key. Lists of ids reuse this per element instead of that dispatch.
    private static Func<object?, SandboxValue>? TryCreateScalarConverter(Type type)
    {
        if (!ScalarToSandboxConverters.TryGetValue(type, out var convert))
        {
            return null;
        }

        return value => value is null ? ToSandboxValue(value, type) : convert(value);
    }

    // ToSandboxValue handles nullable, scalar, date, decimal, framework-struct and enum types before it
    // looks at lists or DTOs; all of those are value types or scalars, so excluding them keeps its order.
    private static bool IsStructuredReferenceType(Type type)
        => !type.IsValueType && !ScalarToSandboxConverters.ContainsKey(type) && !IsDecimalWireType(type);

    private static Func<object?, SandboxValue>? TryCreateListConverter(Type type)
    {
        if (!IsStructuredReferenceType(type) || ElementType(type) is not { } elementType)
        {
            return null;
        }

        SandboxType itemType;
        try
        {
            itemType = SandboxTypeOf(elementType);
        }
        catch (NotSupportedException)
        {
            return null;
        }

        var element = OutboundConverterFor(elementType);
        return value => value is ICollection collection
            ? OutboundCollection(collection, elementType, itemType, element)
            : ToSandboxValue(value, type);
    }

    private static SandboxValue OutboundCollection(
        ICollection collection,
        Type elementType,
        SandboxType itemType,
        Func<object?, SandboxValue> element)
    {
        var items = collection.Count == 0 ? Array.Empty<SandboxValue>() : new SandboxValue[collection.Count];
        var index = 0;
        foreach (var item in collection)
        {
            items[index++] = item is null ? MarshalChild(item, elementType, "List element") : element(item);
        }

        return SandboxValue.FromOwnedList(items, itemType);
    }

    private static Func<object?, SandboxValue>? TryCreateDtoConverter(Type type)
    {
        if (!IsStructuredReferenceType(type) ||
            MapTypes(type) is not null ||
            DtoShape(type) is not { } shape ||
            !shape.OutboundGuardsAlwaysPass())
        {
            return null;
        }

        try
        {
            var convert = OutboundDtoExpression.Compile(type, shape.Fields);
            return value => value is null ? ToSandboxValue(value, type) : convert(value);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or NotSupportedException)
        {
            return null;
        }
    }

    private static SandboxValue OutboundStringField(string? value, string name)
        => value is null ? MarshalChild(value, typeof(string), "DTO field", name) : SandboxValue.FromString(value);

    private static SandboxValue OutboundField(object? value, Type type, string name)
        => MarshalChild(value, type, "DTO field", name);

    private static NotSupportedException OutboundFieldReadFailure(Type type, string name, Exception ex)
    {
        var inner = ex is TargetInvocationException { InnerException: { } target } ? target : ex;
        return new NotSupportedException($"Server extension DTO '{type}' field '{name}' could not be read.", inner);
    }

    // Builds (object value) => { read every field into a typed local; convert each; FromOwnedRecord }.
    // Like DtoToSandboxValue it reads all fields before converting any, wraps read failures the same way,
    // and rejects a null reference field with the same message.
    private static class OutboundDtoExpression
    {
        private static readonly MethodInfo StringField = Method(nameof(OutboundStringField));
        private static readonly MethodInfo AnyField = Method(nameof(OutboundField));
        private static readonly MethodInfo ReadFailure = Method(nameof(OutboundFieldReadFailure));
        private static readonly MethodInfo FromOwnedRecord = typeof(SandboxValue).GetMethod(
            nameof(SandboxValue.FromOwnedRecord),
            BindingFlags.Static | BindingFlags.NonPublic,
            [typeof(SandboxValue[])])!;

        public static Func<object, SandboxValue> Compile(Type type, IReadOnlyList<RecordMember> fields)
        {
            var value = LinqExpression.Parameter(typeof(object), "value");
            var locals = new System.Linq.Expressions.ParameterExpression[fields.Count];
            var body = new List<LinqExpression>(fields.Count * 2 + 2);
            for (var i = 0; i < fields.Count; i++)
            {
                locals[i] = LinqExpression.Variable(fields[i].Type, fields[i].Name);
                body.Add(ReadField(type, value, fields[i], locals[i]));
            }

            var converted = new LinqExpression[fields.Count];
            for (var i = 0; i < fields.Count; i++)
            {
                converted[i] = ConvertField(fields[i], locals[i]);
            }

            body.Add(LinqExpression.Call(
                FromOwnedRecord,
                LinqExpression.NewArrayInit(typeof(SandboxValue), converted)));
            return LinqExpression.Lambda<Func<object, SandboxValue>>(LinqExpression.Block(locals, body), value).Compile();
        }

        private static LinqExpression ReadField(
            Type type,
            System.Linq.Expressions.ParameterExpression value,
            RecordMember field,
            System.Linq.Expressions.ParameterExpression local)
        {
            var declaringType = field.Member.DeclaringType
                ?? throw new NotSupportedException($"Record member '{field.Name}' has no declaring type.");
            var typed = LinqExpression.Convert(value, declaringType);
            LinqExpression access = field.Member switch
            {
                PropertyInfo property => LinqExpression.Property(typed, property),
                FieldInfo member => LinqExpression.Field(typed, member),
                _ => throw new NotSupportedException($"Unsupported record member '{field.Name}'."),
            };
            var exception = LinqExpression.Variable(typeof(Exception), "ex");
            var failure = LinqExpression.Call(
                ReadFailure,
                LinqExpression.Constant(type),
                LinqExpression.Constant(field.Name),
                exception);
            return LinqExpression.TryCatch(
                LinqExpression.Block(typeof(void), LinqExpression.Assign(local, access)),
                LinqExpression.Catch(exception, LinqExpression.Throw(failure, typeof(void))));
        }

        private static LinqExpression ConvertField(RecordMember field, System.Linq.Expressions.ParameterExpression local)
        {
            if (TypedScalarFactories.TryGetValue(field.Type, out var factory))
            {
                return LinqExpression.Call(factory, local);
            }

            if (field.Type == typeof(string))
            {
                return LinqExpression.Call(StringField, local, LinqExpression.Constant(field.Name));
            }

            return LinqExpression.Call(
                AnyField,
                LinqExpression.Convert(local, typeof(object)),
                LinqExpression.Constant(field.Type, typeof(Type)),
                LinqExpression.Constant(field.Name));
        }

        private static MethodInfo Method(string name)
            => typeof(KernelRpcMarshaller).GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic)!;
    }
}
