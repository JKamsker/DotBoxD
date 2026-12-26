using DotBoxD.Plugins.Runtime;

namespace DotBoxD.Plugins.Kernel;

/// <summary>
/// Live-settings mutation for <see cref="InstalledKernel"/>. Split out to keep the execution core
/// small; shares the partial class's fields and the execution gate so atomic updates serialize
/// against kernel runs.
/// </summary>
public sealed partial class InstalledKernel
{
    private long _liveCommitVersion;

    /// <summary>
    /// Changes at the end of every commit of live settings through this kernel, once it has written to the views or
    /// rolled them back. A reader that starts during a commit therefore sees the version from before it.
    /// </summary>
    internal long LiveCommitVersion => Volatile.Read(ref _liveCommitVersion);

    public async ValueTask ModifySettingsAsync(
        IReadOnlyDictionary<string, object?> values,
        bool atomic = false,
        CancellationToken cancellationToken = default)
    {
        if (atomic)
        {
            await AcquireExecutionGateAsync(cancellationToken).ConfigureAwait(false);
        }

        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            CommitSettings(values);
        }
        finally
        {
            if (atomic)
            {
                _executionGate.Release();
            }
        }
    }

    internal async ValueTask ModifyAsync<TState>(
        TState current,
        Action<TState> modify,
        bool atomic,
        CancellationToken cancellationToken) where TState : class
    {
        ArgumentNullException.ThrowIfNull(modify);
        if (atomic)
        {
            await AcquireExecutionGateAsync(cancellationToken).ConfigureAwait(false);
        }

        try
        {
            PluginKernelRevocation.ThrowIfRevoked(IsRevoked);
            if (typeof(TState).IsInterface)
            {
                var draftStore = Value.Copy(Manifest.LiveSettings);
                var draft = draftStore.As<TState>();
                modify(draft);
                cancellationToken.ThrowIfCancellationRequested();
                CommitSettings(draftStore.ToObjectValues(Manifest.LiveSettings));
                return;
            }

            var classDraft = LiveKernelValueFactory.CreateDraft(current);
            modify(classDraft);
            cancellationToken.ThrowIfCancellationRequested();
            lock (_lifecycleGate)
            {
                PluginKernelRevocation.ThrowIfRevoked(IsRevoked);
                CommitClassSettings(classDraft, current);
            }
        }
        finally
        {
            if (atomic)
            {
                _executionGate.Release();
            }
        }
    }

    private void CommitSettings(
        IReadOnlyDictionary<string, object?> values,
        object? sourceView = null,
        long sourceVersion = 0)
    {
        lock (_lifecycleGate)
        {
            PluginKernelRevocation.ThrowIfRevoked(IsRevoked);
            var previousValues = Value.ToObjectValues(Manifest.LiveSettings);
            // The view the values were read from already holds them. Writing them back would undo an assignment made to
            // it since. After another commit, which may have written to that view, it is refreshed like any other.
            var unchangedView = _liveCommitVersion == sourceVersion ? sourceView : null;
            Value.SetMany(values);
            try
            {
                RefreshTypedValuesFromStore(unchangedView, values);
            }
            catch
            {
                try
                {
                    Value.SetMany(previousValues);
                    RefreshTypedValuesFromStore();
                }
                catch
                {
                }

                throw;
            }
            finally
            {
                EndLiveCommit();
            }
        }
    }

    private void CommitClassSettings<TState>(TState draft, TState current) where TState : class
    {
        var previousValues = Value.ToObjectValues(Manifest.LiveSettings);
        var previousView = LiveKernelValueFactory.CreateDraft(current);
        Value.SetMany(LiveKernelValueFactory.ExtractSettings(draft, Manifest.LiveSettings));
        try
        {
            LiveKernelValueFactory.CopyLiveProperties(draft, current);
            RefreshTypedValuesFromStore();
        }
        catch (Exception updateFailure)
        {
            try
            {
                RestoreClassSettings(previousValues, previousView, current);
            }
            catch (Exception rollbackFailure)
            {
                throw new AggregateException(
                    "Live setting update failed and retained-view rollback did not complete.",
                    updateFailure,
                    rollbackFailure);
            }

            throw;
        }
        finally
        {
            EndLiveCommit();
        }
    }

    // Called under the lifecycle gate, so the increment cannot race another one.
    private void EndLiveCommit() => Volatile.Write(ref _liveCommitVersion, _liveCommitVersion + 1);

    private void RestoreClassSettings<TState>(
        IReadOnlyDictionary<string, object?> previousValues,
        TState previousView,
        TState current) where TState : class
    {
        List<Exception>? failures = null;
        try
        {
            Value.SetMany(previousValues);
        }
        catch (Exception exception)
        {
            failures ??= [];
            failures.Add(exception);
        }

        try
        {
            LiveKernelValueFactory.RestoreLiveProperties(previousView, current);
        }
        catch (Exception exception)
        {
            failures ??= [];
            failures.Add(exception);
        }

        try
        {
            RefreshTypedValuesFromStore();
        }
        catch (Exception exception)
        {
            failures ??= [];
            failures.Add(exception);
        }

        if (failures is not null)
        {
            throw new AggregateException("One or more live setting rollback operations failed.", failures);
        }
    }

    private void RefreshTypedValuesFromStore(
        object? sourceView = null,
        IReadOnlyDictionary<string, object?>? sourceValues = null)
    {
        lock (_typedValueGate)
        {
            List<Exception>? failures = null;
            foreach (var value in _typedValues.Values)
            {
                if (value.GetType().IsInterface)
                {
                    continue;
                }

                try
                {
                    LiveKernelValueFactory.PullFromStore(
                        this, value, ReferenceEquals(value, sourceView) ? sourceValues : null);
                }
                catch (Exception exception)
                {
                    failures ??= [];
                    failures.Add(exception);
                }
            }

            if (failures is { Count: 1 })
            {
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failures[0]).Throw();
            }
            if (failures is not null)
            {
                throw new AggregateException("One or more typed views could not be refreshed.", failures);
            }
        }
    }

    internal void CommitSynchronizedLiveValues(
        IReadOnlyDictionary<string, object?> values,
        object sourceView,
        long sourceVersion)
        => CommitSettings(values, sourceView, sourceVersion);
}
