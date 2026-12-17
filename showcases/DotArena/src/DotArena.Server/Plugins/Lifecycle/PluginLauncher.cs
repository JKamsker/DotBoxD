namespace DotArena.Server.Plugins.Lifecycle;

/// <summary>
/// Finds a plugin worker's assembly and forwards the worker's diagnostic output (see <see cref="PluginWorker"/> for how it
/// is started).
/// </summary>
internal static class PluginLauncher
{
    /// <summary>
    /// Resolves <c>plugins/&lt;project&gt;/bin/&lt;config&gt;/&lt;tfm&gt;/&lt;project&gt;.dll</c> relative to this server's
    /// build output (<c>src/DotArena.Server/bin/&lt;config&gt;/&lt;tfm&gt;/</c>), unless an explicit path is configured.
    /// </summary>
    public static string ResolveDll(string project, string? configuredPath)
    {
        if (!string.IsNullOrWhiteSpace(configuredPath))
        {
            return File.Exists(configuredPath)
                ? Path.GetFullPath(configuredPath)
                : throw new FileNotFoundException("Configured plugin dll does not exist.", configuredPath);
        }

        var baseDir = new DirectoryInfo(AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        var tfm = baseDir.Name;
        var config = baseDir.Parent?.Name;
        var showcase = baseDir.Parent?.Parent?.Parent?.Parent?.Parent;
        if (config is not null && showcase is not null)
        {
            var candidate = Path.Combine(showcase.FullName, "plugins", project, "bin", config, tfm, project + ".dll");
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        throw new FileNotFoundException(
            $"Could not find plugin '{project}'. Build the DotArena solution first or set its DllPath in appsettings.json.");
    }

    // Reads with a fixed buffer instead of ReadLine: a worker that writes endlessly without a newline would
    // otherwise grow one line in host memory forever. Lines are cut at MaxLineLength; the rest is discarded. The
    // pacer bounds how many characters the host parses per second; on a sustained flood the pump stops reading and
    // reports it, so the caller can stop the worker.
    internal static async Task PumpAsync(StreamReader reader, Action<string> output, OutputPacer pacer, Action flooded)
    {
        const int MaxLineLength = 1024;
        var buffer = new char[4096];
        var line = new System.Text.StringBuilder(MaxLineLength);
        try
        {
            int read;
            while ((read = await reader.ReadAsync(buffer).ConfigureAwait(false)) > 0)
            {
                for (var i = 0; i < read; i++)
                {
                    var c = buffer[i];
                    if (c == '\n')
                    {
                        Forward(output, line);
                    }
                    else if (c != '\r' && line.Length < MaxLineLength)
                    {
                        line.Append(c);
                    }
                }

                if (!await pacer.TakeAsync(read).ConfigureAwait(false))
                {
                    flooded();
                    return;
                }
            }

            Forward(output, line);
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException)
        {
            // The worker exited; nothing more to read.
        }
    }

    private static void Forward(Action<string> output, System.Text.StringBuilder line)
    {
        if (line.Length > 0)
        {
            var text = line.ToString();
            line.Clear();
            if (!string.IsNullOrWhiteSpace(text))
            {
                output(text);
            }
        }
    }
}
