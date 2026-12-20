using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;

namespace DotArena.Tests.Server.Web;

/// <summary>
/// The real DotArena.Server (its Program.cs, middleware order, static assets and Blazor endpoints), started from the
/// test output folder on a free loopback port. No plugin worker is started.
/// </summary>
public sealed class ArenaServerProcess : IAsyncLifetime
{
    private static readonly Regex PlayUrl = new(@"\[dotarena\] play:\s+(?<url>http://\S+)$", RegexOptions.ExplicitCapture, TimeSpan.FromSeconds(1));
    private readonly StringBuilder _output = new();
    private Process? _process;
    private HttpClient? _client;

    public HttpClient Client => _client ?? throw new InvalidOperationException("The server has not started.");

    public async Task InitializeAsync()
    {
        var start = new ProcessStartInfo(DotnetHost())
        {
            WorkingDirectory = AppContext.BaseDirectory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false
        };
        start.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "DotArena.Server.dll"));
        start.ArgumentList.Add("--urls=http://127.0.0.1:0");
        start.ArgumentList.Add("--DotArena:AutoStartPlugins=false");
        start.ArgumentList.Add("--DotArena:WorkerIsolation=Off");

        var url = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        _process = new Process { StartInfo = start, EnableRaisingEvents = true };
        _process.OutputDataReceived += (_, e) =>
        {
            Record(e.Data);
            if (e.Data is { } line && PlayUrl.Match(line) is { Success: true } match)
            {
                url.TrySetResult(match.Groups["url"].Value);
            }
        };
        _process.ErrorDataReceived += (_, e) => Record(e.Data);
        _process.Exited += (_, _) => url.TrySetException(new InvalidOperationException("DotArena.Server exited:\n" + Output()));
        _process.Start();
        _process.BeginOutputReadLine();
        _process.BeginErrorReadLine();

        try
        {
            _client = new HttpClient { BaseAddress = new Uri(await url.Task.WaitAsync(TimeSpan.FromSeconds(60))) };
        }
        catch (TimeoutException ex)
        {
            throw new TimeoutException("DotArena.Server did not print its URL:\n" + Output(), ex);
        }
    }

    public async Task DisposeAsync()
    {
        _client?.Dispose();
        if (_process is null)
        {
            return;
        }

        try
        {
            _process.Kill(entireProcessTree: true);
        }
        catch (InvalidOperationException)
        {
            // Already exited.
        }

        await _process.WaitForExitAsync();
        _process.Dispose();
    }

    // `dotnet test` gives its children the host it runs on; a test host started as `dotnet testhost.dll` is that host.
    private static string DotnetHost()
    {
        if (Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") is { Length: > 0 } host)
        {
            return host;
        }

        return Environment.ProcessPath is { } self && Path.GetFileNameWithoutExtension(self) == "dotnet" ? self : "dotnet";
    }

    private void Record(string? line)
    {
        if (line is null)
        {
            return;
        }

        lock (_output)
        {
            _output.AppendLine(line);
        }
    }

    private string Output()
    {
        lock (_output)
        {
            return _output.ToString();
        }
    }
}
