using DotBoxD.Capabilities;
using DotBoxD.Kernels.Model;
using DotBoxD.Kernels.Sandbox;
using DotBoxD.Kernels.Sandbox.Values;
using DotBoxD.Kernels.Tests.Plugins.Rpc;
using DotBoxD.Plugins;
using Grant = DotBoxD.Capabilities.CapabilityGrant;
using Request = DotBoxD.Capabilities.CapabilityRequest;

namespace DotBoxD.Kernels.Tests.Plugins.Capability;

/// <summary>
/// Install identity and server-extension callers come from host-owned sessions, never from the package.
/// </summary>
public sealed class PluginInstallIdentityTests : IDisposable
{
    private static readonly PluginIdentity Killer = new("monster-killer", SemVersion.One.ToString());
    private static readonly PluginIdentity Other = new("plugin-b", SemVersion.One.ToString());
    private readonly CapabilityPolicyStore _store = new();
    private readonly PluginServer _server = PluginServer.Create(
        configureHost: RpcKernelTestPackages.AddKillBinding, defaultPolicy: RpcKernelTestPackages.KillPolicy());

    [Fact]
    public async Task PolicySelectedFromASpoofedManifestIdIsRejectedForAnotherSessionIdentity()
    {
        var killerPolicy = Publish(Killer);
        Publish(Other);
        using var otherLease = _store.OpenSession(Other);
        using var session = _server.CreateSession(otherLease.Session);

        // The package claims to be monster-killer, so a host that selects policy from the manifest picks
        // monster-killer's grants. The bound session identity (plugin-b) must still win.
        var failure = await Assert.ThrowsAsync<SandboxValidationException>(() => session
            .InstallServerExtensionAsync(RpcKernelTestPackages.MonsterKiller(), SandboxPolicyFor(killerPolicy)).AsTask());

        Assert.Contains(failure.Diagnostics, diagnostic => diagnostic.Code == "E-POLICY-ID");
        Assert.False(_server.Kernels.TryGet(Killer.Id, out _));
    }

    [Fact]
    public async Task SharedPolicyInstallsRequireASessionBoundToTheSameIdentity()
    {
        var policy = SandboxPolicyFor(Publish(Killer));
        using var unbound = _server.CreateSession();

        await Assert.ThrowsAsync<SandboxValidationException>(() =>
            _server.InstallServerExtensionAsync(RpcKernelTestPackages.MonsterKiller(), policy).AsTask());
        await Assert.ThrowsAsync<SandboxValidationException>(() =>
            unbound.InstallServerExtensionAsync(RpcKernelTestPackages.MonsterKiller(), policy).AsTask());

        using var lease = _store.OpenSession(Killer);
        using var bound = _server.CreateSession(lease.Session);
        var kernel = await bound.InstallServerExtensionAsync(RpcKernelTestPackages.MonsterKiller(), policy);
        Assert.Same(lease.Session, kernel.CapabilitySession);

        lease.Dispose();
        Assert.True(kernel.IsRevoked);
    }

    [Fact]
    public async Task BoundSessionRejectsAnotherManifestIdEvenWithoutASharedPolicy()
    {
        using var session = _server.CreateSession(new CapabilitySession(Other, 1));

        await Assert.ThrowsAsync<SandboxValidationException>(() =>
            session.InstallServerExtensionAsync(RpcKernelTestPackages.MonsterKiller()).AsTask());
    }

    [Fact]
    public async Task ServerExtensionRunsOnlyForTheInstallerOrAnExplicitlyGrantedCaller()
    {
        var shared = Publish(Killer);
        using var lease = _store.OpenSession(Killer);
        using var session = _server.CreateSession(lease.Session);
        var kernel = await session.InstallServerExtensionAsync(RpcKernelTestPackages.MonsterKiller(), SandboxPolicyFor(shared));
        var ids = SandboxValue.FromList([SandboxValue.FromInt32(2)], SandboxType.I32);
        var stranger = new CapabilitySession(Other, 1);

        await AssertDeniedAsync(() => kernel.InvokeServerExtensionAsync([ids]).AsTask());
        await AssertDeniedAsync(() => kernel.InvokeServerExtensionAsync(stranger, [ids]).AsTask());
        await AssertDeniedAsync(() => kernel.InvokeServerExtensionRpcAsync(stranger, [0]).AsTask());
        Assert.IsType<ListValue>(await kernel.InvokeServerExtensionAsync(lease.Session, [ids]));

        var granted = Publish(Killer, new Grant("kernel.invoke", Other.Id, ["invoke"]));
        using var grantedLease = _store.OpenSession(Killer);
        using var grantedSession = _server.CreateSession(grantedLease.Session);
        var grantedKernel = await grantedSession.InstallServerExtensionAsync(
            RpcKernelTestPackages.MonsterKiller(), SandboxPolicyFor(granted));
        Assert.IsType<ListValue>(await grantedKernel.InvokeServerExtensionAsync(stranger, [ids]));
    }

    private static async Task AssertDeniedAsync(Func<Task> invoke)
    {
        var failure = await Assert.ThrowsAsync<SandboxRuntimeException>(invoke);
        Assert.Equal(SandboxErrorCode.PermissionDenied, failure.Error.Code);
    }

    private CapabilityPolicy Publish(PluginIdentity identity, params Grant[] extra)
    {
        Grant[] grants =
        [
            new("kernel.install", identity.Id, ["install"]),
            new("kernel.execute", identity.Id, ["execute"]),
            new(RpcKernelTestPackages.KillCapability),
            .. extra
        ];
        return _store.Publish(identity, grants.Select(grant => new Request(grant.Id)).DistinctBy(request => request.Id), grants);
    }

    private static SandboxPolicy SandboxPolicyFor(CapabilityPolicy shared)
        => RpcKernelTestPackages.KillPolicy() with
        {
            PluginIdentity = shared.Identity,
            PolicyVersion = shared.Version,
            CapabilityPolicy = shared
        };

    public void Dispose()
    {
        _server.Dispose();
        _store.Dispose();
    }
}
