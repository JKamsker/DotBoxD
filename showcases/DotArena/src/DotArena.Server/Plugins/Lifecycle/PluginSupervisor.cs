using DotArena.Server.Operator;
using DotArena.Server.Plugins.Hosting;
using DotArena.Server.Plugins.Services;
using DotBoxD.Plugins;
using DotBoxD.Pushdown.Services;
using DotBoxD.Services.Generated;
using DotBoxD.Services.Transport;

namespace DotArena.Server.Plugins.Lifecycle;

public enum PluginState
{
    Stopped,
    Starting,
    Running,
    Crashed,

    /// <summary>Stopped by the host for using more than its sandbox budget; the operator may restart it.</summary>
    Quarantined
}

/// <summary>
/// Runs one plugin worker while the game keeps running: start, graceful stop, kill (crash simulation) and
/// restart. Each start mints fresh high-entropy pipe names and a fresh <see cref="PluginSession"/>. When the
/// worker goes away for any reason, the session is disposed (its kernels and subscriptions are unloaded by
/// DotBoxD) and every piece of host state the plugin owned — perks, UI panels, bots — is withdrawn. Nothing a
/// plugin installed survives into its next session.
/// A cost guard samples the plugin's sandbox usage every second and stops a plugin that stays over budget.
/// </summary>
public sealed class PluginSupervisor(PluginHostContext host, PluginDefinition definition)
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private PluginConnectionHost<ArenaControlService>? _connection;
    private PluginWorker? _worker;
    private ArenaControlService? _control;
    private ArenaRegistryService? _registry;
    private KernelWiring? _wiring;
    private PluginSession? _session;
    private Task _stopped = Task.CompletedTask;
    private volatile bool _stopRequested;
    private volatile string? _quarantine;
    private readonly RateBudget _output = new(20);

    public string Name => definition.Name;

    public PluginState State { get; private set; } = PluginState.Stopped;

    public int Starts { get; private set; }

    public DateTimeOffset? Since { get; private set; }

    public int? ProcessId => _worker is { Exited.IsCompleted: false } w ? w.Id : null;

    /// <summary>Whether the running worker is inside the OS sandbox.</summary>
    public bool? Isolated => _worker?.IsIsolated;

    /// <summary>The running worker's memory as the OS reports it.</summary>
    public long? WorkerMemoryBytes => _worker?.MemoryBytes;

    public PluginGrants Grants { get; } = new(definition.Name, definition.Grants);

    public async Task StartAsync()
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (State is PluginState.Starting or PluginState.Running)
            {
                return;
            }

            await StartCoreAsync().ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task StopAsync(bool kill = false)
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            var worker = _worker;
            if (worker is null)
            {
                return;
            }

            _stopRequested = !kill;
            if (!kill)
            {
                // Graceful stop: releasing the worker's HoldUntilShutdownAsync is its signal to exit.
                _control?.SignalShutdown();
                await Task.WhenAny(worker.Exited, Task.Delay(5000)).ConfigureAwait(false);
            }

            worker.Kill();
            await _stopped.ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task RestartAsync()
    {
        await StopAsync().ConfigureAwait(false);
        await StartAsync().ConfigureAwait(false);
    }

    private async Task StartCoreAsync()
    {
        var dll = PluginLauncher.ResolveDll(definition.Project, definition.DllPath);
        var counters = host.Metrics.For(Name);
        var (worker, channel) = await LaunchAsync(dll).ConfigureAwait(false);
        try
        {
            _connection = await ConnectAsync(channel, counters).ConfigureAwait(false);
        }
        catch
        {
            // Nothing supervises a worker whose connection never started: end it here.
            await worker.DisposeAsync().ConfigureAwait(false);
            throw;
        }

        _stopRequested = false;
        _quarantine = null;
        _worker = worker;
        State = PluginState.Starting;
        Starts++;
        Since = DateTimeOffset.Now;
        var sandbox = _worker.IsIsolated ? "in the OS sandbox" : "as a plain process";
        host.Metrics.Lifecycle.Add($"{Name}: worker started {sandbox} (pid {_worker.Id})");
        _stopped = SuperviseAsync(_connection, _worker);
    }

    private Task<PluginConnectionHost<ArenaControlService>> ConnectAsync(IRpcChannel channel, PluginCounters counters)
        => PluginConnectionHost<ArenaControlService>.StartAsync(
            host.Server,
            new CountingServerTransport(
                new SingleConnectionServerTransport(channel, ownsConnection: true),
                counters,
                host.Limits,
                reason => host.Metrics.Fault(Name, reason)),
            (peer, session) =>
            {
                host.Owners.Register(session, Name);
                _session = session;
                var wiring = new KernelWiring(host.Server, host.Index, peer.GetPluginEventCallback(), host.Limits.EventPushTimeout);
                var control = new ArenaControlService(host.Server, session, Grants, wiring, host.Limits, host.Metrics, host.Owners);
                _wiring = wiring;
                peer.ProvideArenaPluginControlService(control);
                peer.ProvideArenaWorld(new ArenaWorldAccess(host.Services, () => Grants, countRpc: true));
                // Registration and reports share the control connection, so they are bound to this session.
                var registry = new ArenaRegistryService(Grants, host.Services, host.Panels);
                peer.ProvideArenaPluginRegistry(registry);
                _registry = registry;
                _control = control;
                return control;
            },
            PluginPeerOptions.Create(Name, host.Metrics));

    // The isolation mode was settled when the host started. With a sandbox, a failed launch never falls back to a
    // plain process: that would let a plugin escape the sandbox by failing its first startup on purpose. A failed
    // sandboxed launch is retried once, still sandboxed (a cold antivirus scan of the copied runtime can outlast the
    // startup handshake), and then the start fails.
    private async Task<(PluginWorker Worker, IRpcChannel Channel)> LaunchAsync(string dll)
    {
        if (host.Isolation.Supervisor is not { } sandbox)
        {
            return await PluginWorker.LaunchPlainAsync(Name, dll, host.Limits, OnOutput).ConfigureAwait(false);
        }

        try
        {
            return await PluginWorker.LaunchIsolatedAsync(sandbox, Name, dll, host.Limits, OnOutput).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not DotBoxD.Isolation.WorkerIsolationUnavailableException)
        {
            host.Metrics.Fault(Name, "sandboxed launch failed; retrying once in the sandbox: " + ex.Message);
        }

        return await PluginWorker.LaunchIsolatedAsync(sandbox, Name, dll, host.Limits, OnOutput).ConfigureAwait(false);
    }

    private async Task SuperviseAsync(PluginConnectionHost<ArenaControlService> connection, PluginWorker worker)
    {
        var exited = worker.Exited;
        var first = await Task.WhenAny(connection.Connected, exited, Task.Delay(TimeSpan.FromSeconds(30))).ConfigureAwait(false);
        if (first == connection.Connected && connection.Connected.IsCompletedSuccessfully)
        {
            State = PluginState.Running;
            host.Metrics.Lifecycle.Add($"{Name}: connected; session established");
            await WatchAsync(connection.Disconnected, worker).ConfigureAwait(false);
        }

        // A requested stop is graceful even if the pipe closed before the process finished exiting.
        await Task.WhenAny(exited, Task.Delay(TimeSpan.FromSeconds(2))).ConfigureAwait(false);
        var graceful = _stopRequested || exited is { IsCompletedSuccessfully: true, Result: 0 };
        worker.Kill();
        await CleanupAsync(connection).ConfigureAwait(false);
        var quarantine = _quarantine;
        if (quarantine is null && worker.QuarantineReason is { } flood)
        {
            quarantine = flood;
            host.Metrics.Fault(Name, "quarantined: " + flood);
        }

        State = quarantine is not null ? PluginState.Quarantined : graceful ? PluginState.Stopped : PluginState.Crashed;
        var outcome = quarantine is not null ? "quarantined (" + quarantine + ")" : graceful ? "stopped" : "disconnected/crashed";
        host.Metrics.Lifecycle.Add($"{Name}: {outcome}; session disposed, kernels unloaded, owned perks/bots/panels withdrawn");
    }

    // Waits for the worker to go away while sampling its cost on the host and its memory once a second.
    private async Task WatchAsync(Task disconnected, PluginWorker worker)
    {
        var guard = new PluginCostGuard(host.Limits);
        var interval = TimeSpan.FromSeconds(1);
        while (true)
        {
            var sample = Task.Delay(interval);
            if (await Task.WhenAny(disconnected, worker.Exited, sample).ConfigureAwait(false) != sample)
            {
                return;
            }

            if (_control is not { } control)
            {
                continue;
            }

            var (time, failures) = control.Usage;
            // Only the plugin answering a pending comparison may run over budget, and only while it is pending.
            var reason = guard.Observe(time, failures, interval, exempt: host.Services.Bots.IsComparing(Name));
            // The OS sandbox enforces the memory cap itself; a plain worker is checked here.
            if (reason is null && !worker.IsIsolated && worker.MemoryBytes > host.Limits.WorkerMemoryBytes)
            {
                reason = $"worker memory over {host.Limits.WorkerMemoryBytes / (1024 * 1024)} MB";
            }

            if (reason is null && _wiring?.PushTimeouts >= host.Limits.MaxEventPushTimeouts)
            {
                reason = $"left {_wiring.PushTimeouts} pushed events unanswered for {host.Limits.EventPushTimeout.TotalSeconds:0.#} s each";
            }

            if (reason is not null)
            {
                _quarantine = reason;
                host.Metrics.Fault(Name, "quarantined: " + reason);
                worker.Kill();
                return;
            }
        }
    }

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
