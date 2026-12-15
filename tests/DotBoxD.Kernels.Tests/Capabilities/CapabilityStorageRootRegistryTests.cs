using DotBoxD.Capabilities;
using DotBoxD.Hosting.Capabilities;
using DotBoxD.Pushdown.Services.Capabilities;
using static DotBoxD.Kernels.Tests.Capabilities.StorageLinkTestSupport;
using Grant = DotBoxD.Capabilities.CapabilityGrant;
using Request = DotBoxD.Capabilities.CapabilityRequest;
using SharedPolicy = DotBoxD.Capabilities.CapabilityPolicy;

namespace DotBoxD.Kernels.Tests.Capabilities;

/// <summary>Plugin-private storage is enforced by the broker, not by convention.</summary>
public sealed class CapabilityStorageRootRegistryTests : IDisposable
{
    private readonly DirectoryInfo _container = Directory.CreateTempSubdirectory("broker-roots-");
    private readonly CapabilityStorageRootRegistry _roots = new();

    [Fact]
    public void RootsOfDifferentPluginsCannotEqualContainOrNest()
    {
        var a = _container.CreateSubdirectory("a");
        var inner = a.CreateSubdirectory("inner");
        var sibling = _container.CreateSubdirectory("b");

        var canonical = _roots.Register("plugin.a", a.FullName);

        Assert.Throws<InvalidOperationException>(() => _roots.Register("plugin.b", a.FullName));
        Assert.Throws<InvalidOperationException>(() => _roots.Register("plugin.b", inner.FullName));
        Assert.Throws<InvalidOperationException>(() => _roots.Register("plugin.b", _container.FullName));
        Assert.Equal(canonical, _roots.Register("plugin.a", a.FullName + Path.DirectorySeparatorChar));
        _roots.Register("plugin.a", inner.FullName);
        _roots.Register("plugin.b", sibling.FullName);
        Assert.Equal(2, _roots.GetRoots("plugin.a").Count);

        Assert.True(_roots.Unregister("plugin.a", inner.FullName));
        Assert.True(_roots.Unregister("plugin.a", a.FullName));
        _roots.Register("plugin.c", inner.FullName);
    }

    [Fact]
    public void DifferentSpellingsOfOneDirectoryAreTheSameRoot()
    {
        if (!OperatingSystem.IsWindows())
            return;

        var a = _container.CreateSubdirectory("CaseRoot");
        _roots.Register("plugin.a", a.FullName);

        Assert.Throws<InvalidOperationException>(() => _roots.Register("plugin.b", a.FullName.ToUpperInvariant()));
        Assert.Throws<InvalidOperationException>(() => _roots.Register("plugin.b", a.FullName.Replace('\\', '/')));
    }

    [Fact]
    public async Task BrokerRejectsGrantsReachingAnotherPluginsRoot()
    {
        var a = _container.CreateSubdirectory("a");
        var nested = a.CreateSubdirectory("nested");
        await File.WriteAllTextAsync(Path.Combine(a.FullName, "private.txt"), "A");
        using var broker = new CapabilityStorageBroker(null, null, _roots);
        var owner = Context("owner", a.FullName);
        await broker.WriteAsync(owner, Path.Combine(a.FullName, "state.txt"), "mine"u8.ToArray(), default);

        // Equal, nested and containing directory grants, and an exact-file grant inside the root.
        foreach (var context in new[]
                 {
                     Context("intruder", a.FullName),
                     Context("intruder", nested.FullName),
                     Context("intruder", _container.FullName),
                     ExactFileContext("intruder", Path.Combine(a.FullName, "private.txt"))
                 })
        {
            await Assert.ThrowsAsync<CapabilityStorageException>(() =>
                broker.ReadAsync(context, Path.Combine(a.FullName, "private.txt"), default).AsTask());
            await Assert.ThrowsAsync<CapabilityStorageException>(() =>
                broker.WriteAsync(context, Path.Combine(a.FullName, "private.txt"), "B"u8.ToArray(), default).AsTask());
        }

        Assert.Equal("A", await File.ReadAllTextAsync(Path.Combine(a.FullName, "private.txt")));
        Assert.Equal("mine"u8.ToArray(), await broker.ReadAsync(owner, Path.Combine(a.FullName, "state.txt"), default));
    }

    [Fact]
    public void WorkerCapabilitiesBindsItsRootToThePlugin()
    {
        var root = _container.CreateSubdirectory("worker");
        var suffix = Guid.NewGuid().ToString("N");
        using var broker = new CapabilityBroker();

        _ = new WorkerCapabilities(Context("worker.a." + suffix, root.FullName), broker, root.FullName);

        Assert.Throws<InvalidOperationException>(() =>
            new WorkerCapabilities(Context("worker.b." + suffix, root.FullName), broker, root.FullName));
        Assert.Equal(
            CapabilityStorageRootRegistry.Canonicalize(root.FullName),
            Assert.Single(CapabilityStorageRootRegistry.Shared.GetRoots("worker.a." + suffix)));
        Assert.True(CapabilityStorageRootRegistry.Shared.Unregister("worker.a." + suffix, root.FullName));
    }

    private static CapabilityBrokerContext ExactFileContext(string pluginId, string file)
    {
        var identity = new PluginIdentity(pluginId, "1");
        Grant[] grants = [new("file.read", file, ["read"]), new("file.write", file, ["write"])];
        return new CapabilityBrokerContext(new CapabilitySession(identity, 1),
            new SharedPolicy(identity, 1, grants.Select(grant => new Request(grant.Id)), grants), new CapabilityResourceLimits());
    }

    public void Dispose() => _container.Delete(recursive: true);
}

