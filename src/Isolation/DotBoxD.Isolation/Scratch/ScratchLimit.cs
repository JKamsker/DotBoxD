namespace DotBoxD.Isolation;

/// <summary>What <see cref="IsolationProfile.MaxScratchBytes"/> asks of a backend.</summary>
internal enum ScratchMode
{
    /// <summary>No cap requested: the backend's own default.</summary>
    Default,

    /// <summary>The worker may not store anything.</summary>
    ReadOnly,

    /// <summary>The worker may store up to a positive number of bytes.</summary>
    Capped,
}

/// <summary>Platform-neutral decisions behind <see cref="IsolationProfile.MaxScratchBytes"/>.</summary>
internal static class ScratchLimit
{
    /// <summary>Size of a Linux worker's <c>/tmp</c> when the profile sets no cap.</summary>
    internal const long LinuxDefaultBytes = 16L * 1024 * 1024;

    public static ScratchMode Mode(long? maxScratchBytes) => maxScratchBytes switch
    {
        null => ScratchMode.Default,
        < 0 => throw new ArgumentOutOfRangeException(
            nameof(maxScratchBytes), "MaxScratchBytes must be zero or positive."),
        0 => ScratchMode.ReadOnly,
        _ => ScratchMode.Capped,
    };

    /// <summary>
    /// The size of a Linux worker's <c>/tmp</c> tmpfs, or <see langword="null"/> when the worker gets a read-only
    /// one. tmpfs rounds its size up to whole pages and treats 0 as unbounded, so the cap is rounded down, and a cap
    /// below one page leaves nothing writable.
    /// </summary>
    public static long? LinuxTmpfsBytes(long? maxScratchBytes, int pageSize)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(pageSize, 1);
        if (Mode(maxScratchBytes) == ScratchMode.ReadOnly)
        {
            return null;
        }

        var bytes = maxScratchBytes ?? LinuxDefaultBytes;
        var pages = bytes / pageSize;
        return pages == 0 ? null : pages * pageSize;
    }
}
