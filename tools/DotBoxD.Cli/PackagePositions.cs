using System.Text;
using System.Text.Json;
using DotBoxD.Kernels.Model;
using DotBoxD.Plugins.Inspection;

namespace DotBoxD.Cli;

/// <summary>
/// Moves positions from the package's embedded <c>module</c> object, which the importer counts from, to the file.
/// </summary>
internal static class PackagePositions
{
    public static KernelInspection ToFile(KernelInspection inspection, string packageJson)
    {
        var (lines, columns) = ModuleStart(packageJson);
        SourceSpan Move(SourceSpan span)
            => new(span.Line + lines, span.Line == 1 ? span.Column + columns : span.Column);

        return inspection with
        {
            Diagnostics = [.. inspection.Diagnostics.Select(diagnostic =>
                diagnostic.Span is { } span ? diagnostic with { Span = Move(span) } : diagnostic)],
            Operations = [.. inspection.Operations.Select(operation => operation with { Span = Move(operation.Span) })]
        };
    }

    // Line breaks and characters before the module object, counted the way the importer counts them.
    private static (int Lines, int Columns) ModuleStart(string json)
    {
        var bytes = Encoding.UTF8.GetBytes(json);
        var reader = new Utf8JsonReader(bytes);
        while (reader.Read())
        {
            if (reader.CurrentDepth != 1 || reader.TokenType != JsonTokenType.PropertyName || !reader.ValueTextEquals("module"))
            {
                continue;
            }

            reader.Read();
            var before = Encoding.UTF8.GetString(bytes, 0, (int)reader.TokenStartIndex)
                .Replace("\r\n", "\n", StringComparison.Ordinal)
                .Replace('\r', '\n');
            return (before.Count(character => character == '\n'), before.Length - before.LastIndexOf('\n') - 1);
        }

        return (0, 0);
    }
}
