using DotBoxD.Plugins.Runtime;

namespace DotBoxD.Plugins.Kernel;

/// <summary>
/// Live-settings mutation for <see cref="InstalledKernel"/>. Split out to keep the execution core
/// small; shares the partial class's fields and the execution gate so atomic updates serialize
/// against kernel runs.
/// </summary>
public sealed partial class InstalledKernel
{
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

    // A source view already holds the values it publishes. Writing them back would undo an assignment made to it since
    // they were read, so only the other views are refreshed.
    private void CommitSettings(IReadOnlyDictionary<string, object?> values, object? sourceView = null)
    {
        lock (_lifecycleGate)
        {
            PluginKernelRevocation.ThrowIfRevoked(IsRevoked);
            var previousValues = Value.ToObjectValues(Manifest.LiveSettings);
            Value.SetMany(values);
            try
            {
                RefreshTypedValuesFromStore(sourceView);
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
    }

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

    internal void RefreshTypedValuesFromStore(object? except = null)
    {
        lock (_typedValueGate)
        {
            List<Exception>? failures = null;
            foreach (var value in _typedValues.Values)
            {
                if (ReferenceEquals(value, except) || value.GetType().IsInterface)
                {
                    continue;
                }

                try
                {
                    LiveKernelValueFactory.PullFromStore(this, value);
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

    internal void CommitSynchronizedLiveValues(IReadOnlyDictionary<string, object?> values, object sourceView)
        => CommitSettings(values, sourceView);
}
