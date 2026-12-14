using System.Net;
using System.Net.Sockets;
using System.Runtime.Versioning;
using DotBoxD.Capabilities;
using DotBoxD.Isolation;

namespace DotBoxD.Kernels.Tests.Isolation;

[SupportedOSPlatform("windows10.0.16299")]
public sealed class WindowsWorkerIsolationTests
{
    private const string HostSecretName = "DOTBOXD_HOST_SECRET";

    [Fact]
    [SupportedOSPlatform("windows10.0.16299")]
    public async Task WindowsWorkerDoesNotInheritHostEnvironmentSecrets()
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 16299))
        {
            return;
        }

        var executable = GetCommandExecutable();
        if (executable is null)
        {
            return;
        }

        var previous = Environment.GetEnvironmentVariable(HostSecretName);
        Environment.SetEnvironmentVariable(HostSecretName, "host-only-secret");
        try
        {
            await using var worker = await LaunchCommand(executable, ["/c", "set"]);
            using var output = new StreamReader(worker.StandardOutput);
            var outputTask = output.ReadToEndAsync();
            var exitCode = await worker.WaitForExitAsync();
            var standardOutput = await outputTask;

            Assert.Equal(0, exitCode);
            Assert.DoesNotContain(HostSecretName + "=", standardOutput, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            Environment.SetEnvironmentVariable(HostSecretName, previous);
        }
    }

    [Fact]
    [SupportedOSPlatform("windows10.0.16299")]
    public async Task WindowsWorkerCannotReadAnUnlistedFile()
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 16299))
        {
            return;
        }

        var executable = GetCommandExecutable();
        if (executable is null)
        {
            return;
        }

        var protectedFile = Path.GetTempFileName();
        try
        {
            await File.WriteAllTextAsync(protectedFile, "host-only-data");
            await using var worker = await LaunchCommand(
                executable,
                ["/c", "if", "exist", protectedFile, "exit", "/b", "1", "exit", "/b", "0"]);

            var exitCode = await worker.WaitForExitAsync();
            Assert.Equal(0, exitCode);
        }
        finally
        {
            File.Delete(protectedFile);
        }
    }

    [Fact]
    [SupportedOSPlatform("windows10.0.16299")]
    public async Task WindowsWorkerCannotReachAHostLoopbackListener()
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 16299))
        {
            return;
        }

        var curl = Path.Combine(Environment.SystemDirectory, "curl.exe");
        if (!File.Exists(curl))
        {
            return;
        }

        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        await using var worker = await LaunchCommand(
            curl,
            ["--connect-timeout", "1", "--max-time", "2", $"http://127.0.0.1:{port}/"]);

        var exitCode = await worker.WaitForExitAsync();
        Assert.NotEqual(0, exitCode);
    }

    private static string? GetCommandExecutable()
    {
        var executable = Path.Combine(Environment.SystemDirectory, "cmd.exe");
        return File.Exists(executable) ? executable : null;
    }

    private static ValueTask<WorkerProcess> LaunchCommand(string executable, IReadOnlyList<string> arguments)
    {
        var profile = new IsolationProfile(
            "windows-adversarial",
            AllowedReadPaths: [executable],
            MaxMemoryBytes: 512L * 1024 * 1024,
            MaxProcesses: 2,
            MaxLifetime: TimeSpan.FromSeconds(10))
        {
            RequireAuthenticatedIpc = false
        };
        return new WindowsAppContainerBackend().LaunchAsync(
            new WorkerLaunchRequest(new PluginIdentity("windows.adversarial", "1"), executable, arguments),
            profile);
    }
}
