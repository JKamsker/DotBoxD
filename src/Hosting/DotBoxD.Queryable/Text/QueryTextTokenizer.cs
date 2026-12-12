using DotBoxD.Queryable.Translation;

namespace DotBoxD.Queryable.Text;

internal enum QueryTokenKind
{
    Word,
    String,
    Number,
    Symbol,
    End,
}

// Only materialize a string when the AST or a diagnostic needs it.
internal readonly record struct QueryToken(QueryTokenKind Kind, string Source, int Start, int Length)
{
    public static QueryToken End { get; } = new(QueryTokenKind.End, string.Empty, 0, 0);
    public ReadOnlySpan<char> Span => Source.AsSpan(Start, Length);
    public string Text => Source.Substring(Start, Length);
}

/// <summary>Lexes the query text DSL into tokens; raises <see cref="QueryTranslationException"/> on bad input.</summary>
internal static class QueryTextTokenizer
{
    public static QueryToken Next(string text, ref int index)
    {
        while (index < text.Length && char.IsWhiteSpace(text[index]))
        {
            index++;
        }

        return index == text.Length ? QueryToken.End : LexToken(text, ref index);
    }

    private static QueryToken LexToken(string text, ref int index)
    {
        var c = text[index];
        var start = index;
        if (IsSingleCharacterSymbol(c))
        {
            index++;
            return new QueryToken(QueryTokenKind.Symbol, text, start, 1);
        }

        if (TryLexOperator(text, ref index))
        {
            return new QueryToken(QueryTokenKind.Symbol, text, start, index - start);
        }

        if (c == '"')
        {
            var value = LexString(text, ref index);
            return new QueryToken(QueryTokenKind.String, value, 0, value.Length);
        }

        if (CanStartNumber(c))
        {
            LexNumber(text, ref index);
            return new QueryToken(QueryTokenKind.Number, text, start, index - start);
        }

        if (CanStartWord(c))
        {
            LexWord(text, ref index);
            return new QueryToken(QueryTokenKind.Word, text, start, index - start);
        }

        throw new QueryTranslationException($"Unexpected character '{c}' at position {index} in query text.");
    }

    private static bool IsSingleCharacterSymbol(char c)
        => c is '(' or ')' or '[' or ']' or ',' or '*' or '~';

    private static bool CanStartNumber(char c)
        => c == '-' || char.IsDigit(c);

    private static bool CanStartWord(char c)
        => char.IsLetter(c) || c == '_';

    private static bool TryLexOperator(string text, ref int index)
    {
        var c = text[index];
        var next = index + 1 < text.Length ? text[index + 1] : '\0';
        if (IsTwoCharacterOperator(c, next))
        {
            index += 2;
            return true;
        }

        if (IsSingleCharacterOperator(c))
        {
            index++;
            return true;
        }

        if (c == '=')
        {
            throw new QueryTranslationException($"Unexpected '=' at position {index}; use '==' for equality.");
        }

        return false;
    }

    private static bool IsTwoCharacterOperator(char c, char next)
        => c switch
        {
            '&' => next == '&',
            '|' => next == '|',
            '=' or '!' or '>' or '<' => next == '=',
            _ => false,
        };

    private static bool IsSingleCharacterOperator(char c)
        => c is '!' or '>' or '<';

    private static string LexString(string text, ref int index)
    {
        var start = index + 1; // opening quote
        var length = text.AsSpan(start).IndexOfAny('"', '\\');
        if (length < 0)
        {
            throw new QueryTranslationException("Unterminated string literal in query text.");
        }

        var position = start + length;
        var escapes = 0;
        while (position < text.Length)
        {
            var c = text[position++];
            if (c == '"')
            {
                index = position;
                var content = text.AsSpan(start, index - start - 1);
                return escapes == 0 ? content.ToString() : Unescape(content, escapes);
            }

            if (c != '\\')
            {
                continue;
            }

            if (position == text.Length)
            {
                throw new QueryTranslationException("Unterminated string escape in query text.");
            }

            var escaped = text[position++];
            if (escaped is not ('"' or '\\'))
            {
                throw new QueryTranslationException(
                    $"Unsupported string escape '\\{escaped}' at position {position - 2}; only '\\\"' and '\\\\' are supported.");
            }

            escapes++;
        }

        throw new QueryTranslationException("Unterminated string literal in query text.");
    }

    // LexString already verified each escape. Drop its leading slash when copying to the final string.
    private static string Unescape(ReadOnlySpan<char> content, int escapes)
        => string.Create(content.Length - escapes, content, static (result, source) =>
        {
            var next = 0;
            foreach (ref var character in result)
            {
                if (source[next] == '\\')
                {
                    next++;
                }

                character = source[next++];
            }
        });

    // Numbers: optional leading '-', digits/'.', and an optional well-formed exponent (e/E [+/-] digits) so
    // round-trip ("R") doubles such as 1E+21 or 1.5E-10 re-tokenize as a single Number.
    private static void LexNumber(string text, ref int index)
    {
        ConsumeLeadingMinus(text, ref index);
        ConsumeNumberBody(text, ref index);
        ConsumeExponent(text, ref index);
        ConsumeNumericSuffix(text, ref index);
    }

    private static void ConsumeLeadingMinus(string text, ref int index)
    {
        if (text[index] == '-')
        {
            index++;
        }
    }

    private static void ConsumeNumberBody(string text, ref int index)
    {
        while (index < text.Length && (char.IsDigit(text[index]) || text[index] == '.'))
        {
            index++;
        }
    }

    private static void ConsumeExponent(string text, ref int index)
    {
        if (index >= text.Length || text[index] is not ('e' or 'E'))
        {
            return;
        }

        var exponent = index + 1;
        ConsumeExponentSign(text, ref exponent);
        if (exponent < text.Length && char.IsDigit(text[exponent]))
        {
            index = exponent + 1;
            ConsumeExponentDigits(text, ref index);
        }
    }

    private static void ConsumeExponentSign(string text, ref int exponent)
    {
        if (exponent < text.Length && text[exponent] is '+' or '-')
        {
            exponent++;
        }
    }

    private static void ConsumeExponentDigits(string text, ref int index)
    {
        while (index < text.Length && char.IsDigit(text[index]))
        {
            index++;
        }
    }

    private static void ConsumeNumericSuffix(string text, ref int index)
    {
        // Typed numeric suffix: 'm'/'M' (decimal) or 'u'/'U' (unsigned). Consume one into the token so the
        // parser can disambiguate it (e.g. 1.10m -> decimal, 42u -> ulong). Guard against eating into a word.
        if (index < text.Length && text[index] is 'm' or 'M' or 'u' or 'U' && !StartsWordAfterSuffix(text, index))
        {
            index++;
        }
    }

    private static bool StartsWordAfterSuffix(string text, int index)
    {
        var after = index + 1;
        return after < text.Length && (char.IsLetterOrDigit(text[after]) || text[after] == '_');
    }

    private static void LexWord(string text, ref int index)
    {
        while (index < text.Length && (char.IsLetterOrDigit(text[index]) || text[index] is '_' or '.'))
        {
            index++;
        }
    }
}
