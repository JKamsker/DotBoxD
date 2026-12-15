using DotBoxD.Isolation;
using DotBoxD.Services.Transport;

namespace DotArena.Contracts.Ipc;

/// <summary>
/// How a plugin worker reaches the host. An isolated worker (an OS sandbox started by DotBoxD.Isolation) is
/// launched with <see cref="StdioArgument"/>: it proves the launch secret the host put in its environment, then
/// speaks RPC over its standard input and output. A worker started without isolation gets a named pipe instead.
/// Isolated workers must write diagnostics to standard error, because standard output carries RPC frames.
/// </summary>
public static class PluginWorkerConnection
{
    /// <summary>The single argument an isolated worker is started with.</summary>
    public const string StdioArgument = "--stdio";

    /// <summary>Largest RPC frame either side accepts on the isolated channel (DotBoxD.Isolation's maximum).</summary>
    public const int MaxFrameBytes = WorkerIpcProtocol.DefaultMaxFrameBytes;

    /// <summary>Frames per second either side accepts before it drops the channel as abusive.</summary>
    public const int MaxFramesPerSecond = 20_000;

    /// <summary>
    /// Returns an authenticated transport over standard input/output when <paramref name="args"/> request an
    /// isolated worker, or <see langword="null"/> when they name a pipe.
    /// </summary>
    public static async Task<ITransport?> TryConnectIsolatedAsync(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);
        if (args is not [StdioArgument])
        {
            return null;
        }

        var token = Environment.GetEnvironmentVariable("DOTBOXD_WORKER_AUTH")
            ?? throw new InvalidOperationException("The isolated worker was started without a launch secret.");
        var input = Console.OpenStandardInput();
        var output = Console.OpenStandardOutput();
        var authenticator = WorkerIpcAuthenticator.FromToken(token);
        var challenge = await WorkerIpcProtocol.ReadChallengeAsync(input).ConfigureAwait(false);
        await WorkerIpcProtocol.WriteProofAsync(output, authenticator.CreateProof(challenge)).ConfigureAwait(false);
        var channel = new WorkerRpcChannel(input, output, MaxFrameBytes, MaxFramesPerSecond);
        return new SingleConnectionTransport(channel, ownsConnection: true);
    }
}
