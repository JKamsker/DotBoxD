namespace DotBoxD.Isolation;

/// <summary>Host paths a Linux worker mount must never equal, enter or contain.</summary>
internal static class LinuxReservedPaths
{
    // Never mountable, at any depth: kernel interfaces, configuration, service state and sockets.
    private static readonly string[] Subtrees =
    [
        "/proc", "/sys", "/dev", "/run", "/var/run", "/etc", "/boot", "/root", "/var/lib", "/var/log",
        "/var/spool", "/var/mail", "/var/cache", "/var/backups", "/lost+found", "/snap",
    ];

    // Shared roots. Mounting them, or an ancestor, is rejected. A dedicated directory below is allowed.
    private static readonly string[] SharedRoots =
    [
        "/", "/home", "/tmp", "/var/tmp", "/var", "/opt", "/srv", "/mnt", "/media",
    ];

    // Credential and configuration stores inside every home directory.
    private static readonly string[] HomeSecrets =
    [
        ".ssh", ".gnupg", ".aws", ".azure", ".config", ".docker", ".kube", ".pki", ".password-store",
        ".local/share/keyrings", ".nuget/NuGet", ".netrc", ".git-credentials", ".npmrc", ".pypirc",
        ".bash_history",
    ];

    public static void ThrowIfReserved(string path)
    {
        var homes = Homes();
        var subtrees = Subtrees
            .Concat(homes.SelectMany(home => HomeSecrets.Select(secret => home + "/" + secret)))
            .Concat(RuntimeDirectory());
        var exposesSubtree = subtrees.Any(reserved => IsSameOrWithin(path, reserved) || IsSameOrWithin(reserved, path));
        var exposesRoot = SharedRoots.Concat(homes).Any(root => IsSameOrWithin(root, path));
        if (exposesSubtree || exposesRoot)
        {
            throw new WorkerLaunchException($"Mount source '{path}' exposes a reserved host path.");
        }
    }

    /// <summary>True when <paramref name="path"/> equals <paramref name="root"/> or lies below it.</summary>
    public static bool IsSameOrWithin(string path, string root)
    {
        if (string.Equals(path, root, StringComparison.Ordinal))
            return true;
        var prefix = root.EndsWith('/') ? root : root + "/";
        return path.StartsWith(prefix, StringComparison.Ordinal);
    }

    private static List<string> Homes()
    {
        var homes = new List<string>();
        try
        {
            if (Directory.Exists("/home"))
                homes.AddRange(Directory.GetDirectories("/home"));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // An unreadable /home still has /home itself reserved.
        }

        if (Environment.GetEnvironmentVariable("HOME") is { Length: > 1 } home && Path.IsPathFullyQualified(home))
            homes.Add(Path.GetFullPath(home).TrimEnd('/'));
        return homes;
    }

    private static IEnumerable<string> RuntimeDirectory()
    {
        if (Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR") is { Length: > 1 } runtime && Path.IsPathFullyQualified(runtime))
            yield return Path.GetFullPath(runtime).TrimEnd('/');
    }
}
