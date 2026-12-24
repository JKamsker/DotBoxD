using DotBoxD.Services.Diagnostics;
using DotBoxD.Services.Peer;
using DotBoxD.Services.Serialization;
using DotBoxD.Services.Streaming.Frames;

namespace DotBoxD.Services.Streaming.Core;

internal sealed class RpcOutboundStreamSet : IAsyncDisposable
{
    private readonly RpcStreamManager _manager;
    private readonly ISerializer _serializer;
    private readonly (RpcStreamAttachment Attachment, RpcStreamSendState State)[] _streams;
    private readonly object _startGate = new();
    private readonly CancellationTokenSource? _waitCancellation;
    private readonly CancellationToken _waitToken;
    private Task[]? _tasks;
    private int _disposed;
    private int _started;

    public static RpcOutboundStreamSet Empty { get; } = new();

    private RpcOutboundStreamSet()
    {
        _manager = null!;
        _serializer = null!;
        _streams = Array.Empty<(RpcStreamAttachment, RpcStreamSendState)>();
        _tasks = Array.Empty<Task>();
        _started = 1;
    }

    public RpcOutboundStreamSet(
        RpcStreamManager manager,
        ISerializer serializer,
        (RpcStreamAttachment Attachment, RpcStreamSendState State)[] streams)
    {
        _manager = manager;
        _serializer = serializer;
        _streams = streams;
        if (streams.Length == 1)
        {
            _waitToken = streams[0].State.Token;
        }
        else
        {
            _waitCancellation = CreateLinkedCancellationSource(streams);
            _waitToken = _waitCancellation.Token;
        }
    }

    public bool IsEmpty => _streams.Length == 0;

    public void Start()
    {
        if (IsEmpty)
        {
            return;
        }

        lock (_startGate)
        {
            if (_started != 0 || Volatile.Read(ref _disposed) != 0)
            {
                return;
            }

            _started = 1;

            var tasks = new Task[_streams.Length];
            for (var i = 0; i < _streams.Length; i++)
            {
                var pair = _streams[i];
                // The pump keeps its claim even if disposal stops waiting for a canceled source.
                pair.Attachment.RetainOutboundRegistration();
                tasks[i] = Task.Run(() => PumpAsync(pair.Attachment, pair.State));
            }

            Volatile.Write(ref _tasks, tasks);
        }
    }

    public async Task WaitAsync()
    {
        var tasks = Volatile.Read(ref _tasks);
        if (tasks is not { Length: > 0 })
        {
            return;
        }

        try
        {
            await WaitForPumpTasksAsync(tasks).ConfigureAwait(false);
        }
        catch
        {
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        try
        {
            foreach (var pair in _streams)
            {
                pair.State.Cancel();
            }

            var tasks = GetTasksOrClaimUnstartedForDispose();
            if (tasks is { Length: > 0 })
            {
                if (HasRunningTask(tasks))
                {
                    await DisposeSourcesBestEffortAsync().ConfigureAwait(false);
                }

                try
                {
                    await WaitForPumpTasksAsync(tasks).ConfigureAwait(false);
                }
                catch
                {
                }
            }
            else if (!IsEmpty)
            {
                await DisposeSourcesBestEffortAsync().ConfigureAwait(false);
            }
        }
        finally
        {
            foreach (var pair in _streams)
            {
                _manager.RemoveOutbound(pair.State);
                pair.Attachment.ReleaseOutboundRegistration();
            }

            _waitCancellation?.Dispose();
        }
    }

    // Cancel invokes user callbacks synchronously before DisposeAsync first yields.
    // A dedicated thread prevents a blocking callback from occupying a frame-processing or pool thread.
    public void DisposeInBackground()
    {
        if (IsEmpty || Volatile.Read(ref _disposed) != 0)
        {
            return;
        }

        _ = Task.Factory.StartNew(
            async () =>
            {
                try
                {
                    await DisposeAsync().ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    RpcDiagnostics.Report("Outbound stream background cleanup failed", ex);
                }
            },
            CancellationToken.None,
            TaskCreationOptions.LongRunning,
            TaskScheduler.Default).Unwrap();
    }

    private Task[]? GetTasksOrClaimUnstartedForDispose()
    {
        lock (_startGate)
        {
            var tasks = Volatile.Read(ref _tasks);
            if (tasks is { Length: > 0 })
            {
                return tasks;
            }

            _started = 1;
            return tasks;
        }
    }

    private async Task PumpAsync(RpcStreamAttachment attachment, RpcStreamSendState state)
    {
        Task? terminal = null;
        try
        {
            await attachment.PumpCoreAsync(_manager, _serializer, state.Token).ConfigureAwait(false);
            if (state.IsCancellationRequested)
            {
                // A source that ends early because it was cancelled has not completed.
                throw new OperationCanceledException(state.Token);
            }

            terminal = _manager.SendStreamCompleteAsync(state.StreamId, state.WriteToken);
            await RpcTaskWaiter.WaitAsync(terminal, state.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (state.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            if (state.IsCancellationRequested)
            {
                return;
            }

            RpcDiagnostics.Report("Outbound stream pump failed", ex);
            try
            {
                terminal = _manager.SendStreamErrorAsync(state.StreamId, ex, state.WriteToken);
                await RpcTaskWaiter.WaitAsync(terminal, state.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (state.IsCancellationRequested)
            {
            }
            catch (Exception sendError)
            {
                RpcDiagnostics.Report("Outbound stream error notification failed", sendError);
            }
        }
        finally
        {
            try
            {
                // Before removal, so the stream id stays claimed until its terminal frame.
                await SendMissingTerminalAsync(state, terminal).ConfigureAwait(false);
            }
            finally
            {
                _manager.RemoveOutbound(state, completed: true);
                attachment.ReleaseOutboundRegistration();
            }
        }
    }

    private async Task SendMissingTerminalAsync(RpcStreamSendState state, Task? terminal)
    {
        var terminalSent = await state.WasTerminalSentAsync(terminal).ConfigureAwait(false);
        if (!terminalSent && state.OwesGrantExpiredError)
        {
            await _manager.SendGrantExpiredAsync(state.StreamId, state.WriteToken).ConfigureAwait(false);
            terminalSent = true;
        }

        if (state.CompletePump(terminalSent))
        {
            await _manager.AcknowledgeRemoteCancelAsync(state.StreamId).ConfigureAwait(false);
        }
    }

    private async Task WaitForPumpTasksAsync(Task[] tasks)
    {
        var wait = tasks.Length == 1 ? tasks[0] : Task.WhenAll(tasks);
        await RpcTaskWaiter.WaitAsync(wait, _waitToken).ConfigureAwait(false);
    }

    private static CancellationTokenSource CreateLinkedCancellationSource(
        (RpcStreamAttachment Attachment, RpcStreamSendState State)[] streams)
    {
        var tokens = new CancellationToken[streams.Length];
        for (var i = 0; i < streams.Length; i++)
        {
            tokens[i] = streams[i].State.Token;
        }

        return CancellationTokenSource.CreateLinkedTokenSource(tokens);
    }

    private async ValueTask DisposeSourcesBestEffortAsync()
    {
        foreach (var pair in _streams)
        {
            await pair.Attachment.DisposeSourceBestEffortAsync("Outbound stream source cleanup failed")
                .ConfigureAwait(false);
        }
    }

    private static bool HasRunningTask(Task[] tasks)
    {
        foreach (var task in tasks)
        {
            if (!task.IsCompleted)
            {
                return true;
            }
        }

        return false;
    }
}
