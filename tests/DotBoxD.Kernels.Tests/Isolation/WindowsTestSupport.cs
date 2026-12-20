using System.Runtime.Versioning;
using System.Security.AccessControl;
using DotBoxD.Capabilities;
using DotBoxD.Isolation;

namespace DotBoxD.Kernels.Tests.Isolation;

/// <summary>Skips (instead of silently passing) when the Windows AppContainer backend cannot run.</summary>
public sealed class WindowsFactAttribute : FactAttribute
{
    public WindowsFactAttribute()
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 16299))
        {
            Skip = "Requires Windows 10 version 1709 or newer.";
        }
    }
}

[CollectionDefinition(Name)]
public sealed class WindowsIsolationCollection : ICollectionFixture<WindowsPrivateRuntime>
{
    public const string Name = "Windows worker isolation";
}

/// <summary>
/// A host-owned copy of dotnet.exe, hostfxr and Microsoft.NETCore.App plus the probe worker.
/// LPAC workers cannot rely on runtime installs that grant only ALL APPLICATION PACKAGES, so the
/// tests (like the sample) grant this copy instead.
/// </summary>
public sealed class WindowsPrivateRuntime : IDisposable
{
    private const string ProbeName = "DotBoxD.Kernels.TestFixtures.WindowsProbe";
    private readonly DirectoryInfo? _root;

    public WindowsPrivateRuntime()
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 16299))
        {
            return;
        }

        _root = Directory.CreateTempSubdirectory("dotboxd-runtime-");
        var framework = Path.GetDirectoryName(typeof(object).Assembly.Location)!;
        var dotnetRoot = Path.GetFullPath(Path.Combine(framework, "..", "..", ".."));
        CopyFile(Path.Combine(dotnetRoot, "dotnet.exe"), Path.Combine(_root.FullName, "dotnet.exe"));
        CopyTree(Path.Combine(dotnetRoot, "host", "fxr"), Path.Combine(_root.FullName, "host", "fxr"));
        CopyTree(framework, Path.Combine(_root.FullName, "shared", "Microsoft.NETCore.App", Path.GetFileName(framework)));
        var app = Path.Combine(_root.FullName, "app");
        // No deps.json: the worker modes only need the probe assembly itself.
        CopyFile(Path.Combine(AppContext.BaseDirectory, ProbeName + ".dll"), Path.Combine(app, ProbeName + ".dll"));
        CopyFile(Path.Combine(AppContext.BaseDirectory, ProbeName + ".runtimeconfig.json"), Path.Combine(app, ProbeName + ".runtimeconfig.json"));
    }

    public string Root => _root?.FullName ?? throw new PlatformNotSupportedException();

    public string Dotnet => Path.Combine(Root, "dotnet.exe");

    public string Probe => Path.Combine(Root, "app", ProbeName + ".dll");

    /// <summary>The probe as an ordinary host process (used to simulate host crashes).</summary>
    public static string HostProbe => Path.Combine(AppContext.BaseDirectory, ProbeName + ".dll");

    // Windows keeps an exited worker's image file in use for a moment, and deleting it then is refused.
    public void Dispose()
    {
        for (var attempt = 0; _root is not null; attempt++)
        {
            try
            {
                _root.Delete(recursive: true);
                return;
            }
            catch (Exception ex) when (attempt < 100 && ex is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(100);
            }
        }
    }

    private static void CopyTree(string source, string destination)
    {
        foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            CopyFile(file, Path.Combine(destination, Path.GetRelativePath(source, file)));
        }
    }

    private static void CopyFile(string source, string destination)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        File.Copy(source, destination, overwrite: true);
    }
}

[SupportedOSPlatform("windows10.0.16299")]
internal static class WindowsWorkers
{
    public static readonly string Command = Path.Combine(Environment.SystemDirectory, "cmd.exe");
    public static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(20);

    public static ValueTask<WorkerProcess> LaunchAsync(
        string executable,
        IReadOnlyList<string> arguments,
        IReadOnlyList<string> readPaths,
        IReadOnlyList<string>? writePaths = null,
        WindowsAppContainerOptions? options = null,
        int maxProcesses = 1,
        TimeSpan? maxCpuTime = null,
        long maxMemoryBytes = 512L * 1024 * 1024,
        double? maxCpus = null,
        long? maxScratchBytes = null)
    {
        var profile = new IsolationProfile("windows-adversarial",
            AllowedReadPaths: readPaths,
            AllowedWritePaths: writePaths,
            MaxMemoryBytes: maxMemoryBytes,
            MaxProcesses: maxProcesses,
            MaxLifetime: Lifetime)
        {
            RequireAuthenticatedIpc = false,
            MaxCpuTime = maxCpuTime ?? TimeSpan.FromMinutes(1),
            MaxCpus = maxCpus,
            MaxScratchBytes = maxScratchBytes
        };
        return new WindowsAppContainerBackend(options ?? new WindowsAppContainerOptions()).LaunchAsync(
            new WorkerLaunchRequest(new PluginIdentity(Guid.NewGuid().ToString("N"), "1"), executable, arguments),
            profile);
    }

    /// <summary>Runs the probe worker from the private runtime and returns its exit code and stdout.</summary>
    public static Task<(int ExitCode, string Output)> ProbeAsync(
        WindowsPrivateRuntime runtime,
        WindowsAppContainerOptions? options,
        params string[] arguments)
        => RunAsync(runtime.Dotnet, [runtime.Probe, .. arguments], [runtime.Root], options: options, maxProcesses: 4);

    public static async Task<(int ExitCode, string Output)> RunAsync(
        string executable,
        IReadOnlyList<string> arguments,
        IReadOnlyList<string> readPaths,
        IReadOnlyList<string>? writePaths = null,
        WindowsAppContainerOptions? options = null,
        int maxProcesses = 1,
        TimeSpan? maxCpuTime = null,
        long maxMemoryBytes = 512L * 1024 * 1024,
        long? maxScratchBytes = null)
    {
        await using var worker = await LaunchAsync(
            executable, arguments, readPaths, writePaths, options, maxProcesses, maxCpuTime, maxMemoryBytes,
            maxScratchBytes: maxScratchBytes);
        using var output = new StreamReader(worker.StandardOutput);
        var text = output.ReadToEndAsync();
        var drain = worker.StandardError.CopyToAsync(Stream.Null);
        var exitCode = await worker.WaitForExitAsync();
        await drain;
        return (exitCode, await text);
    }

    public static string AccessRules(FileSystemInfo entry)
    {
        FileSystemSecurity security = entry is DirectoryInfo directory
            ? directory.GetAccessControl(AccessControlSections.Access)
            : ((FileInfo)entry).GetAccessControl(AccessControlSections.Access);
        var descriptor = new RawSecurityDescriptor(security.GetSecurityDescriptorBinaryForm(), 0);
        // Windows may mark the DACL as auto-inherited on its first write. Compare all
        // access entries (including their inheritance flags) and retain DACL protection.
        descriptor.SetFlags(descriptor.ControlFlags & ~ControlFlags.DiscretionaryAclAutoInherited);
        return descriptor.GetSddlForm(AccessControlSections.Access);
    }
}
