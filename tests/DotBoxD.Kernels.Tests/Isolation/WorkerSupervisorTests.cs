using DotBoxD.Capabilities;
using DotBoxD.Isolation;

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
        else
        {
            Assert.False(backend.IsSupported(profile));
        }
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
