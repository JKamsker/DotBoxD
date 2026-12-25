using DotBoxD.Kernels.Sandbox;
using DotBoxD.Kernels.Sandbox.Values;

namespace DotBoxD.Kernels.Model;

/// <summary>
/// Encodes the expressions, literals and types of one module for <see cref="CanonicalModuleHasher"/>. A node's
/// encoding contains the encodings of its children, escaped once more, so text is copied once per level above it and
/// each backslash in it doubles per level. The total is therefore limited, and checked before each copy is made.
/// </summary>
internal sealed class CanonicalNodeEncoder(CancellationToken cancellationToken)
{
    /// <summary>
    /// Most characters copied while encoding one module. Module text without backslashes that JSON import accepts
    /// (524,288 bytes, 64 levels) stays below it.
    /// </summary>
    public const long MaxEncodedLength = 134_217_728;

    private readonly CancellationToken _cancellationToken = cancellationToken;
    private long _encoded;

    /// <summary>To be called on each level of a recursive walk; see <see cref="ModuleWalk.Enter"/>.</summary>
    public void EnterWalk() => ModuleWalk.Enter(_cancellationToken);

    public string Expression(Expression expression)
    {
        EnterWalk();
        return expression switch
        {
            LiteralExpression literal => Node("lit", Value(literal.Value)),
            VariableExpression variable => Node("var", variable.Name),
            UnaryExpression unary => Node("unary", unary.Operator, Expression(unary.Operand)),
            BinaryExpression binary => Node("bin", binary.Operator, Expression(binary.Left), Expression(binary.Right)),
            CallExpression call => Call(call),
            _ => throw new NotSupportedException(expression.GetType().Name)
        };
    }

    private string Value(SandboxValue value)
    {
        EnterWalk();
        return PrimitiveValue(value) ??
            FrameworkValue(value) ??
            CompositeValue(value) ??
            throw new NotSupportedException(value.GetType().Name);
    }

    private string? PrimitiveValue(SandboxValue value)
        => value switch
        {
            UnitValue => Node("unit"),
            BoolValue boolean => Node("bool", boolean.Value ? "true" : "false"),
            I32Value number => Node("i32", number.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)),
            I64Value number => Node("i64", number.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)),
            F64Value number => Node("f64", number.Value.ToString("R", System.Globalization.CultureInfo.InvariantCulture)),
            StringValue text => Node("string", text.Value),
            _ => null
        };

    private string? FrameworkValue(SandboxValue value)
        => value switch
        {
            GuidValue guid => Node("guid", guid.Value.ToString("N", System.Globalization.CultureInfo.InvariantCulture)),
            OpaqueIdValue id => Node("opaque-id", id.TypeName, id.Value),
            SandboxPathValue path => Node("path", path.Value.RelativePath),
            SandboxUriValue uri => Node("uri", uri.Value.Value),
            _ => null
        };

    private string? CompositeValue(SandboxValue value)
        => value switch
        {
            ListValue list => ListLiteral(list),
            MapValue map => MapLiteral(map),
            RecordValue record => RecordLiteral(record),
            _ => null
        };

    public string Type(SandboxType type)
    {
        EnterWalk();
        var fields = new string?[2 + type.Arguments.Count];
        fields[0] = "type";
        fields[1] = type.Name;
        for (var i = 0; i < type.Arguments.Count; i++)
        {
            fields[2 + i] = Type(type.Arguments[i]);
        }

        return Node(fields);
    }

    private string Call(CallExpression call)
    {
        var fields = new string?[3 + call.Arguments.Count];
        fields[0] = "call";
        fields[1] = call.Name;
        fields[2] = call.GenericType is null ? null : Type(call.GenericType);
        for (var i = 0; i < call.Arguments.Count; i++)
        {
            fields[3 + i] = Expression(call.Arguments[i]);
        }

        return Node(fields);
    }

    private string ListLiteral(ListValue list)
    {
        var fields = new string?[2 + list.Values.Count];
        fields[0] = "list";
        fields[1] = Type(list.ItemType);
        for (var i = 0; i < list.Values.Count; i++)
        {
            fields[2 + i] = Value(list.Values[i]);
        }

        return Node(fields);
    }

    private string RecordLiteral(RecordValue record)
    {
        var fields = new string?[1 + record.Fields.Count];
        fields[0] = "record";
        for (var i = 0; i < record.Fields.Count; i++)
        {
            fields[1 + i] = Value(record.Fields[i]);
        }

        return Node(fields);
    }

    private string MapLiteral(MapValue map)
    {
        var entries = map.Values.Count == 0 ? Array.Empty<string>() : new string[map.Values.Count];
        var index = 0;
        foreach (var item in map.Values)
        {
            entries[index++] = Node("entry", Value(item.Key), Value(item.Value));
        }

        Array.Sort(entries, StringComparer.Ordinal);
        var fields = new string?[3 + entries.Length];
        fields[0] = "map";
        fields[1] = Type(map.KeyType);
        fields[2] = Type(map.ValueType);
        for (var i = 0; i < entries.Length; i++)
        {
            fields[3 + i] = entries[i];
        }

        return Node(fields);
    }

    private string Node(params string?[] fields)
    {
        _cancellationToken.ThrowIfCancellationRequested();
        foreach (var field in fields)
        {
            _encoded += field?.Length ?? 0;
        }

        if (_encoded > MaxEncodedLength)
        {
            throw new SandboxValidationException([new SandboxDiagnostic(
                "E-IR-LIMIT", $"canonical form of the module's expressions needs more than {MaxEncodedLength} characters")]);
        }

        return CanonicalEncoding.Record(fields);
    }
}
