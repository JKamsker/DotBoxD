using DotBoxD.Capabilities;
using DotBoxD.Isolation;
using System.Runtime.Versioning;

namespace DotBoxD.Kernels.Tests.Isolation;

public sealed class WorkerSupervisorTests
{
    [Fact]
    public async Task UnsupportedBackendFailsClosedWithoutStartingAProcess()
    {
        var backend = new UnsupportedBackend();
        var supervisor = new WorkerSupervisor(backend);
        var request = new WorkerLaunchRequest(new PluginIdentity("worker.plugin", "1.0.0"), "/bin/true");
        var profile = new IsolationProfile("required-linux", RequireNetworkIsolation: true);

        await Assert.ThrowsAsync<WorkerIsolationUnavailableException>(() => supervisor.StartAsync(request, profile).AsTask());
        Assert.False(backend.Launched);
    }

    [Fact]
    public void ProfileSnapshotsPathsAndDefaultsToNetworkIsolation()
    {
        var profile = new IsolationProfile("default", AllowedReadPaths: new[] { "/usr" });

        Assert.True(profile.RequireNetworkIsolation);
        Assert.Equal(Path.GetFullPath("/usr"), profile.ReadPaths.Single());
        Assert.Equal(TimeSpan.FromMinutes(5), profile.EffectiveMaxLifetime);
        Assert.True(profile.RequireAuthenticatedIpc);
    }

    [Fact]
    public void DefaultBackendNeverFallsBackToAnOrdinaryProcess()
    {
        var backend = WorkerIsolationBackendFactory.CreateDefault();
        var profile = new IsolationProfile("required");

        if (OperatingSystem.IsLinux())
        {
            Assert.IsType<LinuxBubblewrapBackend>(backend);
        }
        else if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 16299))
        {
            Assert.IsType<WindowsAppContainerBackend>(backend);
        }
        else
        {
            Assert.False(backend.IsSupported(profile));
        }
    }

    [Fact]
    [SupportedOSPlatform("windows10.0.16299")]
    public async Task WindowsBackendRejectsProtectedSystemPathsBeforeLaunch()
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 16299))
        {
            return;
        }

        var backend = new WindowsAppContainerBackend();
        var systemExecutable = Path.Combine(Environment.SystemDirectory, "cmd.exe");
        var profile = new IsolationProfile("protected", AllowedReadPaths: [Environment.SystemDirectory])
        {
            RequireAuthenticatedIpc = false
        };

        await Assert.ThrowsAsync<WorkerLaunchException>(() => backend.LaunchAsync(
            new WorkerLaunchRequest(new PluginIdentity("protected", "1"), systemExecutable),
            profile).AsTask());
    }

    [Fact]
    [SupportedOSPlatform("windows10.0.16299")]
    public async Task WindowsBackendLaunchesAWorkerWithBrokerPipesAndResourceLimits()
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 16299))
        {
            return;
        }

        var systemExecutable = Path.Combine(Environment.SystemDirectory, "cmd.exe");
        if (!File.Exists(systemExecutable))
        {
            return;
        }

        var profile = new IsolationProfile(
            "windows-integration",
            AllowedReadPaths: [systemExecutable],
            MaxMemoryBytes: 512L * 1024 * 1024,
            MaxProcesses: 2,
            MaxLifetime: TimeSpan.FromSeconds(10))
        {
            RequireAuthenticatedIpc = false
        };
        var backend = new WindowsAppContainerBackend();
        if (!backend.IsSupported(profile))
        {
            return;
        }

        await using var worker = await backend.LaunchAsync(
            new WorkerLaunchRequest(
                new PluginIdentity("windows.integration", "1"),
                systemExecutable,
                ["/c", "set"],
                new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["DOTBOXD_TEST"] = "environment-ok"
                }),
            profile);
        using var output = new StreamReader(worker.StandardOutput);
        using var error = new StreamReader(worker.StandardError);
        var outputTask = output.ReadToEndAsync();
        var errorTask = error.ReadToEndAsync();
        var exitCode = await worker.WaitForExitAsync();
        var standardOutput = await outputTask;
        var standardError = await errorTask;
        Assert.True(exitCode == 0, $"Worker exited with {exitCode}: {standardError}");
        Assert.Contains("DOTBOXD_TEST=environment-ok", standardOutput, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task WorkerAuthenticationBindsTheProofToIdentityAndPolicyVersion()
    {
        var identity = new PluginIdentity("worker.plugin", "1.0.0");
        var session = new CapabilitySession(identity, 7);
        var authenticator = WorkerIpcAuthenticator.CreateRandom();
        var challenge = authenticator.CreateChallenge(session);
        var proof = authenticator.CreateProof(challenge);

        Assert.True(authenticator.Verify(challenge, proof, session));
        Assert.False(authenticator.Verify(
            challenge,
            proof,
            new CapabilitySession(identity, 8)));

        await using var stream = new MemoryStream();
        await WorkerIpcProtocol.WriteChallengeAsync(stream, challenge);
        stream.Position = 0;
        var roundTrip = await WorkerIpcProtocol.ReadChallengeAsync(stream);
        Assert.Equal(challenge.CorrelationId, roundTrip.CorrelationId);
        Assert.Equal(challenge.Identity, roundTrip.Identity);
        Assert.Equal(challenge.PolicyVersion, roundTrip.PolicyVersion);
        Assert.Equal(challenge.Nonce, roundTrip.Nonce);
    }

    [Fact]
    public async Task WorkerProtocolRejectsMalformedChallengeFields()
    {
        await using var stream = new MemoryStream();
        var payload = System.Text.Encoding.UTF8.GetBytes(
            "{\"CorrelationId\":\"00000000-0000-0000-0000-000000000001\",\"Identity\":{\"Id\":\"worker\",\"Version\":\"1\"},\"PolicyVersion\":1,\"Nonce\":\"AQ==\"}");
        var header = new byte[9];
        "DBWI"u8.CopyTo(header);
        header[4] = 1;
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(5), payload.Length);
        await stream.WriteAsync(header);
        await stream.WriteAsync(payload);
        stream.Position = 0;

        await Assert.ThrowsAsync<WorkerIpcProtocolException>(() => WorkerIpcProtocol.ReadChallengeAsync(stream).AsTask());
    }

    [Fact]
    public async Task LinuxBackendRunsAProcessInsideTheRequiredNamespaceWhenAvailable()
    {
        if (!OperatingSystem.IsLinux())
        {
            return;
        }

        var profile = new IsolationProfile(
            "integration-linux",
            AllowedReadPaths: new[] { "/bin" },
            MaxMemoryBytes: 2L * 1024 * 1024 * 1024,
            MaxProcesses: 256,
            MaxLifetime: TimeSpan.FromSeconds(5))
        {
            RequireAuthenticatedIpc = false
        };
        var backend = new LinuxBubblewrapBackend();
        if (!backend.IsSupported(profile))
        {
            return;
        }

        await using var process = await backend.LaunchAsync(
            new WorkerLaunchRequest(new PluginIdentity("integration.worker", "1.0.0"), "/bin/true"),
            profile);
        Assert.Equal(0, await process.WaitForExitAsync());
    }

    [Fact]
    public async Task LinuxBackendDoesNotExposeHostEtcOrNetworkInterfaces()
    {
        if (!OperatingSystem.IsLinux())
        {
            return;
        }

        var profile = new IsolationProfile(
            "integration-deny-host",
            AllowedReadPaths: new[] { "/bin" },
            MaxMemoryBytes: 2L * 1024 * 1024 * 1024,
            MaxProcesses: 256,
            MaxLifetime: TimeSpan.FromSeconds(5))
        {
            RequireAuthenticatedIpc = false
        };
        var backend = new LinuxBubblewrapBackend();
        if (!backend.IsSupported(profile))
        {
            return;
        }

        await using var process = await backend.LaunchAsync(
            new WorkerLaunchRequest(
                new PluginIdentity("integration.worker", "1.0.0"),
                "/bin/sh",
                new[] { "-c", "test ! -e /etc/passwd && test ! -e /sys/class/net/eth0" }),
            profile);

        Assert.Equal(0, await process.WaitForExitAsync());
    }

    private sealed class UnsupportedBackend : IWorkerIsolationBackend
    {
        public bool Launched { get; private set; }

        public bool IsSupported(IsolationProfile profile) => false;

        public ValueTask<WorkerProcess> LaunchAsync(WorkerLaunchRequest request, IsolationProfile profile, CancellationToken cancellationToken = default)
        {
            Launched = true;
            throw new InvalidOperationException("Must not launch an unsupported profile.");
        }
    }
}
