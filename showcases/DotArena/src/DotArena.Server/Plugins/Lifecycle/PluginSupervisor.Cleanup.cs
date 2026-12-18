using DotArena.Server.Operator;
using DotArena.Server.Plugins.Services;
using DotBoxD.Pushdown.Services;

namespace DotArena.Server.Plugins.Lifecycle;

// What happens when a worker goes away, and what is done with what it wrote to stderr.
public sealed partial class PluginSupervisor
{
    private async Task CleanupAsync(PluginConnectionHost<ArenaControlService> connection)
    {
        // Close the session's registrations first: a handler still running on the connection (which is only disposed
        // below, and only for a bounded time) must not put back what is removed here.
        _registry?.Close();
        _registry = null;
        _wiring = null;
        if (Grants.Allows(ArenaCapabilities.BotIntent))
        {
            host.Metrics.LiveSensing.Clear();
        }

        host.Services.Perks.RemoveOwner(Name);
        host.Panels.RemoveOwner(Name);
        host.Services.Bots.RemoveOwner(Name);
        host.Services.World.Enqueue(new RecomputeModifiersCommand());

        // Release the plugin's pending hold call first: an in-flight handler would otherwise keep the
        // connection from draining. Disposal is bounded so a wedged transport cannot stall supervision.
        _control?.SignalShutdown();
        await BoundedAsync(connection.DisposeAsync()).ConfigureAwait(false);
        _control = null;
        if (_session is { } session)
        {
            host.Owners.Unregister(session);
            _session = null;
        }

        if (_worker is { } worker)
        {
            _worker = null;
            await BoundedAsync(worker.DisposeAsync()).ConfigureAwait(false);
        }
    }

    private async Task BoundedAsync(ValueTask disposal)
    {
        var task = disposal.AsTask();
        if (await Task.WhenAny(task, Task.Delay(TimeSpan.FromSeconds(5))).ConfigureAwait(false) != task)
        {
            host.Metrics.Fault(Name, "connection disposal did not finish within 5s; continuing");
        }
    }

    private void OnOutput(string line)
    {
        // Console writes are slow and serialized; a plugin flooding stdout must not slow the host down.
        if (!_output.TryTake())
        {
            return;
        }

        var trimmed = ArenaMetrics.Trim(line);
        Console.WriteLine($"[{Name}] {trimmed}");
        host.Metrics.PluginLog.Add($"{Name} output: {trimmed}");
    }
}
