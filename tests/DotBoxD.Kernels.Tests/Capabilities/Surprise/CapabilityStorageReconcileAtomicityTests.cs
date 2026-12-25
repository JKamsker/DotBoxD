using DotBoxD.Capabilities;
using DotBoxD.Hosting.Capabilities;
using Grant = DotBoxD.Capabilities.CapabilityGrant;
using Request = DotBoxD.Capabilities.CapabilityRequest;

namespace DotBoxD.Kernels.Tests.Capabilities.Surprise;

public sealed class CapabilityStorageReconcileAtomicityTests : IDisposable
{
    private readonly DirectoryInfo _container = Directory.CreateTempSubdirectory("broker-reconcile-atomic-");
    private readonly CapabilityStorageRootRegistry _roots = new();

    [Fact]
    public async Task ReconcileDoesNotMutateEarlierRootsWhenALaterRootIsForeign()
    {
        var first = _container.CreateSubdirectory("first");
        var second = _container.CreateSubdirectory("second");
        var context = Context("reconcile.atomic", first.FullName, second.FullName);
        using var broker = new CapabilityStorageBroker(null, null, _roots);

        await broker.WriteAsync(context, Path.Combine(first.FullName, "kept.txt"), "abc"u8.ToArray(), default);
        var usageBefore = broker.GetUsage(context.Session.Identity);
        var stale = Path.Combine(first.FullName, CapabilityStoragePathResolver.TemporaryPrefix + "crash");
        await File.WriteAllBytesAsync(stale, "stale"u8.ToArray());
        _roots.Register("other.plugin", second.FullName);

        await Assert.ThrowsAsync<CapabilityStorageException>(() => broker.ReconcileAsync(context).AsTask());

        Assert.True(File.Exists(stale));
        Assert.Equal("stale"u8.ToArray(), await File.ReadAllBytesAsync(stale));
        Assert.Equal("abc"u8.ToArray(), await File.ReadAllBytesAsync(Path.Combine(first.FullName, "kept.txt")));
        Assert.Equal(usageBefore, broker.GetUsage(context.Session.Identity));
    }

    [Fact]
    public async Task ReconcileProcessesAllRootsWhenTheyBelongToTheContext()
    {
        var first = _container.CreateSubdirectory("first");
        var second = _container.CreateSubdirectory("second");
        var context = Context("reconcile.atomic.success", first.FullName, second.FullName);
        using var broker = new CapabilityStorageBroker(null, null, _roots);
        var firstStale = Path.Combine(first.FullName, CapabilityStoragePathResolver.TemporaryPrefix + "first");
        var secondStale = Path.Combine(second.FullName, CapabilityStoragePathResolver.TemporaryPrefix + "second");
        await File.WriteAllBytesAsync(firstStale, "one"u8.ToArray());
        await File.WriteAllBytesAsync(secondStale, "two"u8.ToArray());

        var result = await broker.ReconcileAsync(context);

        Assert.Equal(new CapabilityStorageReconcileResult(2, 0, 0), result);
        Assert.False(File.Exists(firstStale));
        Assert.False(File.Exists(secondStale));
    }

    private static CapabilityBrokerContext Context(string pluginId, params string[] roots)
    {
        var identity = new PluginIdentity(pluginId, "1");
        var grants = roots.SelectMany(root => new[]
        {
            new Grant("file.read", root + "/*", ["read"]),
            new Grant("file.write", root + "/*", ["write"])
        }).ToArray();
        var policy = new CapabilityPolicy(identity, 1, grants.Select(grant => new Request(grant.Id)), grants);
        return new CapabilityBrokerContext(new CapabilitySession(identity, 1), policy, new CapabilityResourceLimits());
    }

    public void Dispose() => _container.Delete(recursive: true);
}
