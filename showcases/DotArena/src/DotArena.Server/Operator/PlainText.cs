namespace DotArena.Server.Operator;

/// <summary>
/// Makes plugin-controlled text safe to print and log. A terminal obeys control characters: ESC and CSI sequences
/// can erase earlier lines (the operator link with its token, the plugin's own fault lines), forge new ones, set
/// the window title or write the clipboard. Those, and the Unicode direction overrides that reorder what a reader
/// sees, are replaced with <c>?</c>.
/// </summary>
public static class PlainText
{
    public static string Clean(ReadOnlySpan<char> text)
    {
        var result = text.ToString();
        return result.AsSpan().IndexOfAny(Unsafe) < 0 && !ContainsControl(result)
            ? result
            : string.Create(result.Length, result, static (span, source) =>
            {
                for (var i = 0; i < span.Length; i++)
                {
                    var c = source[i];
                    span[i] = c == '\t' ? ' ' : char.IsControl(c) || Unsafe.Contains(c) ? '?' : c;
                }
            });
    }

    // Line and paragraph separators, direction marks, embeddings, overrides and isolates.
    private static readonly System.Buffers.SearchValues<char> Unsafe = System.Buffers.SearchValues.Create(
        "\u2028\u2029\u200E\u200F\u061C\u202A\u202B\u202C\u202D\u202E\u2066\u2067\u2068\u2069");

    private static bool ContainsControl(string text)
    {
        foreach (var c in text)
        {
            if (char.IsControl(c))
            {
                return true;
            }
        }

        return false;
    }
}
