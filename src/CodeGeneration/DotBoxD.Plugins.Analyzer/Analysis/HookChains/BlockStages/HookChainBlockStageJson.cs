using System.Text.RegularExpressions;
using static DotBoxD.Plugins.Analyzer.Analysis.Rpc.DotBoxDRpcJsonLowerer;
using TypeNames = DotBoxD.Plugins.Analyzer.Analysis.Lowering.DotBoxDGenerationNames.TypeNames;

namespace DotBoxD.Plugins.Analyzer.Analysis.HookChains;

/// <summary>
/// Fits a lowered body into its chain. All stages of a chain share one function, so the body's own locals get the
/// stage's name in front, and its final return becomes an assignment to the variable the next stage reads.
/// </summary>
internal static class HookChainBlockStageJson
{
    // Not a C# identifier, so a local in the body can never look like a variable from outside the stage.
    private const string InputMarker = "$in:";
    private const string JsonImporter = TypeNames.GlobalPrefix + "DotBoxD.Kernels.Serialization.Json.JsonImporter";
    private const string ReturnStart = "{\"op\":\"return\",\"value\":";

    // Every place the lowerer writes a variable name. A quote inside a string literal is escaped, so user text
    // cannot match.
    private static readonly Regex VariableName = new(
        "(?<site>\"var\":\"|\"op\":\"set\",\"name\":\"|\"op\":\"forRange\",\"local\":\")(?<name>[^\"\\\\]+)\"",
        RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(1));

    /// <summary>Reads a variable that exists outside the stage, under its own name.</summary>
    public static string StageInput(string variable) => Var(InputMarker + variable);

    /// <summary>C# that rebuilds the statements through the public JSON importer.</summary>
    public static string StatementsSource(string body, string outputType, string valueVariable)
    {
        var scoped = VariableName.Replace(body, match =>
            match.Groups["site"].Value + ScopedName(match.Groups["name"].Value, valueVariable) + "\"");
        var returned = scoped.LastIndexOf(ReturnStart, StringComparison.Ordinal);
        var statements = scoped.Substring(0, returned) +
            "{\"op\":\"set\",\"name\":" + Str(valueVariable) + ",\"value\":" +
            scoped.Substring(returned + ReturnStart.Length);
        var module = "{\"id\":\"stage\",\"version\":\"1.0.0\",\"functions\":[{\"id\":\"Select\",\"returnType\":" +
            outputType + ",\"body\":" + statements + "}]}";
        return TypeNames.GlobalEnumerable + ".ToArray<" + TypeNames.GlobalStatement + ">(" +
            JsonImporter + ".Import(" + LiteralReader.StringLiteral(module) + ").Functions[0].Body)";
    }

    private static string ScopedName(string name, string valueVariable)
        => name.StartsWith(InputMarker, StringComparison.Ordinal)
            ? name.Substring(InputMarker.Length)
            : valueVariable + "." + name;
}
