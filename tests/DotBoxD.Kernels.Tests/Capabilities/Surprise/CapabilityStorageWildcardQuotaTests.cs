using DotBoxD.Capabilities;
using DotBoxD.Hosting.Capabilities;
using Grant = DotBoxD.Capabilities.CapabilityGrant;

namespace DotBoxD.Kernels.Tests.Capabilities;

public sealed class CapabilityStorageWildcardQuotaTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("broker-wildcard-quota-");

    [Fact]
    public async Task WildcardWriteGrantSharesQuotaAcrossNestedDirectories()
    {
        var nested = _root.CreateSubdirectory("nested");
        var identity = new PluginIdentity("wildcard-quota", "1");
        var policy = new CapabilityPolicy(
            identity,
            1,
            [new("file.write")],
            [new Grant("file.*", Path.Combine(_root.FullName, "*"), ["write"])]);
        var context = new CapabilityBrokerContext(
            new CapabilitySession(identity, 1),
            policy,
            new CapabilityResourceLimits(MaxStoredBytes: 3, MaxStoredFiles: 1));
        using var broker = new CapabilityStorageBroker(null, null, new CapabilityStorageRootRegistry());

        await broker.WriteAsync(context, Path.Combine(_root.FullName, "one.txt"), "one"u8.ToArray(), default);

        await Assert.ThrowsAsync<CapabilityStorageException>(() =>
            broker.WriteAsync(context, Path.Combine(nested.FullName, "two.txt"), "two"u8.ToArray(), default).AsTask());
    }

    public void Dispose() => _root.Delete(recursive: true);
}
