namespace Examples.SandboxedUi.Shared;

/// <summary>
/// Reads a plugin worker's standard streams without letting the worker decide how much host memory they take: the
/// readiness line is read with a small cap, and stderr keeps only its last few kilobytes.
/// </summary>
internal static class WorkerOutput
{
    private const int MaxReadyLineLength = 64;
    private const int MaxErrorChars = 16 * 1024;

    /// <summary>Reads the first line, giving up (returning what was read) after a few characters.</summary>
    public static async Task<string> ReadReadyLineAsync(StreamReader output, CancellationToken token)
    {
        var line = new System.Text.StringBuilder(MaxReadyLineLength);
        var buffer = new char[1];
        while (line.Length < MaxReadyLineLength && await output.ReadAsync(buffer, token) == 1 && buffer[0] != '\n')
        {
            if (buffer[0] != '\r')
            {
                line.Append(buffer[0]);
            }
        }

        return line.ToString();
    }

    /// <summary>Drains <paramref name="errors"/> to its end and returns only its last 16 K characters.</summary>
    public static async Task<string> TailAsync(StreamReader errors, CancellationToken token)
    {
        var tail = new System.Text.StringBuilder();
        var buffer = new char[4096];
        int read;
        while ((read = await errors.ReadAsync(buffer, token)) > 0)
        {
            tail.Append(buffer, 0, read);
            if (tail.Length > MaxErrorChars)
            {
                tail.Remove(0, tail.Length - MaxErrorChars);
            }
        }

        return tail.ToString();
    }
}
