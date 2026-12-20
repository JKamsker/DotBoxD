using DotBoxD.Capabilities;
using DotBoxD.Hosting.Capabilities;
using static DotBoxD.Kernels.Tests.Capabilities.StorageLinkTestSupport;

namespace DotBoxD.Kernels.Tests.Capabilities;

public sealed class CapabilityStorageReconcileAdmissionSurpriseTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("broker-reconcile-admission-");
    private readonly CapabilityStorageRootRegistry _roots = new();

    [Fact]
    public async Task ReconcileIsRejectedWhenThePluginAlreadyUsesItsOperationSlot()
    {
        var limits = new CapabilityResourceLimits(MaxConcurrentOperations: 1);
        var context = Context("reconcile.admission", _root.FullName, limits);
        using var broker = new CapabilityBroker(null, null, _roots);
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        Task write;

        using (CapabilityStorageRoots.UseBeforeLeafAccessForTests(_ =>
               {
                   entered.Set();
                   release.Wait(TimeSpan.FromSeconds(10));
               }))
        {
            write = Task.Run(() => broker.WriteFileAsync(
                context, Path.Combine(_root.FullName, "held.txt"), "abc"u8.ToArray()).AsTask());
        }

        Assert.True(entered.Wait(TimeSpan.FromSeconds(10)));
        var reconcile = broker.ReconcileStorageAsync(context).AsTask();
        try
        {
            var completed = await Task.WhenAny(reconcile, Task.Delay(TimeSpan.FromSeconds(2)));
            Assert.Same(reconcile, completed);
            await Assert.ThrowsAsync<CapabilityStorageException>(() => reconcile);
        }
        finally
        {
            release.Set();
            await write;
            try
            {
                await reconcile;
            }
            catch (CapabilityStorageException exception)
            {
                Assert.NotNull(exception);
            }
        }
    }

    [Fact]
    public async Task ReconcileOperationTimeoutBoundsItsWaitForAWriteLock()
    {
        var limits = new CapabilityResourceLimits(
            MaxConcurrentOperations: 2,
            OperationTimeout: TimeSpan.FromMilliseconds(100));
        var context = Context("reconcile.timeout", _root.FullName, limits);
        var holder = Context("reconcile.timeout", _root.FullName);
        using var broker = new CapabilityBroker(null, null, _roots);
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        Task write;

        using (CapabilityStorageRoots.UseBeforeLeafAccessForTests(_ =>
               {
                   entered.Set();
                   release.Wait(TimeSpan.FromSeconds(10));
               }))
        {
            write = Task.Run(() => broker.WriteFileAsync(
                holder, Path.Combine(_root.FullName, "held.txt"), "abc"u8.ToArray()).AsTask());
        }

        Assert.True(entered.Wait(TimeSpan.FromSeconds(10)));
        var reconcile = broker.ReconcileStorageAsync(context).AsTask();
        try
        {
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => reconcile.WaitAsync(TimeSpan.FromSeconds(2)));
        }
        finally
        {
            release.Set();
            await write;
            try
            {
                await reconcile;
            }
            catch (OperationCanceledException exception)
            {
                Assert.NotNull(exception);
            }
        }
    }

    public void Dispose() => _root.Delete(recursive: true);
}
