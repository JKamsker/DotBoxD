using System.Collections.Concurrent;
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
        var expiresAt = DateTimeOffset.UtcNow.AddSeconds(3);
        var context = Context(
            "grant-expiry.write",
            _root.FullName,
            expiresAt: expiresAt);
        var path = Path.Combine(_root.FullName, "after-expiry.txt");
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var leafAccesses = new ConcurrentQueue<string>();

        Task write;
        using (CapabilityStorageRoots.UseLeafAccessForTests(leafAccesses.Enqueue))
        using (CapabilityStorageRoots.UseBeforeLeafAccessForTests(_ =>
               {
                   entered.Set();
                   release.Wait(TimeSpan.FromSeconds(10));
               }))
        {
            write = Task.Run(() => broker.WriteAsync(context, path, "late"u8.ToArray(), default).AsTask());
        }

        Assert.True(entered.Wait(TimeSpan.FromSeconds(10)));
        await WaitForExpiry(expiresAt);
        release.Set();

        var exception = await Record.ExceptionAsync(() => write);
        AssertFailClosed(exception);
        Assert.False(File.Exists(path));
        Assert.Empty(leafAccesses);
        Assert.Empty(Directory.EnumerateFiles(_root.FullName));
    }

    [Fact]
    public async Task ReadDoesNotReturnDataAfterGrantExpiresWhileBeforeLeafAccessIsBlocked()
    {
        using var broker = new CapabilityStorageBroker(null, null, _roots);
        var path = Path.Combine(_root.FullName, "before-expiry.txt");
        await File.WriteAllBytesAsync(path, "secret"u8.ToArray());
        var expiresAt = DateTimeOffset.UtcNow.AddSeconds(3);
        var context = Context(
            "grant-expiry.read",
            _root.FullName,
            expiresAt: expiresAt);
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var leafAccesses = new ConcurrentQueue<string>();

        Task<byte[]> read;
        using (CapabilityStorageRoots.UseLeafAccessForTests(leafAccesses.Enqueue))
        using (CapabilityStorageRoots.UseBeforeLeafAccessForTests(_ =>
               {
                   entered.Set();
                   release.Wait(TimeSpan.FromSeconds(10));
               }))
        {
            read = Task.Run(() => broker.ReadAsync(context, path, default).AsTask());
        }

        Assert.True(entered.Wait(TimeSpan.FromSeconds(10)));
        await WaitForExpiry(expiresAt);
        release.Set();

        var exception = await Record.ExceptionAsync(() => read);
        AssertFailClosed(exception);
        Assert.Empty(leafAccesses);
    }

    [Theory]
    [InlineData("read.open")]
    [InlineData("read.completed")]
    public async Task ReadDoesNotReturnDataAfterGrantExpiresDuringLeafAccess(string blockedAt)
    {
        using var broker = new CapabilityStorageBroker(null, null, _roots);
        var path = Path.Combine(_root.FullName, "leaf-open.txt");
        await File.WriteAllBytesAsync(path, "secret"u8.ToArray());
        var expiresAt = DateTimeOffset.UtcNow.AddSeconds(3);
        var context = Context("grant-expiry.read-leaf", _root.FullName, expiresAt: expiresAt);
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var leafAccesses = new ConcurrentQueue<(string Operation, DateTimeOffset At)>();

        Task<byte[]> read;
        using (CapabilityStorageRoots.UseLeafAccessForTests(operation =>
               {
                   leafAccesses.Enqueue((operation, DateTimeOffset.UtcNow));
                   if (operation == blockedAt)
                   {
                       entered.Set();
                       release.Wait(TimeSpan.FromSeconds(10));
                   }
               }))
        {
            read = Task.Run(() => broker.ReadAsync(context, path, default).AsTask());
        }

        Assert.True(entered.Wait(TimeSpan.FromSeconds(10)));
        await WaitForExpiry(expiresAt);
        release.Set();

        var exception = await Record.ExceptionAsync(() => read);
        AssertFailClosed(exception);
        Assert.DoesNotContain(leafAccesses, access => access.At > expiresAt);
    }

    [Theory]
    [InlineData("write.contents")]
    [InlineData("write.written")]
    public async Task WriteDoesNotReplaceAfterGrantExpiresDuringLeafWrite(string blockedAt)
    {
        using var broker = new CapabilityStorageBroker(null, null, _roots);
        var path = Path.Combine(_root.FullName, "leaf-write.txt");
        await File.WriteAllBytesAsync(path, "original"u8.ToArray());
        var expiresAt = DateTimeOffset.UtcNow.AddSeconds(3);
        var context = Context("grant-expiry.write-leaf", _root.FullName, expiresAt: expiresAt);
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var leafAccesses = new ConcurrentQueue<(string Operation, DateTimeOffset At)>();

        Task write;
        using (CapabilityStorageRoots.UseLeafAccessForTests(operation =>
               {
                   leafAccesses.Enqueue((operation, DateTimeOffset.UtcNow));
                   if (operation == blockedAt)
                   {
                       entered.Set();
                       release.Wait(TimeSpan.FromSeconds(10));
                   }
               }))
        {
            write = Task.Run(() => broker.WriteAsync(context, path, "replacement"u8.ToArray(), default).AsTask());
        }

        Assert.True(entered.Wait(TimeSpan.FromSeconds(10)));
        await WaitForExpiry(expiresAt);
        release.Set();

        var exception = await Record.ExceptionAsync(() => write);
        AssertFailClosed(exception);
        Assert.Equal("original", await File.ReadAllTextAsync(path));
        Assert.DoesNotContain(leafAccesses, access => access.Operation == "write.replace");
        Assert.DoesNotContain(
            Directory.EnumerateFiles(_root.FullName),
            file => Path.GetFileName(file).StartsWith(CapabilityStoragePathResolver.TemporaryPrefix, StringComparison.Ordinal));
    }

    private static void AssertFailClosed(Exception? exception)
    {
        Assert.NotNull(exception);
        Assert.True(
            exception is CapabilityStorageException or OperationCanceledException,
            $"Expected storage denial or cancellation, got {exception.GetType().Name}.");
    }

    private static async Task WaitForExpiry(DateTimeOffset expiresAt)
    {
        var remaining = expiresAt - DateTimeOffset.UtcNow + TimeSpan.FromMilliseconds(100);
        if (remaining > TimeSpan.Zero)
        {
            await Task.Delay(remaining);
        }

        Assert.True(DateTimeOffset.UtcNow > expiresAt);
    }

    public void Dispose() => _root.Delete(recursive: true);
}
