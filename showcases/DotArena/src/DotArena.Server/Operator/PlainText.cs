using System.Globalization;

namespace DotArena.Server.Operator;

/// <summary>
/// Makes plugin-controlled text safe to print and log. A terminal obeys control characters: ESC and CSI sequences
/// can erase earlier lines (the operator link with its token, the plugin's own fault lines), forge new ones, set
/// the window title or write the clipboard. Those, and the invisible format characters that reorder or pad what a
/// reader sees (direction overrides, zero-width characters, line and paragraph separators), are replaced with
/// <c>?</c>.
/// </summary>
public static class PlainText
{
    public static string Clean(ReadOnlySpan<char> text)
    {
        var result = text.ToString();
        return !ContainsUnsafe(result)
            ? result
            : string.Create(result.Length, result, static (span, source) =>
            {
                for (var i = 0; i < span.Length; i++)
                {
                    var c = source[i];
                    span[i] = c == '\t' ? ' ' : IsUnsafe(c) ? '?' : c;
                }
            });
    }

    private static bool ContainsUnsafe(string text)
    {
        foreach (var c in text)
        {
            if (IsUnsafe(c))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsUnsafe(char c)
        => char.IsControl(c) || char.GetUnicodeCategory(c) is UnicodeCategory.Format
            or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator;
}
