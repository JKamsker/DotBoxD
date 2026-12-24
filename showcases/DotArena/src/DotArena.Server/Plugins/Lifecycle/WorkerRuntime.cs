namespace DotArena.Server.Plugins.Lifecycle;

/// <summary>
/// The .NET runtime an isolated worker starts from, and the paths its sandbox may read. A Less Privileged
/// AppContainer cannot read a runtime installed under Program Files, so on Windows the host copies <c>dotnet.exe</c>,
/// <c>host/fxr</c> and its own <c>Microsoft.NETCore.App</c> into a host-owned directory once and grants that copy.
/// </summary>
internal static class WorkerRuntime
{
    private static readonly Lazy<(string Host, IReadOnlyList<string> ReadPaths)> s_current = new(Resolve);

    public static (string Host, IReadOnlyList<string> ReadPaths) Current => s_current.Value;

    private static (string Host, IReadOnlyList<string> ReadPaths) Resolve()
    {
        var framework = Path.GetDirectoryName(typeof(object).Assembly.Location)!;
        var dotnetRoot = Path.GetFullPath(Path.Combine(framework, "..", "..", ".."));
        var hostName = OperatingSystem.IsWindows() ? "dotnet.exe" : "dotnet";
        if (!OperatingSystem.IsWindows())
        {
            return (Path.Combine(dotnetRoot, hostName),
                [Path.Combine(dotnetRoot, hostName), Path.Combine(dotnetRoot, "host"), Path.Combine(dotnetRoot, "shared", "Microsoft.NETCore.App")]);
        }

        var destination = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "DotArena",
            "worker-runtime",
            Path.GetFileName(framework));
        if (!File.Exists(Path.Combine(destination, ".complete")))
        {
            CopyRuntime(dotnetRoot, framework, destination, hostName);
        }

        return (Path.Combine(destination, hostName), [destination]);
    }

    // Copies into a fresh directory and moves it into place, so a concurrent or interrupted copy never leaves a
    // half-populated runtime behind the completion marker.
    private static void CopyRuntime(string dotnetRoot, string framework, string destination, string hostName)
    {
        var staging = destination + ".tmp-" + Guid.NewGuid().ToString("N");
        var trees = new[]
        {
            (Path.Combine(dotnetRoot, "host", "fxr"), Path.Combine(staging, "host", "fxr")),
            (framework, Path.Combine(staging, "shared", "Microsoft.NETCore.App", Path.GetFileName(framework)))
        };
        foreach (var (source, target) in trees)
        {
            foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
            {
                var copy = Path.Combine(target, Path.GetRelativePath(source, file));
                Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
                File.Copy(file, copy);
            }
        }

        File.Copy(Path.Combine(dotnetRoot, hostName), Path.Combine(staging, hostName));
        File.WriteAllText(Path.Combine(staging, ".complete"), string.Empty);
        try
        {
            if (Directory.Exists(destination))
            {
                Directory.Delete(destination, recursive: true);
            }

            Directory.Move(staging, destination);
        }
        catch (IOException) when (File.Exists(Path.Combine(destination, ".complete")))
        {
            // Another server instance finished the same copy first.
            Directory.Delete(staging, recursive: true);
        }
    }
}
