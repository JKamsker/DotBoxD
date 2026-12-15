using DotBoxD.Kernels.Policies;
using DotBoxD.Kernels.Runtime.Bindings.FileSystem;
using DotBoxD.Kernels.Sandbox;
using DotBoxD.Kernels.Serialization.Json.Hosting;
using DotBoxD.Kernels.Tests._TestSupport;
using DotBoxD.Kernels.Tests.Interpreter;
using static DotBoxD.Kernels.Tests.Capabilities.StorageLinkTestSupport;

namespace DotBoxD.Kernels.Tests.Runtime.File;

/// <summary>
/// IR file bindings must not follow a directory that is swapped for a link between the path checks and
/// the open, and must reject files with several hard links. Mirrors the storage broker's link tests.
/// </summary>
public sealed class SafeFileLinkRaceTests : IDisposable
{
    private readonly DirectoryInfo _container = Directory.CreateTempSubdirectory("ir-link-");
    private readonly string _store;
    private readonly string _secret;

    public SafeFileLinkRaceTests()
    {
        _store = _container.CreateSubdirectory("store").FullName;
        _secret = _container.CreateSubdirectory("secret").FullName;
        System.IO.File.WriteAllText(Path.Combine(_secret, "s.txt"), "SECRET");
    }

    [Fact]
    public async Task ReadDoesNotFollowADirectorySwappedForALinkBeforeTheOpen()
    {
        if (!OperatingSystem.IsWindows() && !OperatingSystem.IsLinux())
            return;

        var sub = Directory.CreateDirectory(Path.Combine(_store, "sub")).FullName;
        var decoy = Path.Combine(sub, "s.txt");
        await System.IO.File.WriteAllTextAsync(decoy, "decoy");
        SandboxExecutionResult result;
        using (SafeFilePinnedIo.UseLeafAccessForTests(
                   _ =>
                   {
                       // The checks saw a plain directory with the file; it is emptied and swapped before the open.
                       System.IO.File.Delete(decoy);
                       SwapForLink(sub, _secret);
                   },
                   _ => Restore(sub)))
        {
            result = await ReadAsync("sub/s.txt");
        }

        Assert.False(result.Succeeded);
        Assert.NotEqual("SECRET", (result.Value as StringValue)?.Value);
    }

    [Fact]
    public async Task WriteDoesNotFollowARootSwappedForALinkBeforeTheTemporaryFileIsCreated()
    {
        if (!OperatingSystem.IsWindows() && !OperatingSystem.IsLinux())
            return;

        SandboxExecutionResult result;
        using (SafeFilePinnedIo.UseLeafAccessForTests(_ => SwapForLink(_store, _secret), _ => Restore(_store)))
        {
            result = await WriteAsync("out.txt", "PWNED");
        }

        // On Linux the pinned descriptor still names the original (renamed) root, so the write may land there.
        if (OperatingSystem.IsWindows())
            Assert.False(result.Succeeded);
        Assert.Equal(["s.txt"], Directory.GetFiles(_secret).Select(Path.GetFileName));
        Assert.Equal("SECRET", await System.IO.File.ReadAllTextAsync(Path.Combine(_secret, "s.txt")));
    }

    [Fact]
    public async Task HardLinkedFilesCannotBeReadOrOverwritten()
    {
        if (!OperatingSystem.IsWindows() && !OperatingSystem.IsLinux())
            return;

        CreateHardLink(Path.Combine(_store, "linked.txt"), Path.Combine(_secret, "s.txt"));

        var read = await ReadAsync("linked.txt");
        var write = await WriteAsync("linked.txt", "PWNED");

        Assert.False(read.Succeeded);
        Assert.Equal(SandboxErrorCode.PermissionDenied, read.Error!.Code);
        Assert.False(write.Succeeded);
        Assert.Equal(SandboxErrorCode.PermissionDenied, write.Error!.Code);
        Assert.Equal("SECRET", await System.IO.File.ReadAllTextAsync(Path.Combine(_secret, "s.txt")));
    }

    private async Task<SandboxExecutionResult> ReadAsync(string path)
    {
        var host = SandboxTestHost.Create();
        var module = await host.ImportJsonAsync(InterpreterAndPolicyTests.FileReadJson(path));
        var policy = SandboxPolicyBuilder.Create().AllowRuntimeAsync().GrantFileRead(_store, 1024)
            .WithFuel(5_000).WithWallTime(TimeSpan.FromSeconds(5)).Build();
        return await host.ExecuteAsync(await host.PrepareAsync(module, policy), "main", SandboxValue.Unit);
    }

    private async Task<SandboxExecutionResult> WriteAsync(string path, string text)
    {
        var host = SandboxTestHost.Create();
        var module = await host.ImportJsonAsync(WriteJson(path, text));
        var policy = SandboxPolicyBuilder.Create().AllowRuntimeAsync()
            .GrantFileWrite(_store, 1024, allowCreate: true, allowOverwrite: true)
            .WithFuel(5_000).WithWallTime(TimeSpan.FromSeconds(5)).Build();
        return await host.ExecuteAsync(await host.PrepareAsync(module, policy), "main", SandboxValue.Unit);
    }

    private static void SwapForLink(string directory, string target)
    {
        if (OperatingSystem.IsWindows())
        {
            ConvertToJunction(directory, target);
            return;
        }

        Directory.Move(directory, directory + ".orig");
        Directory.CreateSymbolicLink(directory, target);
    }

    // Only reached when the open followed the link; restores the plain directory so a path-based
    // implementation's after-open checks pass, which is the race a pinned implementation must survive.
    private static void Restore(string directory)
    {
        Directory.Delete(directory);
        if (OperatingSystem.IsWindows())
            Directory.CreateDirectory(directory);
        else
            Directory.Move(directory + ".orig", directory);
    }

    private static string WriteJson(string path, string text) => $$"""
        {
          "id": "file-writer-link", "version": "1.0.0",
          "capabilityRequests": [{ "id": "file.write", "reason": "test write" }],
          "functions": [{
            "id": "main", "visibility": "entrypoint", "parameters": [], "returnType": "Unit",
            "body": [{ "op": "return", "value": { "call": "file.writeText",
              "args": [{ "path": "{{path}}" }, { "string": "{{text}}" }] } }]
          }]
        }
        """;

    public void Dispose()
    {
        foreach (var path in Directory.EnumerateFileSystemEntries(_container.FullName, "*", SearchOption.AllDirectories)
                     .Where(path => (System.IO.File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0).ToArray())
        {
            if (Directory.Exists(path))
                Directory.Delete(path);
            else
                System.IO.File.Delete(path);
        }

        _container.Delete(recursive: true);
    }
}
