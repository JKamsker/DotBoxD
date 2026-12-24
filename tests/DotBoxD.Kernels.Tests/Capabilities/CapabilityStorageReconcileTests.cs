using DotBoxD.Capabilities;
using DotBoxD.Hosting.Capabilities;
using static DotBoxD.Kernels.Tests.Capabilities.StorageLinkTestSupport;

namespace DotBoxD.Kernels.Tests.Capabilities;

public sealed class CapabilityStorageReconcileTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("broker-reconcile-");
    private readonly CapabilityStorageRootRegistry _roots = new();

    [Fact]
    public async Task ReconcileRemovesStaleTemporaryFilesAndRecomputesUsage()
    {
        var nested = _root.CreateSubdirectory("nested");
        var context = Context("reconcile", _root.FullName, new CapabilityResourceLimits(MaxStoredBytes: 8, MaxStoredFiles: 2));
        using var broker = new CapabilityStorageBroker(null, null, _roots);
        await broker.WriteAsync(context, Path.Combine(_root.FullName, "kept.txt"), "abc"u8.ToArray(), default);
        // Simulate writes interrupted by a crash after the temporary file was created.
        await File.WriteAllBytesAsync(Path.Combine(_root.FullName, CapabilityStoragePathResolver.TemporaryPrefix + "crash1"), new byte[4]);
        await File.WriteAllBytesAsync(Path.Combine(nested.FullName, CapabilityStoragePathResolver.TemporaryPrefix + "crash2"), new byte[4]);
        await Assert.ThrowsAsync<CapabilityStorageException>(() =>
            broker.WriteAsync(context, Path.Combine(_root.FullName, "blocked.txt"), "x"u8.ToArray(), default).AsTask());

        var result = await broker.ReconcileAsync(context);

        Assert.Equal(new CapabilityStorageReconcileResult(2, 3, 1), result);
        Assert.Equal(["kept.txt"], Directory.EnumerateFiles(_root.FullName, "*", SearchOption.AllDirectories).Select(Path.GetFileName));
        var usage = broker.GetUsage(context.Session.Identity);
        Assert.Equal(3, usage.StoredBytes);
        Assert.Equal(1, usage.StoredFiles);
        await broker.WriteAsync(context, Path.Combine(_root.FullName, "now-fits.txt"), "x"u8.ToArray(), default);
    }

    [Fact]
    public async Task ReconcileWaitsForTheScopeLockHeldByAnActiveWrite()
    {
        var context = Context("reconcile.lock", _root.FullName);
        using var broker = new CapabilityStorageBroker(null, null, _roots);
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        Task write;
        using (CapabilityStorageRoots.UseBeforeLeafAccessForTests(_ =>
               {
                   entered.Set();
                   release.Wait(TimeSpan.FromSeconds(10));
               }))
        {
            write = Task.Run(() => broker.WriteAsync(context, Path.Combine(_root.FullName, "slow.txt"), "abc"u8.ToArray(), default).AsTask());
        }

        Assert.True(entered.Wait(TimeSpan.FromSeconds(10)));
        var reconcile = broker.ReconcileAsync(context).AsTask();
        await Task.Delay(100);
        Assert.False(reconcile.IsCompleted);
        release.Set();
        await write;

        var result = await reconcile;
        Assert.Equal(new CapabilityStorageReconcileResult(0, 3, 1), result);
    }

    [Fact]
    public async Task ReconcileSkipsWritableRootsThatAreNoLongerAvailable()
    {
        var missingRoot = Path.Combine(_root.FullName, "missing");
        var context = Context("reconcile.missing", missingRoot);
        using var broker = new CapabilityStorageBroker(null, null, _roots);

        var result = await broker.ReconcileAsync(context);

        Assert.Equal(new CapabilityStorageReconcileResult(0, 0, 0), result);
        Assert.False(Directory.Exists(missingRoot));
    }

    public void Dispose() => _root.Delete(recursive: true);
}
