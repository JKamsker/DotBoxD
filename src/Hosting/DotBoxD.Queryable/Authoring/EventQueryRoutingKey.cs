using System.Globalization;
using System.Text;
using DotBoxD.Queryable.Ast;
using DotBoxD.Queryable.Execution;

namespace DotBoxD.Queryable.Authoring;

/// <summary>A registered equality constraint and the comparison domain for its runtime member.</summary>
internal readonly record struct EventQueryRoutingKey(
    string Path, QueryValue Value, EventQueryNumericRouting NumericRouting)
{
    private static double FloatingValue(QueryValue value) => value.Kind switch
    {
        QueryValueKind.Integer => value.Integer,
        QueryValueKind.UnsignedInteger => value.UnsignedInteger,
        QueryValueKind.Decimal => (double)value.Decimal,
        _ => value.Number,
    };

    // Use the same token writers for registration and lookup. Avoid creating a
    // portable literal or copying a routing key struct for each runtime member.
    public static bool TryAppendRuntimeValue(
        StringBuilder builder, object? value, EventQueryNumericRouting numericRouting)
    {
        if (value is string text)
        {
            AppendString(builder, text);
        }
        else if (numericRouting == EventQueryNumericRouting.Exact)
        {
            return TryAppendExact(builder, value);
        }
        else if (numericRouting == EventQueryNumericRouting.Floating &&
            QueryValueComparer.TryToDouble(value, out var number) && double.IsFinite(number))
        {
            AppendNumber(builder, number);
        }
        else if (value is bool boolean)
        {
            AppendBoolean(builder, boolean);
        }
        else if (value is Guid guid)
        {
            AppendFormatted(builder, 'G', guid, "N");
        }
        else if (QueryValueComparer.TryToInstantTicks(value, out var ticks))
        {
            AppendFormatted(builder, 'T', ticks);
        }
        else
        {
            return false;
        }

        return true;
    }

    private static bool TryAppendExact(StringBuilder builder, object? value)
    {
        // The resolver only chooses this domain for integers, decimals and enums.
        // Integers already format like scale-normalized decimals. Enums need their numeric value.
        if (value is ISpanFormattable integer && value is not (decimal or Enum))
        {
            AppendFormatted(builder, 'M', integer);
            return true;
        }

        if (!QueryValueComparer.TryToDecimal(value, out var exact))
        {
            return false;
        }

        AppendDecimal(builder, exact);
        return true;
    }

    public void AppendValueToken(StringBuilder builder)
    {
        if (NumericRouting == EventQueryNumericRouting.Floating)
        {
            AppendNumber(builder, FloatingValue(Value));
            return;
        }

        switch (Value.Kind)
        {
            case QueryValueKind.Boolean:
                AppendBoolean(builder, Value.Boolean);
                break;
            case QueryValueKind.String:
                AppendString(builder, Value.String);
                break;
            case QueryValueKind.Guid:
                AppendFormatted(builder, 'G', Value.Guid, "N");
                break;
            case QueryValueKind.Integer:
                AppendFormatted(builder, 'M', Value.Integer);
                break;
            case QueryValueKind.UnsignedInteger:
                AppendFormatted(builder, 'M', Value.UnsignedInteger);
                break;
            case QueryValueKind.Decimal:
                AppendDecimal(builder, Value.Decimal);
                break;
            case QueryValueKind.Timestamp:
                AppendFormatted(builder, 'T', Value.Timestamp.UtcTicks);
                break;
            default:
                throw new InvalidOperationException($"Unsupported routing key kind '{Value.Kind}'.");
        }
    }

    private static void AppendBoolean(StringBuilder builder, bool value) => builder.Append(value ? "B1" : "B0");

    private static void AppendString(StringBuilder builder, string? value) => builder.Append('S').Append(value);

    private static void AppendNumber(StringBuilder builder, double value)
    {
        // Canonicalize signed zero so a -0.0 member reaches a == 0.0 subscription.
        AppendFormatted(builder, 'N', value == 0.0 ? 0.0 : value, "R");
    }

    private static void AppendFormatted<T>(StringBuilder builder, char prefix, T value, string? format = null)
        where T : ISpanFormattable
    {
        builder.Append(prefix);
        Span<char> buffer = stackalloc char[32];
        if (value.TryFormat(buffer, out var written, format, CultureInfo.InvariantCulture))
        {
            builder.Append(buffer[..written]);
            return;
        }

        builder.Append(value.ToString(format, CultureInfo.InvariantCulture));
    }

    private static void AppendDecimal(StringBuilder builder, decimal value)
    {
        builder.Append('M');
        Span<char> buffer = stackalloc char[32];
        if (!value.TryFormat(buffer, out var written, default, CultureInfo.InvariantCulture))
        {
            builder.Append(QueryValue.CanonicalDecimal(value));
            return;
        }

        var text = buffer[..written];
        if (text.Contains('.'))
        {
            text = text.TrimEnd('0').TrimEnd('.');
        }

        builder.Append(text);
    }
}
