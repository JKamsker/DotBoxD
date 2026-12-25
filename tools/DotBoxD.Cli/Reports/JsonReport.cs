using System.Text.Json;
using System.Text.Json.Serialization;
using DotBoxD.Kernels.Model;
using DotBoxD.Plugins.Inspection;

namespace DotBoxD.Cli.Reports;

/// <summary>Projects reports to a fixed JSON shape, so library types can change without breaking scripts.</summary>
internal static class JsonReport
{
    private const int SchemaVersion = 1;

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
    };

    public static string WriteError(Exception exception)
    {
        var error = exception is SandboxValidationException { Diagnostics: var diagnostics }
            ? string.Join("; ", diagnostics.Take(TextReport.MaxProblems)
                .Select(diagnostic => $"{diagnostic.Code}: {TextReport.Shorten(diagnostic.Message)}"))
            : exception.Message;
        return JsonSerializer.Serialize(new { SchemaVersion, Error = error }, Options);
    }

    public static string Write(ExplainReport report)
    {
        var inspection = report.Inspection;
        return JsonSerializer.Serialize(
            new
            {
                SchemaVersion,
                inspection.ModuleId,
                inspection.Accepted,
                Diagnostics = inspection.Diagnostics.Take(TextReport.MaxProblems).Select(diagnostic => new
                {
                    diagnostic.Code,
                    Message = TextReport.Shorten(diagnostic.Message),
                    diagnostic.Severity,
                    Position = Position(diagnostic.Span)
                }),
                DiagnosticsTruncated = inspection.Diagnostics.Count > TextReport.MaxProblems,
                Capabilities = inspection.Capabilities.Select(capability => new
                {
                    Id = capability.Decision.CapabilityId,
                    capability.Decision.Allowed,
                    capability.Decision.Reason,
                    capability.Decision.Detail,
                    capability.Requested,
                    capability.Required,
                    capability.Bindings
                }),
                Bindings = inspection.Bindings.Select(binding => new
                {
                    binding.Id,
                    binding.RequiredCapability,
                    binding.CostModel.BaseFuel,
                    binding.CostModel.PerByteFuel,
                    binding.CostModel.MaxCallsPerRun,
                    binding.IsAsync
                }),
                Execution = report.Execution.Select(execution => new
                {
                    execution.Entrypoint,
                    FirstRun = new { Mode = execution.FirstRun.SelectedMode, execution.FirstRun.Reason },
                    WarmRun = new { Mode = execution.WarmRun.SelectedMode, execution.WarmRun.Reason }
                }),
                Functions = Functions(inspection.Operations),
                inspection.OperationsTruncated
            },
            Options);
    }

    // The function id is written once per function: a hostile module can combine a long id with many operations.
    private static List<object> Functions(IReadOnlyList<LoweredOperation> operations)
    {
        var functions = new List<object>();
        for (var start = 0; start < operations.Count;)
        {
            var id = operations[start].Function;
            var body = operations.Skip(start).TakeWhile(operation => operation.Function == id).ToArray();
            start += body.Length;
            functions.Add(new
            {
                Id = id,
                Operations = body.Select(operation => new
                {
                    operation.Kind,
                    operation.Name,
                    operation.Depth,
                    Position = Position(operation.Span)
                })
            });
        }

        return functions;
    }

    private static object? Position(SourceSpan? span) => span is null ? null : new { span.Line, span.Column };
}
