using DotBoxD.Capabilities;
using SharedCapabilityGrant = DotBoxD.Capabilities.CapabilityGrant;
using SharedCapabilityPolicy = DotBoxD.Capabilities.CapabilityPolicy;
using SharedCapabilityRequest = DotBoxD.Capabilities.CapabilityRequest;

namespace DotBoxD.Kernels.Tests.Capabilities;

public sealed class CapabilityBrokerTests
{
    [Fact]
    public async Task StorageBrokerEnforcesGrantAndUsesAtomicWrite()
    {
        var root = Path.Combine(Path.GetTempPath(), "dotboxd-broker-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var identity = new PluginIdentity("storage.plugin", "1.0.0");
            var policy = new SharedCapabilityPolicy(
                identity,
                1,
                new[] { new SharedCapabilityRequest("file.read"), new SharedCapabilityRequest("file.write") },
                new[]
                {
                    new SharedCapabilityGrant("file.read", root + "/*", new[] { "read" }),
                    new SharedCapabilityGrant("file.write", root + "/*", new[] { "write" }),
                });
            var context = new CapabilityBrokerContext(
                new CapabilitySession(identity, 1),
                policy,
                new CapabilityResourceLimits(MaxBytesRead: 128, MaxBytesWritten: 128));
            using var broker = new CapabilityBroker();
            var path = Path.Combine(root, "state.bin");

            await broker.WriteFileAsync(context, path, new byte[] { 1, 2, 3 });
            var bytes = await broker.ReadFileAsync(context, path);

            Assert.Equal(new byte[] { 1, 2, 3 }, bytes);
            await Assert.ThrowsAnyAsync<Exception>(() => broker.ReadFileAsync(context, Path.Combine(root, "..", "outside.bin")).AsTask());
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task HttpBrokerRejectsNonHttpsAndUnauthorizedCapability()
    {
        var identity = new PluginIdentity("network.plugin", "1.0.0");
        var policy = new SharedCapabilityPolicy(
            identity,
            1,
            new[] { new SharedCapabilityRequest("file.read") },
            Array.Empty<SharedCapabilityGrant>());
        var context = new CapabilityBrokerContext(new CapabilitySession(identity, 1), policy, new CapabilityResourceLimits());
        using var broker = new CapabilityBroker();

        await Assert.ThrowsAnyAsync<Exception>(() => broker.GetHttpAsync(context, new Uri("http://example.com"), CancellationToken.None).AsTask());
    }

    [Fact]
    public async Task HttpBrokerRequiresExplicitOptInForIpLiteralsAndPrivateNetworks()
    {
        var identity = new PluginIdentity("network-opt-in.plugin", "1.0.0");
        var policy = new SharedCapabilityPolicy(
            identity,
            1,
            new[]
            {
                new SharedCapabilityRequest("net.http.get"),
                new SharedCapabilityRequest("net.http.get.ipLiteral"),
                new SharedCapabilityRequest("net.http.get.privateNetwork"),
            },
            new[]
            {
                new SharedCapabilityGrant("net.http.get", "127.0.0.1", new[] { "get" }),
                new SharedCapabilityGrant("net.http.get.ipLiteral", "127.0.0.1", new[] { "get" }),
                new SharedCapabilityGrant("net.http.get.privateNetwork", "127.0.0.1", new[] { "get" }),
            });
        var context = new CapabilityBrokerContext(new CapabilitySession(identity, 1), policy, new CapabilityResourceLimits());
        using var invoker = new SafeInMemoryHttpMessageInvoker("brokered");
        using var broker = new CapabilityBroker(invoker);

        var response = await broker.GetHttpAsync(context, new Uri("https://127.0.0.1/resource"));

        Assert.Equal("brokered", System.Text.Encoding.UTF8.GetString(response.Body));
    }

    [Fact]
    public async Task HttpAuthorityGrantsFollowDnsCaseRules()
    {
        var identity = new PluginIdentity("network-case.plugin", "1.0.0");
        var authority = "LOCALHOST";
        var policy = new SharedCapabilityPolicy(
            identity,
            1,
            new[]
            {
                new SharedCapabilityRequest("net.http.get"),
                new SharedCapabilityRequest("net.http.get.ipLiteral"),
                new SharedCapabilityRequest("net.http.get.privateNetwork"),
            },
            new[]
            {
                new SharedCapabilityGrant("net.http.get", authority, new[] { "get" }),
                new SharedCapabilityGrant("net.http.get.ipLiteral", authority, new[] { "get" }),
                new SharedCapabilityGrant("net.http.get.privateNetwork", authority, new[] { "get" }),
            });
        var context = new CapabilityBrokerContext(new CapabilitySession(identity, 1), policy, new CapabilityResourceLimits());
        using var invoker = new SafeInMemoryHttpMessageInvoker("brokered");
        using var broker = new CapabilityBroker(invoker);

        var response = await broker.GetHttpAsync(context, new Uri("https://localhost/resource"));

        Assert.Equal("brokered", System.Text.Encoding.UTF8.GetString(response.Body));
    }

    [Fact]
    public async Task BrokeredHttpIsCancelledWhenTheHostRevokesTheSession()
    {
        var store = new CapabilityPolicyStore();
        var identity = new PluginIdentity("revoked-network.plugin", "1.0.0");
        store.Publish(
            identity,
            new[]
            {
                new SharedCapabilityRequest("net.http.get"),
                new SharedCapabilityRequest("net.http.get.ipLiteral"),
                new SharedCapabilityRequest("net.http.get.privateNetwork"),
            },
            new[]
            {
                new SharedCapabilityGrant("net.http.get", "127.0.0.1", new[] { "get" }),
                new SharedCapabilityGrant("net.http.get.ipLiteral", "127.0.0.1", new[] { "get" }),
                new SharedCapabilityGrant("net.http.get.privateNetwork", "127.0.0.1", new[] { "get" }),
            });
        using var lease = store.OpenSession(identity);
        var context = new CapabilityBrokerContext(lease.Session, store.TryGet(identity.Id, out var policy) ? policy : throw new InvalidOperationException(), new CapabilityResourceLimits());
        using var invoker = new SafeInMemoryHttpMessageInvoker("delayed", responseDelay: TimeSpan.FromSeconds(5));
        using var broker = new CapabilityBroker(invoker);

        var pending = broker.GetHttpAsync(context, new Uri("https://127.0.0.1/resource")).AsTask();
        await Task.Delay(50);
        Assert.True(store.Revoke(identity.Id));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await pending);
    }

    [Fact]
    public async Task StorageBrokerEnforcesPrivateRootByteAndFileQuotas()
    {
        var root = Path.Combine(Path.GetTempPath(), "dotboxd-quota-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var identity = new PluginIdentity("quota.plugin", "1.0.0");
            var policy = new SharedCapabilityPolicy(
                identity,
                1,
                new[] { new SharedCapabilityRequest("file.write") },
                new[] { new SharedCapabilityGrant("file.write", root + "/*", new[] { "write" }) });
            var context = new CapabilityBrokerContext(
                new CapabilitySession(identity, 1),
                policy,
                new CapabilityResourceLimits(MaxBytesWritten: 16, MaxStoredBytes: 3, MaxStoredFiles: 1));
            using var broker = new CapabilityBroker();

            await broker.WriteFileAsync(context, Path.Combine(root, "one.txt"), new byte[] { 1, 2, 3 });
            await Assert.ThrowsAnyAsync<Exception>(() => broker.WriteFileAsync(
                context,
                Path.Combine(root, "two.txt"),
                new byte[] { 4 }).AsTask());
            await Assert.ThrowsAnyAsync<Exception>(() => broker.WriteFileAsync(
                context,
                Path.Combine(root, "one.txt"),
                new byte[] { 1, 2, 3, 4 }).AsTask());
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task StorageRootGrantCoversNestedFilesWithoutAllowingSiblingPaths()
    {
        var root = Path.Combine(Path.GetTempPath(), "dotboxd-nested-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "nested"));
        try
        {
            var identity = new PluginIdentity("nested.plugin", "1.0.0");
            var policy = new SharedCapabilityPolicy(
                identity,
                1,
                new[] { new SharedCapabilityRequest("file.write") },
                new[] { new SharedCapabilityGrant("file.write", root + "/*", new[] { "write" }) });
            var context = new CapabilityBrokerContext(
                new CapabilitySession(identity, 1),
                policy,
                new CapabilityResourceLimits(MaxBytesWritten: 16, MaxStoredFiles: 1));
            using var broker = new CapabilityBroker();

            var nestedPath = Path.Combine(root, "nested", "state.txt");
            await broker.WriteFileAsync(context, nestedPath, "ok"u8.ToArray());
            Assert.Equal("ok"u8.ToArray(), await File.ReadAllBytesAsync(nestedPath));
            await Assert.ThrowsAnyAsync<Exception>(() => broker.WriteFileAsync(
                context,
                Path.Combine(root, "nested", "second.txt"),
                "no"u8.ToArray()).AsTask());

            await Assert.ThrowsAnyAsync<Exception>(() => broker.WriteFileAsync(
                context,
                Path.Combine(Path.GetDirectoryName(root)!, "sibling.txt"),
                "no"u8.ToArray()).AsTask());
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task StorageQuotaIsSharedAcrossConcurrentNestedWriters()
    {
        var root = Path.Combine(Path.GetTempPath(), "dotboxd-quota-race-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "one"));
        Directory.CreateDirectory(Path.Combine(root, "two"));
        try
        {
            var identity = new PluginIdentity("quota-race.plugin", "1.0.0");
            var policy = new SharedCapabilityPolicy(
                identity,
                1,
                new[] { new SharedCapabilityRequest("file.write") },
                new[] { new SharedCapabilityGrant("file.write", root + "/*", new[] { "write" }) });
            var limits = new CapabilityResourceLimits(MaxBytesWritten: 16, MaxStoredBytes: 3, MaxStoredFiles: 2);
            var context = new CapabilityBrokerContext(new CapabilitySession(identity, 1), policy, limits);
            using var first = new CapabilityBroker();
            using var second = new CapabilityBroker();

            var writes = await Task.WhenAll(
                TryWriteAsync(first, context, Path.Combine(root, "one", "state.bin")),
                TryWriteAsync(second, context, Path.Combine(root, "two", "state.bin")));

            Assert.Single(writes, succeeded => succeeded);
            Assert.Equal(3, Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
                .Select(path => new FileInfo(path).Length)
                .Sum());
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }

        static async Task<bool> TryWriteAsync(CapabilityBroker broker, CapabilityBrokerContext context, string path)
        {
            try
            {
                await broker.WriteFileAsync(context, path, new byte[] { 1, 2, 3 });
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }
    }

    [Fact]
    public async Task StorageGrantFollowsWindowsFilesystemCaseRules()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var root = Path.Combine(Path.GetTempPath(), "dotboxd-case-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var identity = new PluginIdentity("case.plugin", "1.0.0");
            var policy = new SharedCapabilityPolicy(
                identity,
                1,
                new[] { new SharedCapabilityRequest("file.write") },
                new[] { new SharedCapabilityGrant("file.write", root.ToUpperInvariant() + "/*", new[] { "write" }) });
            var context = new CapabilityBrokerContext(
                new CapabilitySession(identity, 1),
                policy,
                new CapabilityResourceLimits(MaxBytesWritten: 16));
            using var broker = new CapabilityBroker();

            await broker.WriteFileAsync(
                context,
                Path.Combine(root.ToLowerInvariant(), "state.bin"),
                new byte[] { 1, 2, 3 });

            Assert.Equal(new byte[] { 1, 2, 3 }, await File.ReadAllBytesAsync(Path.Combine(root, "state.bin")));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
