using DotBoxD.Hosting.Capabilities;
using static DotBoxD.Kernels.Tests.Capabilities.StorageLinkTestSupport;

namespace DotBoxD.Kernels.Tests.Capabilities;

/// <summary>Direct (non-worker) broker callers get the same portable-segment rules as worker names.</summary>
public sealed class CapabilityStoragePathValidationTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("broker-names-");
    private readonly CapabilityStorageRootRegistry _roots = new();

    public static TheoryData<string> NonPortableNames => new()
    {
        "a.txt:stream",
        "a.txt::$DATA",
        "nested::$INDEX_ALLOCATION",
        "CON",
        "con.txt",
        "NUL",
        "COM1",
        "COM1.log",
        "LPT1",
        "CONIN$",
        "CONOUT$.txt",
        "trailing.",
        "trailing ",
        "nested/../escape.txt",
        "./dot.txt",
        "double//separator.txt",
        "~dotboxd-tmp-forged",
        "nested/~DOTBOXD-TMP-forged",
        "tab\there.txt"
    };

    [Theory]
    [MemberData(nameof(NonPortableNames))]
    public async Task NonPortableSegmentsBeneathTheGrantAreRejectedOnEveryPlatform(string name)
    {
        _root.CreateSubdirectory("nested");
        var before = Snapshot();
        using var broker = new CapabilityStorageBroker(null, null, _roots);
        var context = Context("names." + Guid.NewGuid().ToString("N"), _root.FullName);
        var path = _root.FullName + Path.DirectorySeparatorChar + name.Replace('/', Path.DirectorySeparatorChar);

        await Assert.ThrowsAsync<CapabilityStorageException>(() => broker.WriteAsync(context, path, "x"u8.ToArray(), default).AsTask());
        await Assert.ThrowsAsync<CapabilityStorageException>(() => broker.ReadAsync(context, path, default).AsTask());

        Assert.Equal(before, Snapshot());
    }

    [Fact]
    public async Task PortableNestedNamesStillWork()
    {
        _root.CreateSubdirectory("nested");
        using var broker = new CapabilityStorageBroker(null, null, _roots);
        var context = Context("names.ok", _root.FullName);
        var path = Path.Combine(_root.FullName, "nested", "state.v1.json");

        await broker.WriteAsync(context, path, "{}"u8.ToArray(), default);

        Assert.Equal("{}"u8.ToArray(), await broker.ReadAsync(context, path, default));
    }

    [Fact]
    public async Task UncAndDevicePathsAreRejected()
    {
        if (!OperatingSystem.IsWindows())
            return;

        using var broker = new CapabilityStorageBroker(null, null, _roots);
        var context = Context("names.device", _root.FullName);
        foreach (var path in new[] { @"\\?\" + Path.Combine(_root.FullName, "a.txt"), @"\\.\" + Path.Combine(_root.FullName, "a.txt") })
        {
            await Assert.ThrowsAsync<CapabilityStorageException>(() => broker.WriteAsync(context, path, "x"u8.ToArray(), default).AsTask());
        }

        Assert.Empty(Snapshot());
    }

    private string[] Snapshot()
        => Directory.EnumerateFileSystemEntries(_root.FullName, "*", SearchOption.AllDirectories)
            .Where(path => !Directory.Exists(path)).Order(StringComparer.Ordinal).ToArray();

    public void Dispose() => _root.Delete(recursive: true);
}
