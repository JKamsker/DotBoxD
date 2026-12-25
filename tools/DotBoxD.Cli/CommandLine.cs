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
                 is rejected for a wildcard that matches none of its capabilities, or one that no
                 built-in binding uses, and for an id that no built-in binding uses.
                 For a package, unused grants are ignored.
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
            return await WriteAsync(output, Help, args.Count == 0 ? InvalidInput : Accepted, error).ConfigureAwait(false);
        }

        var json = args.Contains("--json", StringComparer.Ordinal);
        try
        {
            var options = ExplainOptions.Parse(args);
            var report = await ExplainCommand.RunAsync(options, cancellationToken).ConfigureAwait(false);
            return await WriteAsync(
                    output,
                    json ? JsonReport.Write(report) : TextReport.Write(report),
                    report.Inspection.Accepted ? Accepted : Rejected,
                    error)
                .ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is ArgumentException or IOException or UnauthorizedAccessException
            or JsonException or SandboxValidationException)
        {
            return await (json
                    ? WriteAsync(output, JsonReport.WriteError(exception.Message), InvalidInput, error)
                    : WriteAsync(error, TextReport.WriteError(exception), InvalidInput, error))
                .ConfigureAwait(false);
        }
    }

    private static async Task<int> WriteAsync(TextWriter target, string text, int exit, TextWriter error)
    {
        try
        {
            await target.WriteLineAsync(text).ConfigureAwait(false);
            return exit;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // A full or closed output. If the error output is the one that failed, only the exit code is left.
            return ReferenceEquals(target, error)
                ? InvalidInput
                : await WriteAsync(error, $"The report could not be written: {TextReport.WriteError(exception)}", InvalidInput, error)
                    .ConfigureAwait(false);
        }
    }
}
