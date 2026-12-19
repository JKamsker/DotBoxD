using DotBoxD.Capabilities;
using DotBoxD.Hosting.Capabilities;
using SharedCapabilityGrant = DotBoxD.Capabilities.CapabilityGrant;
using SharedCapabilityRequest = DotBoxD.Capabilities.CapabilityRequest;

namespace DotBoxD.Kernels.Tests.Capabilities;

public sealed class CapabilityStorageReconcileWildcardTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("broker-reconcile-wildcard-");

    [Fact]
    public async Task ReconcileIncludesWildcardFileGrantRoots()
    {
        var identity = new PluginIdentity("reconcile-wildcard", "1");
        var policy = new CapabilityPolicy(
            identity,
            1,
            [new SharedCapabilityRequest("file.write")],
            [new SharedCapabilityGrant("file.*", _root.FullName + "/*", ["write"])]);
        var context = new CapabilityBrokerContext(
            new CapabilitySession(identity, 1),
            policy,
            new CapabilityResourceLimits());
        var temporary = Path.Combine(_root.FullName, CapabilityStoragePathResolver.TemporaryPrefix + "crash");
        await File.WriteAllBytesAsync(temporary, [1, 2, 3]);

        using var broker = new CapabilityStorageBroker(null, null, new CapabilityStorageRootRegistry());
        var result = await broker.ReconcileAsync(context);

        Assert.Equal(new CapabilityStorageReconcileResult(1, 0, 0), result);
        Assert.False(File.Exists(temporary));
    }

    [Fact]
    public async Task WildcardFileGrantUsesTheGrantedRootForQuota()
    {
        var identity = new PluginIdentity("quota-wildcard", "1");
        var policy = new CapabilityPolicy(
            identity,
            1,
            [new SharedCapabilityRequest("file.write")],
            [new SharedCapabilityGrant("file.*", _root.FullName + "/*", ["write"])]);
        var context = new CapabilityBrokerContext(
            new CapabilitySession(identity, 1),
            policy,
            new CapabilityResourceLimits(MaxStoredFiles: 1));
        var firstDirectory = Directory.CreateDirectory(Path.Combine(_root.FullName, "one"));
        var secondDirectory = Directory.CreateDirectory(Path.Combine(_root.FullName, "two"));

        using var broker = new CapabilityStorageBroker(null, null, new CapabilityStorageRootRegistry());
        await broker.WriteAsync(context, Path.Combine(firstDirectory.FullName, "first.txt"), "a"u8.ToArray(), default);

        await Assert.ThrowsAsync<CapabilityStorageException>(() =>
            broker.WriteAsync(context, Path.Combine(secondDirectory.FullName, "second.txt"), "b"u8.ToArray(), default).AsTask());
    }

    [Fact]
    public void ExpiredWildcardGrantStillDefinesTheQuotaScope()
    {
        var identity = new PluginIdentity("quota-expired-wildcard", "1");
        var nested = Directory.CreateDirectory(Path.Combine(_root.FullName, "nested"));
        var policy = new CapabilityPolicy(
            identity,
            1,
            [new SharedCapabilityRequest("file.write")],
            [
                new SharedCapabilityGrant("file.*", _root.FullName + "/*", ["write"], DateTimeOffset.UnixEpoch),
                new SharedCapabilityGrant("file.write", nested.FullName + "/*", ["write"])
            ]);
        var context = new CapabilityBrokerContext(new CapabilitySession(identity, 1), policy, new CapabilityResourceLimits());
        var path = new CapabilityStoragePath(
            Path.Combine(nested.FullName, "file.txt"), nested.FullName, "file.txt", nested.FullName, IsDirectoryGrant: true);

        var (scope, isDirectoryGrant) = CapabilityStorageQuota.GetQuotaScope(context, path);

        Assert.Equal(Path.TrimEndingDirectorySeparator(_root.FullName), scope);
        Assert.True(isDirectoryGrant);
    }

    [Fact]
    public void ReconcileExcludesExpiredWildcardGrantRoots()
    {
        var identity = new PluginIdentity("reconcile-expired-wildcard", "1");
        var nested = Directory.CreateDirectory(Path.Combine(_root.FullName, "nested"));
        var policy = new CapabilityPolicy(
            identity,
            1,
            [new SharedCapabilityRequest("file.write")],
            [
                new SharedCapabilityGrant("file.*", _root.FullName + "/*", ["write"], DateTimeOffset.UnixEpoch),
                new SharedCapabilityGrant("file.write", nested.FullName + "/*", ["write"])
            ]);

        var roots = CapabilityStorageRoots.GetWritableRoots(policy);

        Assert.Equal([Path.TrimEndingDirectorySeparator(nested.FullName)], roots);
    }

    [Fact]
    public async Task ExpiredParentTemporaryDoesNotConsumeActiveNestedQuota()
    {
        var identity = new PluginIdentity("quota-expired-parent", "1");
        var nested = Directory.CreateDirectory(Path.Combine(_root.FullName, "nested"));
        var policy = new CapabilityPolicy(
            identity,
            1,
            [new SharedCapabilityRequest("file.write")],
            [
                new SharedCapabilityGrant("file.*", _root.FullName + "/*", ["write"], DateTimeOffset.UnixEpoch),
                new SharedCapabilityGrant("file.write", nested.FullName + "/*", ["write"])
            ]);
        var context = new CapabilityBrokerContext(
            new CapabilitySession(identity, 1),
            policy,
            new CapabilityResourceLimits(MaxStoredFiles: 1));
        await File.WriteAllBytesAsync(Path.Combine(_root.FullName, CapabilityStoragePathResolver.TemporaryPrefix + "crash"), [1]);

        using var broker = new CapabilityStorageBroker(null, null, new CapabilityStorageRootRegistry());
        await broker.WriteAsync(context, Path.Combine(nested.FullName, "file.txt"), "a"u8.ToArray(), default);

        Assert.True(File.Exists(Path.Combine(_root.FullName, CapabilityStoragePathResolver.TemporaryPrefix + "crash")));
    }

    [Fact]
    public void ReconciliationUsesExpiredParentForItsStableLock()
    {
        var identity = new PluginIdentity("reconcile-lock", "1");
        var nested = Directory.CreateDirectory(Path.Combine(_root.FullName, "nested"));
        var policy = new CapabilityPolicy(
            identity,
            1,
            [new SharedCapabilityRequest("file.write")],
            [
                new SharedCapabilityGrant("file.*", _root.FullName + "/*", ["write"], DateTimeOffset.UnixEpoch),
                new SharedCapabilityGrant("file.write", nested.FullName + "/*", ["write"])
            ]);

        var lockScope = CapabilityStorageQuota.GetReconciliationLockScope(policy, nested.FullName);

        Assert.Equal(Path.TrimEndingDirectorySeparator(_root.FullName), lockScope);
    }

    public void Dispose() => _root.Delete(recursive: true);
}
