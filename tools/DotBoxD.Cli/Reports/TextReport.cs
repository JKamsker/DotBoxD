using System.Globalization;
using System.Text;
using DotBoxD.Kernels;
using DotBoxD.Kernels.Model;

namespace DotBoxD.Cli.Reports;

internal static class TextReport
{
    // A hostile file can cause many problems, each with a long message.
    private const int MaxProblems = 100;
    private const int MaxMessageLength = 2_000;

    public static string Write(ExplainReport report)
    {
        var inspection = report.Inspection;
        var text = new StringBuilder();
        text.Append("Module: ").AppendLine(Clean(inspection.ModuleId));
        text.Append("Result: ").AppendLine(inspection.Accepted ? "accepted" : "rejected");
        Section(text, "Problems", Problems(inspection.Diagnostics, At));
        if (report.HasUnknownCalls)
        {
            text.AppendLine("  Only built-in bindings are known here. If the call is a binding of your own host,")
                .AppendLine("  call PluginServer.ExplainInstallAsync in that host.");
        }

        Section(text, "Capabilities", inspection.Capabilities.Select(capability =>
            $"{(capability.Decision.Allowed ? "granted" : "denied "),-7} {Clean(capability.Decision.CapabilityId)}" +
            (capability.Bindings.Count == 0 ? "" : $" (used by {Clean(string.Join(", ", capability.Bindings))})") +
            $"{Environment.NewLine}          {Clean(capability.Decision.Detail)}"));
        Section(text, "Host bindings", inspection.Bindings.Select(binding =>
            string.Create(CultureInfo.InvariantCulture, $"{Clean(binding.Id)}: base fuel {binding.CostModel.BaseFuel}") +
            (binding.IsAsync ? ", asynchronous" : "")));
        Section(text, "Backend in Auto mode", report.Execution.Select(execution =>
            $"{Clean(execution.Entrypoint)}: starts {Mode(execution.FirstRun.SelectedMode)}, " +
            $"{Mode(execution.WarmRun.SelectedMode)} once warm. {Clean(execution.WarmRun.Reason)}"));
        AppendOperations(text, report);
        return text.ToString().TrimEnd();
    }

    public static string WriteError(Exception exception)
        => exception is SandboxValidationException { Diagnostics: var diagnostics }
            ? string.Join(Environment.NewLine, Problems(diagnostics, static _ => ""))
            : Clean(exception.Message);

    private static IEnumerable<string> Problems(IReadOnlyList<SandboxDiagnostic> diagnostics, Func<SourceSpan?, string> at)
    {
        foreach (var diagnostic in diagnostics.Take(MaxProblems))
        {
            var message = diagnostic.Message.Length <= MaxMessageLength
                ? diagnostic.Message
                : $"{diagnostic.Message[..MaxMessageLength]}...";
            yield return $"{Clean(diagnostic.Code)}{at(diagnostic.Span)}: {Clean(message)}";
        }

        if (diagnostics.Count > MaxProblems)
        {
            yield return string.Create(CultureInfo.InvariantCulture, $"(and {diagnostics.Count - MaxProblems} more)");
        }
    }

    /// <summary>Escapes characters that could forge report lines or drive the terminal.</summary>
    public static string Clean(string value)
    {
        var text = new StringBuilder(value.Length);
        foreach (var rune in value.EnumerateRunes())
        {
            if (Rune.GetUnicodeCategory(rune) is UnicodeCategory.Control or UnicodeCategory.Format
                or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator)
            {
                foreach (var unit in rune.ToString())
                {
                    text.Append("\\u").Append(((int)unit).ToString("x4", CultureInfo.InvariantCulture));
                }
            }
            else
            {
                text.Append(rune.ToString());
            }
        }

        return text.ToString();
    }

    private static void AppendOperations(StringBuilder text, ExplainReport report)
    {
        string? function = null;
        text.AppendLine().AppendLine("Lowered operations:");
        foreach (var operation in report.Inspection.Operations)
        {
            if (operation.Function != function)
            {
                function = operation.Function;
                text.Append("  ").AppendLine(Clean(function));
            }

            text.Append(' ', 4 + (operation.Depth * 2)).Append(Clean(operation.Kind));
            if (operation.Name.Length > 0)
            {
                text.Append(' ').Append(Clean(operation.Name));
            }

            text.AppendLine(At(operation.Span));
        }

        if (report.Inspection.OperationsTruncated)
        {
            text.AppendLine("  (more operations were left out)");
        }
    }

    private static void Section(StringBuilder text, string title, IEnumerable<string> lines)
    {
        var any = false;
        foreach (var line in lines)
        {
            if (!any)
            {
                text.AppendLine().Append(title).AppendLine(":");
                any = true;
            }

            text.Append("  ").AppendLine(line);
        }
    }

    private static string Mode(ExecutionMode mode) => mode == ExecutionMode.Compiled ? "compiled" : "interpreted";

    private static string At(SourceSpan? span)
        => span is null ? "" : string.Create(CultureInfo.InvariantCulture, $" ({span.Line}:{span.Column})");
}
