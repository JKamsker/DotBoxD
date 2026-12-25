using DotBoxD.Capabilities;
using DotBoxD.Hosting.Capabilities;
using static DotBoxD.Kernels.Tests.Capabilities.StorageLinkTestSupport;

namespace DotBoxD.Kernels.Tests.Capabilities.Surprise;

public sealed class CapabilityStorageBrokerDisposedSurpriseTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("broker-disposed-");
    private readonly CapabilityStorageRootRegistry _roots = new();

    [Fact]
    public async Task ComposedBrokerRejectsStorageAfterDispose()
    {
        var context = Context("disposed.composed", _root.FullName);
        using var broker = new CapabilityBroker(null, null, _roots);
        broker.Dispose();

        await Assert.ThrowsAsync<ObjectDisposedException>(() =>
            broker.WriteFileAsync(context, Path.Combine(_root.FullName, "after-dispose.txt"), "x"u8.ToArray()).AsTask());
    }

    [Fact]
    public async Task DirectWriteRejectsUseAfterDisposeWithoutMutationOrAccounting()
    {
        var audit = new CapabilityAuditBuffer();
        var context = Context("disposed.write", _root.FullName, audit: audit);
        using var broker = new CapabilityStorageBroker(audit, null, _roots);
        broker.Dispose();

        var path = Path.Combine(_root.FullName, "after-dispose.txt");
        await Assert.ThrowsAsync<ObjectDisposedException>(() =>
            broker.WriteAsync(context, path, "x"u8.ToArray(), default).AsTask());

        Assert.False(File.Exists(path));
        Assert.Equal(new CapabilityUsage(), broker.GetUsage(context.Session.Identity));
        Assert.Empty(audit.Snapshot());
    }

    [Fact]
    public async Task DirectReadRejectsUseAfterDispose()
    {
        var audit = new CapabilityAuditBuffer();
        var context = Context("disposed.read", _root.FullName, audit: audit);
        var path = Path.Combine(_root.FullName, "before-dispose.txt");
        await File.WriteAllBytesAsync(path, "existing"u8.ToArray());
        using var broker = new CapabilityStorageBroker(audit, null, _roots);
        broker.Dispose();

        await Assert.ThrowsAsync<ObjectDisposedException>(() => broker.ReadAsync(context, path, default).AsTask());
        Assert.Equal(new CapabilityUsage(), broker.GetUsage(context.Session.Identity));
        Assert.Empty(audit.Snapshot());
    }

    [Fact]
    public async Task DirectReconcileRejectsUseAfterDisposeWithoutCleanupOrAccounting()
    {
        var context = Context("disposed.reconcile", _root.FullName);
        var temporary = Path.Combine(_root.FullName, CapabilityStoragePathResolver.TemporaryPrefix + "crash");
        await File.WriteAllBytesAsync(temporary, "stale"u8.ToArray());
        using var broker = new CapabilityStorageBroker(null, null, _roots);
        broker.Dispose();

        await Assert.ThrowsAsync<ObjectDisposedException>(() => broker.ReconcileAsync(context).AsTask());
        Assert.True(File.Exists(temporary));
        Assert.Equal(new CapabilityUsage(), broker.GetUsage(context.Session.Identity));
    }

    public void Dispose() => _root.Delete(recursive: true);
}
