using System.Globalization;
using System.Runtime.Versioning;

namespace DotBoxD.Kernels.TestFixtures.WindowsProbe;

/// <summary>Writes into the worker's own AppContainer data folder, which the host may make read-only.</summary>
[SupportedOSPlatform("windows10.0.16299")]
internal static class Scratch
{
    /// <summary>temp is %TEMP%, profile is %LOCALAPPDATA% (the AC folder), package is the folder above it.</summary>
    private static string Folder(string where) => where switch
    {
        "temp" => Path.GetTempPath(),
        "profile" => Environment.GetEnvironmentVariable("LOCALAPPDATA")!,
        "package" => Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(Environment.GetEnvironmentVariable("LOCALAPPDATA")!))!,
        _ => throw new ArgumentOutOfRangeException(nameof(where), where, "Unknown folder."),
    };

    /// <summary>Writes whole mebibytes into a new file, reporting each one once it reached the file system.</summary>
    public static int Fill(string where, int mebibytes)
    {
        var path = Path.Combine(Folder(where), "fill-" + Guid.NewGuid().ToString("N"));
        using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        var chunk = new byte[1024 * 1024];
        Array.Fill(chunk, (byte)1);
        for (var written = 1; written <= mebibytes; written++)
        {
            stream.Write(chunk);
            stream.Flush(flushToDisk: false);
            Console.Out.WriteLine("written=" + written.ToString(CultureInfo.InvariantCulture));
        }

        return 0;
    }
}
