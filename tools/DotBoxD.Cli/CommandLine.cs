using System.Text.Json;
using DotBoxD.Cli.Reports;
using DotBoxD.Kernels.Model;

namespace DotBoxD.Cli;

/// <summary>Parses arguments, runs the command and writes its report. Never prompts or reads stdin.</summary>
public static class CommandLine
{
    public const int Accepted = 0;
    public const int Rejected = 1;
    public const int InvalidInput = 2;

    private const string Help = """
        DotBoxD local tools

        Usage:
          DotBoxD.Cli explain <package.json|module.json> [--grant <capability>]... [--json]

        Explains whether a plugin package or kernel module would be accepted, why each capability it
        needs is denied, and which lowered operations it runs. Nothing is executed or installed.

        --grant  Grants a capability id without parameters, such as log.write or host.message.*.
                 Repeat it for several. Without it every capability is denied. A bare module
                 is rejected for a wildcard that matches none of its capabilities, and for an
                 id that no built-in binding uses.
        --json   Writes one JSON object instead of text, for failures too.

        Only the built-in host bindings are known here. For a package that calls bindings of your own
        host, call PluginServer.ExplainInstallAsync in that host.

        Exit codes: 0 accepted, 1 rejected, 2 wrong arguments, or a file that is not a valid
        package or module.
        """;

    public static async Task<int> RunAsync(
        IReadOnlyList<string> args,
        TextWriter output,
        TextWriter error,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(error);
        if (args.Count == 0 || args.Any(argument => argument is "--help" or "-h"))
        {
            await output.WriteLineAsync(Help).ConfigureAwait(false);
            return args.Count == 0 ? InvalidInput : Accepted;
        }

        var json = args.Contains("--json", StringComparer.Ordinal);
        try
        {
            var options = ExplainOptions.Parse(args);
            var report = await ExplainCommand.RunAsync(options, cancellationToken).ConfigureAwait(false);
            await output.WriteLineAsync(json ? JsonReport.Write(report) : TextReport.Write(report)).ConfigureAwait(false);
            return report.Inspection.Accepted ? Accepted : Rejected;
        }
        catch (Exception exception) when (exception is ArgumentException or IOException or UnauthorizedAccessException
            or JsonException or SandboxValidationException)
        {
            await (json
                    ? output.WriteLineAsync(JsonReport.WriteError(exception.Message))
                    : error.WriteLineAsync(TextReport.WriteError(exception)))
                .ConfigureAwait(false);
            return InvalidInput;
        }
    }
}
