using System.Text.Json;
using System.Text.Json.Serialization;
using DotBoxD.Kernels.Model;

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

    public static string WriteError(string message)
        => JsonSerializer.Serialize(new { SchemaVersion, Error = message }, Options);

    public static string Write(ExplainReport report)
    {
        var inspection = report.Inspection;
        return JsonSerializer.Serialize(
            new
            {
                SchemaVersion,
                inspection.ModuleId,
                inspection.Accepted,
                Diagnostics = inspection.Diagnostics.Select(diagnostic => new
                {
                    diagnostic.Code,
                    diagnostic.Message,
                    diagnostic.Severity,
                    Position = Position(diagnostic.Span)
                }),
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
                Operations = inspection.Operations.Select(operation => new
                {
                    operation.Function,
                    operation.Kind,
                    operation.Name,
                    operation.Depth,
                    Position = Position(operation.Span)
                }),
                inspection.OperationsTruncated
            },
            Options);
    }

    private static object? Position(SourceSpan? span) => span is null ? null : new { span.Line, span.Column };
}
