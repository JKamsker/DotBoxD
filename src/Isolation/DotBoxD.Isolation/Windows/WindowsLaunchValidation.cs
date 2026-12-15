using System.Runtime.Versioning;

namespace DotBoxD.Isolation;

/// <summary>Request checks that run before any OS state is created.</summary>
[SupportedOSPlatform("windows")]
internal static class WindowsLaunchValidation
{
    /// <summary>
    /// Capabilities granted to LPAC workers. Empty: a .NET console worker that talks over its
    /// redirected standard handles starts without any capability, so none is granted.
    /// </summary>
    internal static readonly IReadOnlyList<string> LpacCapabilities = [];

    /// <summary>Validates the request and returns the canonical executable path.</summary>
    public static string Validate(WorkerLaunchRequest request, IsolationProfile profile)
    {
        if (!Path.IsPathFullyQualified(request.ExecutablePath))
            throw new WorkerLaunchException("Worker executable must be an absolute path.");

        var readRoots = Canonicalize(profile.ReadPaths);
        var writeRoots = Canonicalize(profile.WritePaths);
        string executable;
        using (var handle = WindowsPathHandle.OpenValidated(request.ExecutablePath, writeDac: false))
        {
            if (handle.IsDirectory)
                throw new WorkerLaunchException("The worker executable must be a file.");
            executable = handle.CanonicalPath;
        }

        if (!readRoots.Any(root => WindowsPathHandle.IsWithin(root, executable)))
            throw new WorkerLaunchException("Worker executable must be a non-reparse file in an explicitly readable path.");

        if (profile.WorkingDirectory is { } workingDirectory)
        {
            using var handle = WindowsPathHandle.OpenValidated(workingDirectory, writeDac: false);
            if (!handle.IsDirectory ||
                !readRoots.Concat(writeRoots).Any(root => WindowsPathHandle.IsWithin(root, handle.CanonicalPath)))
            {
                throw new WorkerLaunchException("Worker working directory must be inside an explicitly granted path.");
            }
        }

        foreach (var argument in request.Args)
        {
            if (argument is null || argument.Contains('\0', StringComparison.Ordinal))
                throw new WorkerLaunchException("Worker arguments cannot be null or contain NUL characters.");
        }

        ValidateEnvironment(request.EnvironmentVariables);
        ValidateLimits(profile);
        return executable;
    }

    private static List<string> Canonicalize(IReadOnlyList<string> paths)
    {
        var result = new List<string>(paths.Count);
        foreach (var path in paths)
        {
            using var handle = WindowsPathHandle.OpenValidated(path, writeDac: false);
            result.Add(handle.CanonicalPath);
        }

        return result;
    }

    private static void ValidateEnvironment(IReadOnlyDictionary<string, string> environment)
    {
        foreach (var (name, value) in environment)
        {
            if (string.IsNullOrWhiteSpace(name) || value is null || name.Contains('=', StringComparison.Ordinal) ||
                name.Contains('\0', StringComparison.Ordinal) || value.Contains('\0', StringComparison.Ordinal) ||
                string.Equals(name, "DOTBOXD_WORKER_AUTH", StringComparison.OrdinalIgnoreCase))
            {
                throw new WorkerLaunchException("Worker environment contains a reserved or invalid variable.");
            }
        }
    }

    private static void ValidateLimits(IsolationProfile profile)
    {
        if (profile.MaxMemoryBytes < 1 || profile.MaxProcesses < 1 ||
            profile.EffectiveMaxLifetime <= TimeSpan.Zero || profile.EffectiveMaxLifetime.TotalMilliseconds > int.MaxValue ||
            profile.EffectiveMaxCpuTime <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(profile), "Worker limits must be positive.");
        }
    }
}
