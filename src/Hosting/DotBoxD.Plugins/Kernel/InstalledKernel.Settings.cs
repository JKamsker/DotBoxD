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

    private void CommitSettings(IReadOnlyDictionary<string, object?> values)
    {
        lock (_lifecycleGate)
        {
            PluginKernelRevocation.ThrowIfRevoked(IsRevoked);
            var previousValues = Value.ToObjectValues(Manifest.LiveSettings);
            try
            {
                Value.SetMany(values);
                RefreshTypedValuesFromStore();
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
        try
        {
            Value.SetMany(LiveKernelValueFactory.ExtractSettings(draft, Manifest.LiveSettings));
            LiveKernelValueFactory.CopyLiveProperties(draft, current);
            RefreshTypedValuesFromStore();
        }
        catch
        {
            try
            {
                Value.SetMany(previousValues);
                LiveKernelValueFactory.CopyLiveProperties(previousView, current);
                RefreshTypedValuesFromStore();
            }
            catch
            {
            }

            throw;
        }
    }

    internal void CommitSynchronizedLiveValues(IReadOnlyDictionary<string, object?> values)
        => CommitSettings(values);
}
