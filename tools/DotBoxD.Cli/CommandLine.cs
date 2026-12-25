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

        Exit codes: 0 accepted, 1 rejected, 2 wrong arguments, a file that is not a valid
        package or module, or a report that could not be written.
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
        string text;
        int exit;
        try
        {
            var options = ExplainOptions.Parse(args);
            var report = await ExplainCommand.RunAsync(options, cancellationToken).ConfigureAwait(false);
            text = json ? JsonReport.Write(report) : TextReport.Write(report);
            exit = report.Inspection.Accepted ? Accepted : Rejected;
        }
        catch (Exception exception) when (exception is ArgumentException or IOException or UnauthorizedAccessException
            or JsonException or SandboxValidationException)
        {
            if (!json)
            {
                await error.WriteLineAsync(TextReport.WriteError(exception)).ConfigureAwait(false);
                return InvalidInput;
            }

            text = JsonReport.WriteError(exception.Message);
            exit = InvalidInput;
        }

        try
        {
            await output.WriteLineAsync(text).ConfigureAwait(false);
            return exit;
        }
        catch (IOException exception)
        {
            await error.WriteLineAsync($"The report could not be written: {TextReport.WriteError(exception)}").ConfigureAwait(false);
            return InvalidInput;
        }
    }
}
