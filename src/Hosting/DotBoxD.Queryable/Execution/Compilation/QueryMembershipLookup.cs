using System.Globalization;
using System.Linq.Expressions;
using DotBoxD.Queryable.Ast;

namespace DotBoxD.Queryable.Execution;

internal sealed class QueryMembershipLookup
{
    // The probe covers 1/4/8/32/64/256 candidates. Below eight, keep the linear control.
    private const int MinimumCount = 8;
    private readonly IReadOnlyList<QueryValue> _values;
    private readonly bool _ignoreCase;
    private readonly bool _hasNull;
    private readonly HashSet<string>? _strings;
    private readonly HashSet<Guid>? _guids;
    private readonly HashSet<decimal>? _exact;
    private readonly HashSet<double>? _floating;

    private QueryMembershipLookup(QueryFilter filter)
    {
        _values = filter.Values;
        _ignoreCase = filter.IgnoreCase;
        // Null only matches null. Keep it separate so a single null doesn't disable
        // the prepared lookup or become a zero, empty GUID, or empty string.
        _hasNull = _values.Any(value => value.Kind == QueryValueKind.Null);
        if (_hasNull)
        {
            _values = _values.Where(value => value.Kind != QueryValueKind.Null).ToArray();
            if (_values.Count == 0)
            {
                return;
            }
        }

        if (_values.All(value => value.Kind == QueryValueKind.String))
        {
            _strings = new HashSet<string>(_values.Select(value => value.String!),
                _ignoreCase ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        }
        else if (_values.All(value => value.Kind == QueryValueKind.Guid))
        {
            _guids = new HashSet<Guid>(_values.Select(value => value.Guid));
        }
        else if (_values.All(value => value.Kind == QueryValueKind.Number))
        {
            // Every comparison against a floating literal uses double, even for
            // exact runtime members. Mixed exact/floating lists still scan.
            _floating = new HashSet<double>(_values.Select(value => value.Number));
        }
        else if (_values.All(value => value.Kind is QueryValueKind.Integer or QueryValueKind.UnsignedInteger or QueryValueKind.Decimal))
        {
            _exact = new HashSet<decimal>(_values.Select(value => value.Kind switch
            {
                QueryValueKind.Integer => (decimal)value.Integer,
                QueryValueKind.UnsignedInteger => value.UnsignedInteger,
                _ => value.Decimal,
            }));
            // Project original literals before exact-value deduplication: value-equal decimals
            // with different scales can convert to different doubles on the runtime comparer path.
            _floating = new HashSet<double>(_values.Select(value => value.Kind switch
            {
                QueryValueKind.Integer => (double)value.Integer,
                QueryValueKind.UnsignedInteger => value.UnsignedInteger,
                _ => (double)value.Decimal,
            }));
        }
    }

    public static QueryMembershipLookup? TryCreate(QueryFilter filter)
    {
        // Raw initializers and replaced Values can remain mutable even after Compile. Only the
        // model's privately owned snapshots can be indexed without changing that contract.
        if (filter.Values is not QueryValueSnapshot || filter.Values.Count < MinimumCount)
        {
            return null;
        }

        var lookup = new QueryMembershipLookup(filter);
        return lookup._strings is not null || lookup._guids is not null || lookup._floating is not null ? lookup : null;
    }

    public Expression? TryBuildTyped(Expression actual)
    {
        if (Nullable.GetUnderlyingType(actual.Type) is not null)
        {
            var contains = TryBuildTyped(Expression.Property(actual, "Value"));
            return contains is null ? null : Expression.Condition(
                Expression.Property(actual, "HasValue"), contains, Expression.Constant(_hasNull));
        }

        if (_guids is not null && actual.Type == typeof(Guid))
        {
            return ContainsValue(_guids, actual);
        }

        return _floating is null ? null : TryBuildNumeric(actual);
    }

    private Expression? TryBuildNumeric(Expression actual)
    {
        if (actual.Type.IsEnum)
        {
            actual = Expression.Convert(actual, Enum.GetUnderlyingType(actual.Type));
        }

        var exactMember = QueryScalarCompiler.IsExactNumeric(actual.Type);
        if (exactMember && _exact is not null)
        {
            return ContainsValue(_exact, Expression.Convert(actual, typeof(decimal)));
        }

        return exactMember || actual.Type == typeof(float) || actual.Type == typeof(double)
            ? ContainsValue(_floating!, Expression.Convert(actual, typeof(double)))
            : null;
    }

    private static MethodCallExpression ContainsValue<T>(HashSet<T> values, Expression value)
        => Expression.Call(Expression.Constant(values), nameof(HashSet<T>.Contains), Type.EmptyTypes, value);

    public bool Contains(object? actual)
    {
        if (actual is null)
        {
            return _hasNull;
        }

        if (_strings is not null)
        {
            return actual is string text && (string.Equals(text, _values[0].String,
                _ignoreCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal) || _strings.Contains(text));
        }

        if (_guids is not null)
        {
            return actual is Guid guid && (guid == _values[0].Guid || _guids.Contains(guid));
        }

        return ContainsNumeric(actual);
    }

    private bool ContainsNumeric(object actual)
    {
        var exactMember = QueryScalarCompiler.IsExactNumeric(actual.GetType());
        if (exactMember && _exact is not null)
        {
            return _exact.Contains(Convert.ToDecimal(actual, CultureInfo.InvariantCulture));
        }

        if (exactMember || actual is float or double)
        {
            return _floating!.Contains(Convert.ToDouble(actual, CultureInfo.InvariantCulture));
        }

        // Custom IConvertible implementations can produce a different result per candidate.
        return QueryValueComparer.IsAnyEqual(actual, _values, _ignoreCase);
    }
}
