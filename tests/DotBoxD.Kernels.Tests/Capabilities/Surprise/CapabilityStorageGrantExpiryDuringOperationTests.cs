using DotBoxD.Hosting.Capabilities;
using static DotBoxD.Kernels.Tests.Capabilities.StorageLinkTestSupport;

namespace DotBoxD.Kernels.Tests.Capabilities;

/// <summary>Storage operations must stop when the grant that admitted them expires.</summary>
public sealed class CapabilityStorageGrantExpiryDuringOperationTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("broker-grant-expiry-");
    private readonly CapabilityStorageRootRegistry _roots = new();

    [Fact]
    public async Task WriteDoesNotCommitAfterGrantExpiresWhileBeforeLeafAccessIsBlocked()
    {
        using var broker = new CapabilityStorageBroker(null, null, _roots);
        var context = Context(
            "grant-expiry.write",
            _root.FullName,
            expiresAt: DateTimeOffset.UtcNow.AddMilliseconds(400));
        var path = Path.Combine(_root.FullName, "after-expiry.txt");
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();

        Task write;
        using (CapabilityStorageRoots.UseBeforeLeafAccessForTests(_ =>
               {
                   entered.Set();
                   release.Wait(TimeSpan.FromSeconds(10));
               }))
        {
            write = Task.Run(() => broker.WriteAsync(context, path, "late"u8.ToArray(), default).AsTask());
        }

        Assert.True(entered.Wait(TimeSpan.FromSeconds(10)));
        await Task.Delay(700);
        release.Set();

        var exception = await Record.ExceptionAsync(() => write);
        AssertFailClosed(exception);
        Assert.False(File.Exists(path));
    }

    [Fact]
    public async Task ReadDoesNotReturnDataAfterGrantExpiresWhileBeforeLeafAccessIsBlocked()
    {
        using var broker = new CapabilityStorageBroker(null, null, _roots);
        var path = Path.Combine(_root.FullName, "before-expiry.txt");
        await File.WriteAllBytesAsync(path, "secret"u8.ToArray());
        var context = Context(
            "grant-expiry.read",
            _root.FullName,
            expiresAt: DateTimeOffset.UtcNow.AddMilliseconds(400));
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();

        Task<byte[]> read;
        using (CapabilityStorageRoots.UseBeforeLeafAccessForTests(_ =>
               {
                   entered.Set();
                   release.Wait(TimeSpan.FromSeconds(10));
               }))
        {
            read = Task.Run(() => broker.ReadAsync(context, path, default).AsTask());
        }

        Assert.True(entered.Wait(TimeSpan.FromSeconds(10)));
        await Task.Delay(700);
        release.Set();

        var exception = await Record.ExceptionAsync(() => read);
        AssertFailClosed(exception);
    }

    private static void AssertFailClosed(Exception? exception)
    {
        Assert.NotNull(exception);
        Assert.True(
            exception is CapabilityStorageException or OperationCanceledException,
            $"Expected storage denial or cancellation, got {exception.GetType().Name}.");
    }

    public void Dispose() => _root.Delete(recursive: true);
}
