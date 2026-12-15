using DotBoxD.Capabilities;
using DotBoxD.Hosting.Capabilities;
using static DotBoxD.Kernels.Tests.Capabilities.StorageLinkTestSupport;

namespace DotBoxD.Kernels.Tests.Capabilities;

/// <summary>
/// Regression tests for directories that become links after the broker pinned them, and for links
/// planted inside a private root. The broker must never read or write through such a link.
/// </summary>
public sealed class StorageLinkRaceTests : IDisposable
{
    private readonly DirectoryInfo _container = Directory.CreateTempSubdirectory("broker-link-");
    private readonly CapabilityStorageRootRegistry _roots = new();
    private readonly string _store;
    private readonly string _secret;

    public StorageLinkRaceTests()
    {
        _store = _container.CreateSubdirectory("store").FullName;
        _secret = _container.CreateSubdirectory("secret").FullName;
        File.WriteAllText(Path.Combine(_secret, "s.txt"), "SECRET");
    }

    [Fact]
    public async Task ReadDoesNotFollowADirectoryConvertedToALinkAfterPinning()
    {
        if (!OperatingSystem.IsWindows() && !OperatingSystem.IsLinux())
            return;

        var sub = Directory.CreateDirectory(Path.Combine(_store, "sub")).FullName;
        using var broker = new CapabilityStorageBroker(null, null, _roots);
        var context = Context("race.read", _store);
        using var swap = CapabilityStorageRoots.UseBeforeLeafAccessForTests(directory =>
        {
            if (string.Equals(directory, sub, StringComparison.OrdinalIgnoreCase))
                ReplaceWithLink(sub, _secret);
        });

        var exception = await Record.ExceptionAsync(() => broker.ReadAsync(context, Path.Combine(sub, "s.txt"), default).AsTask());

        Assert.NotNull(exception);
        Assert.True(new DirectoryInfo(sub).LinkTarget is not null || File.GetAttributes(sub).HasFlag(FileAttributes.ReparsePoint));
        Assert.Equal(0, broker.GetUsage(context.Session.Identity).BytesRead);
    }

    [Fact]
    public async Task WriteDoesNotFollowADirectoryConvertedToALinkAfterPinning()
    {
        if (!OperatingSystem.IsWindows() && !OperatingSystem.IsLinux())
            return;

        var sub = Directory.CreateDirectory(Path.Combine(_store, "sub")).FullName;
        using var broker = new CapabilityStorageBroker(null, null, _roots);
        var context = Context("race.write", _store);
        using var swap = CapabilityStorageRoots.UseBeforeLeafAccessForTests(directory =>
        {
            if (string.Equals(directory, sub, StringComparison.OrdinalIgnoreCase))
                ReplaceWithLink(sub, _secret);
        });

        await Assert.ThrowsAnyAsync<Exception>(() =>
            broker.WriteAsync(context, Path.Combine(sub, "s.txt"), "PWNED"u8.ToArray(), default).AsTask());

        Assert.Equal("SECRET", await File.ReadAllTextAsync(Path.Combine(_secret, "s.txt")));
        Assert.Equal(["s.txt"], Directory.GetFiles(_secret).Select(Path.GetFileName));
    }

    [Fact]
    public async Task PlantedLinksAreNotTraversedCountedAsEmptyEntriesAndCannotBeUsed()
    {
        if (!OperatingSystem.IsWindows() && !OperatingSystem.IsLinux())
            return;

        File.WriteAllBytes(Path.Combine(_secret, "large.bin"), new byte[4096]);
        var link = Path.Combine(_store, "link");
        CreateDirectoryLink(link, _secret);
        if (OperatingSystem.IsLinux())
            File.CreateSymbolicLink(Path.Combine(_store, "file-link"), Path.Combine(_secret, "s.txt"));

        using var broker = new CapabilityStorageBroker(null, null, _roots);
        var context = Context("planted", _store, new CapabilityResourceLimits(MaxStoredBytes: 64, MaxStoredFiles: 4));

        // The link's target is neither traversed nor counted, so the planted link cannot exhaust the quota.
        await broker.WriteAsync(context, Path.Combine(_store, "ok.txt"), "ok"u8.ToArray(), default);
        Assert.Equal("ok", await File.ReadAllTextAsync(Path.Combine(_store, "ok.txt")));
        Assert.Equal(2, broker.GetUsage(context.Session.Identity).StoredBytes);

        await Assert.ThrowsAnyAsync<Exception>(() => broker.ReadAsync(context, Path.Combine(link, "s.txt"), default).AsTask());
        await Assert.ThrowsAnyAsync<Exception>(() =>
            broker.WriteAsync(context, Path.Combine(link, "new.txt"), "x"u8.ToArray(), default).AsTask());
        if (OperatingSystem.IsLinux())
        {
            var fileLink = Path.Combine(_store, "file-link");
            await Assert.ThrowsAsync<CapabilityStorageException>(() => broker.ReadAsync(context, fileLink, default).AsTask());
            await Assert.ThrowsAsync<CapabilityStorageException>(() =>
                broker.WriteAsync(context, fileLink, "x"u8.ToArray(), default).AsTask());
        }

        Assert.Equal(["large.bin", "s.txt"], Directory.GetFiles(_secret).Select(Path.GetFileName).Order());
        Assert.Equal("SECRET", await File.ReadAllTextAsync(Path.Combine(_secret, "s.txt")));
    }

    [Fact]
    public async Task RootThatIsALinkIsRejected()
    {
        if (!OperatingSystem.IsWindows() && !OperatingSystem.IsLinux())
            return;

        var linkedRoot = Path.Combine(_container.FullName, "linked-root");
        CreateDirectoryLink(linkedRoot, _secret);
        using var broker = new CapabilityStorageBroker(null, null, _roots);
        var context = Context("linked-root", linkedRoot);

        await Assert.ThrowsAsync<CapabilityStorageException>(() => broker.ReadAsync(context, Path.Combine(linkedRoot, "s.txt"), default).AsTask());
        await Assert.ThrowsAsync<CapabilityStorageException>(() =>
            broker.WriteAsync(context, Path.Combine(linkedRoot, "x.txt"), "x"u8.ToArray(), default).AsTask());
        Assert.Throws<ArgumentException>(() => _roots.Register("linked-root", linkedRoot));
        Assert.False(File.Exists(Path.Combine(_secret, "x.txt")));
    }

    [Fact]
    public async Task HardLinkedFilesAreRejectedAndCountedAtFullSize()
    {
        if (!OperatingSystem.IsWindows() && !OperatingSystem.IsLinux())
            return;

        var linked = Path.Combine(_store, "linked.txt");
        CreateHardLink(linked, Path.Combine(_secret, "s.txt"));
        using var broker = new CapabilityStorageBroker(null, null, _roots);
        var context = Context("hard-link", _store);

        await Assert.ThrowsAsync<CapabilityStorageException>(() => broker.ReadAsync(context, linked, default).AsTask());
        await Assert.ThrowsAsync<CapabilityStorageException>(() =>
            broker.WriteAsync(context, linked, "PWNED"u8.ToArray(), default).AsTask());
        await broker.WriteAsync(context, Path.Combine(_store, "ok.txt"), "ok"u8.ToArray(), default);

        Assert.Equal(8, broker.GetUsage(context.Session.Identity).StoredBytes);
        Assert.Equal("SECRET", await File.ReadAllTextAsync(Path.Combine(_secret, "s.txt")));
    }

    public void Dispose()
    {
        foreach (var directory in Directory.EnumerateDirectories(_container.FullName, "*", SearchOption.AllDirectories)
                     .Where(path => new DirectoryInfo(path).LinkTarget is not null ||
                                    File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))
                     .ToArray())
        {
            Directory.Delete(directory);
        }

        foreach (var file in Directory.EnumerateFiles(_container.FullName, "*", SearchOption.AllDirectories)
                     .Where(path => new FileInfo(path).LinkTarget is not null).ToArray())
        {
            File.Delete(file);
        }

        _container.Delete(recursive: true);
    }
}
