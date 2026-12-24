using DotBoxD.Isolation;
using DotBoxD.Services.Transport;

namespace DotArena.Contracts.Ipc;

/// <summary>
/// How a plugin worker reaches the host. The host launches every worker (in an OS sandbox or not) with
/// <see cref="StdioArgument"/>: it proves the launch secret the host put in its environment, then speaks RPC over
/// its standard input and output. Workers must write diagnostics to standard error, because standard output carries
/// RPC frames. Any other arguments name a pipe, for hosts that connect plugins that way.
/// </summary>
public static class PluginWorkerConnection
{
    /// <summary>The single argument an isolated worker is started with.</summary>
    public const string StdioArgument = "--stdio";

    /// <summary>Largest RPC frame either side accepts on the channel (DotBoxD.Isolation's maximum).</summary>
    public const int MaxFrameBytes = WorkerIpcProtocol.DefaultMaxFrameBytes;

    /// <summary>
    /// Frames per second the worker accepts from the host before it drops the channel. What a worker sends
    /// is limited much lower (<see cref="HostFramesPerSecond"/>).
    /// </summary>
    public const int MaxFramesPerSecond = 20_000;

    /// <summary>
    /// Frames per second the host reads from a worker, and how many it may send in one burst; past it the host makes
    /// the worker wait.
    /// </summary>
    public const int HostFramesPerSecond = 4_000;

    /// <summary>
    /// Returns an authenticated transport over standard input/output when <paramref name="args"/> request an
    /// host-launched worker, or <see langword="null"/> when they name a pipe.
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
