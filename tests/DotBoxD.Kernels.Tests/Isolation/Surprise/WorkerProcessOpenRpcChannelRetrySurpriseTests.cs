using System.Diagnostics;
using DotBoxD.Capabilities;
using DotBoxD.Isolation;

namespace DotBoxD.Kernels.Tests.Isolation;

public sealed class WorkerProcessOpenRpcChannelRetrySurpriseTests
{
    [Theory]
    [InlineData(WorkerIpcProtocol.DefaultMaxFrameBytes, 0)]
    [InlineData(0, 128)]
    [InlineData(int.MaxValue, 128)]
    public async Task Invalid_channel_limits_do_not_consume_the_authenticated_channel_claim(
        int maxFrameBytes,
        int maxFramesPerSecond)
    {
        var session = new CapabilitySession(new PluginIdentity("worker.retry", "1"), 1);
        var authenticator = WorkerIpcAuthenticator.CreateRandom();
        using var process = StartHandshakeWorker(authenticator);
        await using var worker = new WorkerProcess(process, TimeSpan.FromSeconds(10));
        await worker.AuthenticateAsync(authenticator, session);

        Assert.Throws<ArgumentOutOfRangeException>(
            () => worker.OpenRpcChannel(session, maxFrameBytes, maxFramesPerSecond));

        await using var channel = worker.OpenRpcChannel(session);
        Assert.Same(session, channel.AuthenticatedSession);
    }

    private static Process StartHandshakeWorker(WorkerIpcAuthenticator authenticator)
    {
        var startInfo = new ProcessStartInfo(FindDotnetHost())
        {
            RedirectStandardError = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            UseShellExecute = false,
        };
        startInfo.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "DotBoxD.Isolation.TestWorker.dll"));
        startInfo.ArgumentList.Add("handshake");
        startInfo.Environment["DOTBOXD_WORKER_AUTH"] = authenticator.ExportToken();

        return Process.Start(startInfo) ?? throw new InvalidOperationException("The handshake worker did not start.");
    }

    private static string FindDotnetHost()
    {
        if (Environment.ProcessPath is { } process && Path.GetFileNameWithoutExtension(process) == "dotnet")
        {
            return process;
        }

        return (Environment.GetEnvironmentVariable("PATH") ?? string.Empty)
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Select(directory => Path.Combine(directory, "dotnet" + (OperatingSystem.IsWindows() ? ".exe" : string.Empty)))
            .First(File.Exists);
    }
}
