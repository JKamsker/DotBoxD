using DotBoxD.Capabilities;
using DotBoxD.Hosting.Capabilities;
using DotBoxD.Hosting.Capabilities.Storage;
using DotBoxD.Kernels.Runtime.PinnedFiles;
using Grant = DotBoxD.Capabilities.CapabilityGrant;
using Request = DotBoxD.Capabilities.CapabilityRequest;
using SharedPolicy = DotBoxD.Capabilities.CapabilityPolicy;

namespace DotBoxD.Kernels.Tests.Capabilities.Surprise;

public sealed class CapabilityStorageReconcileLockTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("broker-reconcile-lock-");
    private readonly CapabilityStorageRootRegistry _roots = new();

    [Fact]
    public async Task ReconcileRechecksTheGrantAfterWaitingForTheWriterLock()
    {
        var expiresAt = DateTimeOffset.UtcNow.AddSeconds(3);
        var context = Context("reconcile.recheck", new Grant("file.write", _root.FullName + "/*", ["write"], expiresAt));
        var temporary = await CreateTemporaryAsync(_root.FullName);
        using var broker = new CapabilityStorageBroker(null, null, _roots);

        Task reconcile;
        using (await StorageWriteLocks.AcquireAsync([_root.FullName], default))
        {
            reconcile = broker.ReconcileAsync(context).AsTask();
            Assert.False(reconcile.IsCompleted);
            await Task.Delay(expiresAt - DateTimeOffset.UtcNow + TimeSpan.FromMilliseconds(100));
        }

        await Assert.ThrowsAsync<CapabilityStorageException>(() => reconcile);
        Assert.True(File.Exists(temporary));
    }

    [Fact]
    public async Task ReconcileProcessesANestedRootWhenItsOuterGrantExpiresFirst()
    {
        var nested = _root.CreateSubdirectory("nested");
        var expiresAt = DateTimeOffset.UtcNow.AddSeconds(3);
        var context = Context("reconcile.nested",
            new Grant("file.write", _root.FullName + "/*", ["write"], expiresAt),
            new Grant("file.write", nested.FullName + "/*", ["write"]));
        var outerTemporary = await CreateTemporaryAsync(_root.FullName);
        var nestedTemporary = await CreateTemporaryAsync(nested.FullName);
        using var broker = new CapabilityStorageBroker(null, null, _roots);

        Task reconcile;
        using (await StorageWriteLocks.AcquireAsync([_root.FullName], default))
        {
            reconcile = broker.ReconcileAsync(context).AsTask();
            await Task.Delay(expiresAt - DateTimeOffset.UtcNow + TimeSpan.FromMilliseconds(100));
        }

        // The outer root was not cleaned, so the incomplete result is not reported as a success.
        await Assert.ThrowsAsync<CapabilityStorageException>(() => reconcile);
        Assert.True(File.Exists(outerTemporary));
        Assert.False(File.Exists(nestedTemporary));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task PoliciesThatShareADirectoryShareItsWriterLock(bool write)
    {
        var nested = _root.CreateSubdirectory("nested");
        var context = Context("reconcile.shared",
            new Grant("file.write", _root.FullName + "/*", ["write"], DateTimeOffset.UnixEpoch),
            new Grant("file.write", nested.FullName + "/*", ["write"]));
        using var broker = new CapabilityStorageBroker(null, null, _roots);

        Task operation;
        // A policy that never had the expired outer grant only locks the nested directory.
        using (await StorageWriteLocks.AcquireAsync([nested.FullName], default))
        {
            operation = write
                ? broker.WriteAsync(context, Path.Combine(nested.FullName, "file.txt"), "a"u8.ToArray(), default).AsTask()
                : broker.ReconcileAsync(context).AsTask();
            Assert.False(operation.IsCompleted);
        }

        await operation;
    }

    [Fact]
    public async Task ReconcileLocksANestedDirectoryThatIsCreatedWhileItWaits()
    {
        var nested = Path.Combine(_root.FullName, "nested");
        var context = Context("reconcile.created",
            new Grant("file.write", _root.FullName + "/*", ["write"]),
            new Grant("file.write", nested + "/*", ["write"]));
        using var broker = new CapabilityStorageBroker(null, null, _roots);

        Task<CapabilityStorageReconcileResult> reconcile;
        using (await StorageWriteLocks.AcquireAsync([nested], default))
        {
            using (await StorageWriteLocks.AcquireAsync([_root.FullName], default))
            {
                reconcile = broker.ReconcileAsync(context).AsTask();
                Directory.CreateDirectory(nested);
                await CreateTemporaryAsync(nested);
            }

            await Task.WhenAny(reconcile, Task.Delay(200));
            Assert.False(reconcile.IsCompleted);
        }

        Assert.Equal(1, (await reconcile).RemovedTemporaryFiles);
    }

    [Fact]
    public async Task ReconcileWaitsForAWriterThatOnlyHasTheNestedGrant()
    {
        var nested = _root.CreateSubdirectory("nested");
        StorageLinkTestSupport.CreateDirectoryLink(Path.Combine(_root.FullName, "link"), nested.FullName);
        var context = Context("reconcile.below",
            new Grant("file.write", _root.FullName + "/*", ["write"]),
            new Grant("file.write", nested.FullName + "/*", ["write"]),
            new Grant("file.write", _root.FullName + "/link/*", ["write"]),
            new Grant("file.write", _root.FullName + "/missing/*", ["write"]));
        var temporary = await CreateTemporaryAsync(nested.FullName);
        using var broker = new CapabilityStorageBroker(null, null, _roots);

        Task<CapabilityStorageReconcileResult> reconcile;
        using (await StorageWriteLocks.AcquireAsync([nested.FullName], default))
        {
            reconcile = broker.ReconcileAsync(context).AsTask();
            Assert.False(reconcile.IsCompleted);
            Assert.True(File.Exists(temporary));
        }

        Assert.Equal(1, (await reconcile).RemovedTemporaryFiles);
    }

    [Fact]
    public async Task ReconcileAuthorizesEveryDeletion()
    {
        await CreateTemporaryAsync(_root.FullName);
        await File.WriteAllBytesAsync(
            Path.Combine(_root.FullName, CapabilityStoragePathResolver.TemporaryPrefix + "crash2"), [1]);
        using var scope = PinnedDirectory.Pin(_root.FullName);
        var authorized = 0;

        Assert.Throws<CapabilityStorageException>(() => CapabilityStorageQuota.Measure(scope, int.MaxValue, default,
            () => _ = authorized++ == 0 ? 0 : throw CapabilityStorageRoots.NotAuthorized()));

        Assert.Single(_root.GetFiles());
    }

    [Fact]
    public async Task AFileThatIsAlsoGrantedAsADirectoryUsesItsContainingDirectory()
    {
        var file = Path.Combine(_root.FullName, "item");
        var context = Context("reconcile.file", new Grant("file.write", file, ["write"]),
            new Grant("file.write", file + "/*", ["write"]));
        using var broker = new CapabilityStorageBroker(null, null, _roots);

        await broker.WriteAsync(context, file, "a"u8.ToArray(), default);
        await broker.WriteAsync(context, file, "b"u8.ToArray(), default);

        Assert.Equal("b", await File.ReadAllTextAsync(file));
    }

    [Fact]
    public async Task WriterLocksAreForgottenWhenTheyAreReleased()
    {
        using var cancellation = new CancellationTokenSource();
        Task<StorageWriteLocks.Lease> waiting;
        using (await StorageWriteLocks.AcquireAsync([_root.FullName], default))
        {
            waiting = StorageWriteLocks.AcquireAsync([_root.FullName], cancellation.Token).AsTask();
            await cancellation.CancelAsync();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting);
            Assert.True(StorageWriteLocks.IsTracked(_root.FullName));
        }

        Assert.False(StorageWriteLocks.IsTracked(_root.FullName));
    }

    [Theory]
    [InlineData("read.open")]
    [InlineData("read.completed")]
    [InlineData("write.contents")]
    [InlineData("write.written")]
    public async Task RevocationDuringLeafAccessIsAuditedAsRevoked(string revokedAt)
    {
        var identity = new PluginIdentity("reconcile.revoked", "1");
        var file = Path.Combine(_root.FullName, "file.txt");
        await File.WriteAllTextAsync(file, "a");
        using var store = new CapabilityPolicyStore();
        var policy = store.Publish(identity, [new Request("file.read"), new Request("file.write")],
            [new Grant("file.read", _root.FullName + "/*", ["read"]), new Grant("file.write", _root.FullName + "/*", ["write"])]);
        using var lease = store.OpenSession(identity);
        var context = new CapabilityBrokerContext(lease.Session, policy, new CapabilityResourceLimits());
        var audit = new CapabilityAuditBuffer();
        using var broker = new CapabilityStorageBroker(audit, null, _roots);
        using var hook = CapabilityStorageRoots.UseLeafAccessForTests(
            operation => _ = operation == revokedAt && store.Revoke(identity.Id));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => revokedAt.StartsWith("read", StringComparison.Ordinal)
            ? broker.ReadAsync(context, file, default).AsTask()
            : broker.WriteAsync(context, file, "b"u8.ToArray(), default).AsTask());

        Assert.Equal("revoked", Assert.Single(audit.Snapshot()).Reason);
        Assert.Equal("a", await File.ReadAllTextAsync(file));
    }

    [Fact]
    public async Task ReconcileLeavesNoNestedClaimBehind()
    {
        var nested = _root.CreateSubdirectory("nested");
        var context = Context("reconcile.claims",
            new Grant("file.write", _root.FullName + "/*", ["write"]),
            new Grant("file.write", nested.FullName + "/*", ["write"]));
        using var broker = new CapabilityStorageBroker(null, null, _roots);

        await broker.ReconcileAsync(context);

        Assert.Equal([_root.FullName], _roots.GetRoots("reconcile.claims"));
    }

    [Fact]
    public async Task ReconcileDeniesAStaleSessionWithoutExistingRoots()
    {
        var current = Context("reconcile.stale", new Grant("file.write", Path.Combine(_root.FullName, "missing") + "/*", ["write"]));
        var stale = new CapabilityBrokerContext(new CapabilitySession(current.Session.Identity, 2), current.Policy,
            new CapabilityResourceLimits());
        var audit = new CapabilityAuditBuffer();
        using var broker = new CapabilityStorageBroker(audit, null, _roots);

        await Assert.ThrowsAsync<CapabilityStorageException>(() => broker.ReconcileAsync(stale).AsTask());

        Assert.False(Assert.Single(audit.Snapshot()).Allowed);
    }

    [Fact]
    public void VolumeRootsAndRelativeDirectoriesAreNotWritableRoots()
    {
        var volume = Path.GetPathRoot(_root.FullName)!;
        var context = Context("reconcile.volume",
            new Grant("file.write", volume + "*", ["write"], DateTimeOffset.UnixEpoch),
            new Grant("file.write", "relative/*", ["write"]),
            new Grant("file.write", _root.FullName + "/*", ["write"]));

        Assert.Equal([_root.FullName], StorageWriteGrants.Directories(context.Policy));
    }

    private static async Task<string> CreateTemporaryAsync(string directory)
    {
        var path = Path.Combine(directory, CapabilityStoragePathResolver.TemporaryPrefix + "crash");
        await File.WriteAllBytesAsync(path, [1]);
        return path;
    }

    private static CapabilityBrokerContext Context(string pluginId, params Grant[] grants)
    {
        var identity = new PluginIdentity(pluginId, "1");
        var policy = new SharedPolicy(identity, 1, [new Request("file.write")], grants);
        return new CapabilityBrokerContext(new CapabilitySession(identity, 1), policy, new CapabilityResourceLimits());
    }

    public void Dispose()
    {
        // On Windows a recursive delete fails on the junction, so the link goes first.
        var link = Path.Combine(_root.FullName, "link");
        if (Directory.Exists(link))
        {
            Directory.Delete(link);
        }

        _root.Delete(recursive: true);
    }
}
