using DotBoxD.Capabilities;
using DotBoxD.Hosting.Capabilities;
using DotBoxD.Hosting.Capabilities.Storage;
using Grant = DotBoxD.Capabilities.CapabilityGrant;

namespace DotBoxD.Kernels.Tests.Capabilities;

public sealed class CapabilityStorageScopeTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("broker-scope-");
    private readonly PluginIdentity _identity = new("storage", "1");
    private readonly CapabilityAuditBuffer _audit = new();
    private readonly CapabilityBroker _broker = new();

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task OverlappingGrantsShareTheOuterQuotaAndOnlyCommittedBytesAreAudited(bool nestedFirst)
    {
        var nested = _root.CreateSubdirectory("nested");
        var outerGrant = new Grant("file.write", Path.Combine(_root.FullName, "*"), ["write"]);
        var innerGrant = new Grant("file.write", nested.FullName + "/*", ["write"]);
        var policy = new CapabilityPolicy(_identity, 1, [new("file.write")],
            nestedFirst ? [innerGrant, outerGrant] : [outerGrant, innerGrant]);
        var context = new CapabilityBrokerContext(new CapabilitySession(_identity, 1), policy,
            new CapabilityResourceLimits(MaxStoredBytes: 4, MaxStoredFiles: 2), _audit);
        var first = Path.Combine(_root.FullName, "first");
        var second = Path.Combine(nested.FullName, "second");
        await _broker.WriteFileAsync(context, first, "abc"u8.ToArray());
        await Assert.ThrowsAsync<CapabilityStorageException>(() =>
            _broker.WriteFileAsync(context, second, "xy"u8.ToArray()).AsTask());
        Assert.False(File.Exists(second));
        Assert.Equal(0, Assert.Single(_audit.Snapshot(), entry => !entry.Allowed).BytesWritten);

        await _broker.WriteFileAsync(context, second, "x"u8.ToArray());
        await Assert.ThrowsAsync<CapabilityStorageException>(() =>
            _broker.WriteFileAsync(context, Path.Combine(nested.FullName, "third"), Array.Empty<byte>()).AsTask());
        var usage = _broker.GetUsage(_identity);
        Assert.Equal(4, usage.StoredBytes);
        Assert.Equal(2, usage.StoredFiles);
        Assert.Equal(usage.BytesWritten, _audit.Snapshot().Sum(entry => entry.BytesWritten));
    }

    [Fact]
    public void WindowsDirectoryLeaseHoldsEveryAncestorUntilTheOperationCompletes()
    {
        if (!OperatingSystem.IsWindows())
            return;

        var parent = _root.CreateSubdirectory("parent");
        var nested = parent.CreateSubdirectory("child");
        var moved = Path.Combine(_root.FullName, "moved");
        using (WindowsStorageDirectory.Pin(nested.FullName))
        {
            Assert.Throws<IOException>(() => Directory.Move(parent.FullName, moved));
            Assert.Throws<IOException>(() => Directory.Move(nested.FullName, moved));
        }

        Directory.Move(parent.FullName, moved);
        Assert.True(Directory.Exists(Path.Combine(moved, nested.Name)));
    }

    public void Dispose()
    {
        _broker.Dispose();
        _root.Delete(recursive: true);
    }
}
