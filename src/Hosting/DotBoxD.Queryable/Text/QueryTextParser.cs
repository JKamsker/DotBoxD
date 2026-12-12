using System.Globalization;
using DotBoxD.Queryable.Ast;
using DotBoxD.Queryable.Translation;

namespace DotBoxD.Queryable.Text;

/// <summary>Recursive-descent parser for the query text DSL (see <see cref="QueryText"/>).</summary>
internal static class QueryTextParser
{
    // Bounds parser recursion so deeply nested text (e.g. thousands of '(' or 'not') raises a catchable
    // QueryTranslationException instead of an uncatchable StackOverflowException. The runtime evaluator is
    // separately bounded by QueryEvaluationLimits once an AST exists.
    private const int MaxParseDepth = 256;

    public static QueryFilter Parse(string text)
    {
        var cursor = new Cursor(text);
        cursor.Advance();
        try
        {
            var filter = ParseOr(cursor, depth: 0);
            cursor.ExpectEnd();
            return filter;
        }
        catch (QueryTranslationException)
        {
            // Lexical errors anywhere in the input take precedence over parser errors.
            while (cursor.Current.Kind != QueryTokenKind.End)
            {
                cursor.Advance();
            }

            throw;
        }
    }

    private static QueryFilter ParseOr(Cursor cursor, int depth)
    {
        EnsureDepth(depth);
        var first = ParseAnd(cursor, depth + 1);
        List<QueryFilter>? terms = null;
        while (cursor.TryConsumeKeywordOrSymbol("or", "||"))
        {
            terms ??= new List<QueryFilter> { first };
            terms.Add(ParseAnd(cursor, depth + 1));
        }

        return terms is null ? first : QueryFilter.Or(terms);
    }

    private static QueryFilter ParseAnd(Cursor cursor, int depth)
    {
        EnsureDepth(depth);
        var first = ParseUnary(cursor, depth + 1);
        List<QueryFilter>? terms = null;
        while (cursor.TryConsumeKeywordOrSymbol("and", "&&"))
        {
            terms ??= new List<QueryFilter> { first };
            terms.Add(ParseUnary(cursor, depth + 1));
        }

        return terms is null ? first : QueryFilter.And(terms);
    }

    private static QueryFilter ParseUnary(Cursor cursor, int depth)
    {
        EnsureDepth(depth);
        return cursor.TryConsumeKeywordOrSymbol("not", "!")
            ? QueryFilter.Not(ParseUnary(cursor, depth + 1))
            : ParsePrimary(cursor, depth + 1);
    }

    private static QueryFilter ParsePrimary(Cursor cursor, int depth)
    {
        EnsureDepth(depth);
        if (cursor.TryConsumeSymbol("("))
        {
            var filter = ParseOr(cursor, depth + 1);
            cursor.ExpectSymbol(")");
            return filter;
        }

        return cursor.TryConsumeSymbol("*") ? QueryFilter.MatchAll : ParseLeaf(cursor);
    }

    private static void EnsureDepth(int depth)
    {
        if (depth > MaxParseDepth)
        {
            throw new QueryTranslationException($"Query text nesting exceeds the maximum depth of {MaxParseDepth}.");
        }
    }

    private static QueryFilter ParseLeaf(Cursor cursor)
    {
        var path = cursor.ExpectFieldPath();
        var ignoreCase = cursor.TryConsumeSymbol("~");

        if (cursor.TryConsumeKeyword("in"))
        {
            return ParseIn(cursor, path, ignoreCase);
        }

        var token = cursor.ExpectOperatorToken();
        if (!QueryText.TryParseOperator(token, out var op))
        {
            throw new QueryTranslationException($"Unknown operator '{token}' in query text.");
        }

        return QueryFilter.Compare(path, op, ParseValue(cursor), ignoreCase);
    }

    private static QueryFilter ParseIn(Cursor cursor, string path, bool ignoreCase)
    {
        cursor.ExpectSymbol("[");
        if (cursor.TryConsumeSymbol("]"))
        {
            return QueryFilter.In(path, [], ignoreCase);
        }

        var values = new List<QueryValue> { ParseValue(cursor) };
        while (cursor.TryConsumeSymbol(","))
        {
            values.Add(ParseValue(cursor));
        }

        cursor.ExpectSymbol("]");
        return QueryFilter.In(path, values, ignoreCase);
    }

    private static QueryValue ParseValue(Cursor cursor)
    {
        var token = cursor.Current;
        cursor.Advance();
        return token.Kind switch
        {
            QueryTokenKind.String => QueryValue.FromString(token.Text),
            QueryTokenKind.Number => ParseNumber(token.Span),
            QueryTokenKind.Word => ParseWordValue(cursor, token.Span),
            _ => throw new QueryTranslationException("Expected a value in query text."),
        };
    }

    private static QueryValue ParseWordValue(Cursor cursor, ReadOnlySpan<char> word) => word switch
    {
        "guid" or "ts" => ParseTaggedValue(cursor, word),
        "true" => QueryValue.FromBoolean(true),
        "false" => QueryValue.FromBoolean(false),
        "null" => QueryValue.Null,
        _ => throw new QueryTranslationException($"Expected a value but found '{word}'."),
    };

    private static QueryValue ParseNumber(ReadOnlySpan<char> raw) => raw[^1] switch
    {
        'm' or 'M' => QueryValue.TryParseExactDecimal(raw[..^1], out var dec)
            ? QueryValue.FromDecimal(dec)
            : throw new QueryTranslationException($"Invalid or inexact decimal '{raw}' in query text."),
        'u' or 'U' => ulong.TryParse(raw[..^1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var unsigned)
            ? QueryValue.FromUnsignedInteger(unsigned)
            : throw new QueryTranslationException($"Invalid unsigned integer '{raw}' in query text."),
        _ => ParseUnsuffixedNumber(raw),
    };

    private static QueryValue ParseUnsuffixedNumber(ReadOnlySpan<char> raw)
    {
        if (raw.ContainsAny('.', 'e', 'E'))
        {
            return double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) && double.IsFinite(number)
                ? QueryValue.FromNumber(number)
                : throw new QueryTranslationException($"Invalid floating-point number '{raw}' in query text.");
        }

        if (long.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var integer))
        {
            return QueryValue.FromInteger(integer);
        }

        return ulong.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var large)
            ? QueryValue.FromUnsignedInteger(large)
            : throw new QueryTranslationException($"Invalid 64-bit integer '{raw}' in query text.");
    }

    // Tag-prefixed value literals: guid("…") and ts("…"). The quoted form keeps the value's '-'/':' from
    // tripping the number/operator lexers, and parsing always normalizes a timestamp to a UTC instant.
    private static QueryValue ParseTaggedValue(Cursor cursor, ReadOnlySpan<char> tag)
    {
        cursor.ExpectSymbol("(");
        var inner = cursor.Current;
        if (inner.Kind != QueryTokenKind.String)
        {
            throw new QueryTranslationException($"Expected a quoted value after '{tag}('.");
        }

        cursor.Advance();
        cursor.ExpectSymbol(")");
        return tag switch
        {
            "guid" => Guid.TryParse(inner.Text, out var g)
                ? QueryValue.FromGuid(g)
                : throw new QueryTranslationException($"Invalid guid '{inner.Text}' in query text."),
            "ts" => QueryValue.HasExplicitTimestampOffset(inner.Text)
                    && DateTimeOffset.TryParse(inner.Text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var dto)
                ? QueryValue.FromTimestamp(dto)
                : throw new QueryTranslationException($"Invalid or offset-less timestamp '{inner.Text}' in query text."),
            _ => throw new QueryTranslationException($"Unknown value tag '{tag}'."),
        };
    }

    private sealed class Cursor(string input)
    {
        private int _position;

        public QueryToken Current { get; private set; }

        public void Advance()
        {
            // Stop the diagnostic scan if lexing itself throws.
            Current = QueryToken.End;
            Current = QueryTextTokenizer.Next(input, ref _position);
        }

        public bool TryConsumeSymbol(string symbol) => TryConsume(QueryTokenKind.Symbol, symbol);

        public bool TryConsumeKeyword(string keyword) => TryConsume(QueryTokenKind.Word, keyword);

        private bool TryConsume(QueryTokenKind kind, string value)
        {
            if (Current.Kind != kind || !Current.Span.SequenceEqual(value))
            {
                return false;
            }

            Advance();
            return true;
        }

        public bool TryConsumeKeywordOrSymbol(string keyword, string symbol)
            => TryConsumeKeyword(keyword) || TryConsumeSymbol(symbol);

        public void ExpectSymbol(string symbol)
        {
            if (!TryConsumeSymbol(symbol))
            {
                throw new QueryTranslationException($"Expected '{symbol}' but found '{Describe(Current)}'.");
            }
        }

        public void ExpectEnd()
        {
            if (Current.Kind != QueryTokenKind.End)
            {
                throw new QueryTranslationException($"Unexpected trailing input '{Describe(Current)}' in query text.");
            }
        }

        public string ExpectFieldPath()
        {
            if (Current.Kind is not (QueryTokenKind.Word or QueryTokenKind.String))
            {
                throw new QueryTranslationException($"Expected a field name but found '{Describe(Current)}'.");
            }

            var text = Current.Text;
            if (!QueryFilterInvariants.IsValidFieldPath(text))
            {
                throw new QueryTranslationException(
                    $"Invalid field name '{text}' in query text; each '.'-separated segment must be an identifier.");
            }

            Advance();
            return text;
        }

        public ReadOnlySpan<char> ExpectOperatorToken()
        {
            if (Current.Kind is QueryTokenKind.Symbol or QueryTokenKind.Word)
            {
                var text = Current.Span;
                Advance();
                return text;
            }

            throw new QueryTranslationException($"Expected an operator but found '{Describe(Current)}'.");
        }

        private static string Describe(QueryToken token) => token.Kind == QueryTokenKind.End ? "<end>" : token.Text;
    }
}
