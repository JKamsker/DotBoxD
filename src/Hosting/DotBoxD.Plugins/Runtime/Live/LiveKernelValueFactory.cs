using System.Reflection;
using System.Runtime.CompilerServices;
using DotBoxD.Plugins.Kernel;
using DotBoxD.Plugins.Runtime.Lifecycle;

namespace DotBoxD.Plugins.Runtime;

internal static class LiveKernelValueFactory
{
    // The live-property shape of a state type is derived purely from immutable
    // type metadata, so it is stable while the type is alive. Cache the
    // discovered PropertyInfo[] per type so the hot synchronization paths
    // (draft, extract, copy, pull, push) skip repeated GetProperties and
    // Attribute.IsDefined work without changing observable behavior. Weak keys
    // let collectible setting types unload when their instances are released.
    private static readonly ConditionalWeakTable<Type, IReadOnlyList<PropertyInfo>> LivePropertyCache = new();

    public static T Create<T>(InstalledKernel kernel) where T : class
    {
        if (typeof(T).IsInterface)
        {
            return kernel.Value.As<T>();
        }

        var state = CreateStateInstance<T>();
        var properties = LiveProperties(typeof(T));
        PullFromStore(kernel, state, properties);
        kernel.RegisterStateSynchronizer(typeof(T), () => PushToStore(kernel, state, properties));
        return state;
    }

    public static T CreateDraft<T>(T source) where T : class
    {
        var draft = CreateStateInstance<T>();
        CopyLiveProperties(source, draft);
        return draft;
    }

    public static IReadOnlyDictionary<string, object?> ExtractSettings<T>(
        T state,
        IReadOnlyList<LiveSettingDefinition> settings) where T : class
    {
        var values = new Dictionary<string, object?>(settings.Count, StringComparer.Ordinal);
        foreach (var property in LiveProperties(typeof(T)))
        {
            if (HasSetting(settings, property.Name))
            {
                values[property.Name] = ReadLiveProperty(property, state);
            }
        }

        return values;
    }

    public static void CopyLiveProperties<T>(T source, T target) where T : class
    {
        foreach (var property in LiveProperties(typeof(T)))
        {
            WriteLiveProperty(property, target, ReadLiveProperty(property, source));
        }
    }

    public static void RestoreLiveProperties<T>(T source, T target) where T : class
    {
        List<Exception>? failures = null;
        foreach (var property in LiveProperties(typeof(T)))
        {
            try
            {
                WriteLiveProperty(property, target, ReadLiveProperty(property, source));
            }
            catch (Exception exception)
            {
                failures ??= [];
                failures.Add(exception);
            }
        }

        if (failures is not null)
        {
            throw new AggregateException("One or more live setting view properties could not be restored.", failures);
        }
    }

    public static void PullFromStore<T>(InstalledKernel kernel, T state) where T : class
        => PullFromStore(kernel, state, LiveProperties(typeof(T)));

    /// <summary>
    /// Copies the committed values into <paramref name="state"/>. A property whose committed value equals its entry in
    /// <paramref name="publishedValues"/>, the values just read from this state, is left alone.
    /// </summary>
    public static void PullFromStore(
        InstalledKernel kernel,
        object state,
        IReadOnlyDictionary<string, object?>? publishedValues)
        => PullFromStore(kernel, state, LiveProperties(state.GetType()), publishedValues);

    private static T CreateStateInstance<T>() where T : class
    {
        var type = typeof(T);
        if (type.IsAbstract || HasNoParameterlessConstructor(type))
        {
            throw UnsupportedStateType(type);
        }

        try
        {
            return (T)Activator.CreateInstance(type, nonPublic: true)!;
        }
        catch (Exception ex) when (ex is MemberAccessException or MissingMethodException)
        {
            throw UnsupportedStateType(type);
        }
    }

    private static bool HasNoParameterlessConstructor(Type type)
        => type.GetConstructor(
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
            binder: null,
            Type.EmptyTypes,
            modifiers: null) is null;

    private static Exception UnsupportedStateType(Type type)
        => LiveSettingTypeConverter.Diagnostic(
            $"Live setting view type '{type.FullName ?? type.Name}' must be non-abstract and expose a parameterless constructor.");

    private static IReadOnlyList<PropertyInfo> LiveProperties(Type type)
        => LivePropertyCache.GetValue(type, DiscoverLiveProperties);

    private static IReadOnlyList<PropertyInfo> DiscoverLiveProperties(Type type)
    {
        var properties = type.GetProperties(BindingFlags.Instance | BindingFlags.Public);
        var marked = FilterLiveProperties(properties, requireAttribute: true);
        if (marked.Length > 0)
        {
            return marked;
        }

        return FilterLiveProperties(properties, requireAttribute: false);
    }

    private static PropertyInfo[] FilterLiveProperties(PropertyInfo[] properties, bool requireAttribute)
    {
        var count = 0;
        for (var i = 0; i < properties.Length; i++)
        {
            if (IsLiveProperty(properties[i], requireAttribute))
            {
                count++;
            }
        }

        if (count == 0)
        {
            return [];
        }

        if (count == properties.Length)
        {
            return properties;
        }

        var filtered = new PropertyInfo[count];
        var index = 0;
        for (var i = 0; i < properties.Length; i++)
        {
            var property = properties[i];
            if (IsLiveProperty(property, requireAttribute))
            {
                filtered[index] = property;
                index++;
            }
        }

        return filtered;
    }

    private static bool IsLiveProperty(PropertyInfo property, bool requireAttribute)
    {
        return property.CanRead &&
            property.CanWrite &&
            (!requireAttribute || Attribute.IsDefined(property, typeof(LiveSettingAttribute)));
    }

    private static void PullFromStore<T>(
        InstalledKernel kernel,
        T state,
        IReadOnlyList<PropertyInfo> properties,
        IReadOnlyDictionary<string, object?>? publishedValues = null)
    {
        foreach (var property in properties)
        {
            if (!HasSetting(kernel.Manifest.LiveSettings, property.Name))
            {
                continue;
            }

            var value = LiveSettingTypeConverter.CoerceClr(property.PropertyType, kernel.Value.GetObject(property.Name));
            if (publishedValues is not null &&
                publishedValues.TryGetValue(property.Name, out var published) &&
                Equals(published, value))
            {
                continue;
            }

            WriteLiveProperty(property, state, value);
        }
    }

    private static void PushToStore<T>(InstalledKernel kernel, T state, IReadOnlyList<PropertyInfo> properties)
        where T : class
    {
        var version = kernel.LiveCommitVersion;
        var settings = kernel.Manifest.LiveSettings;
        var values = new Dictionary<string, object?>(settings.Count, StringComparer.Ordinal);
        foreach (var property in properties)
        {
            if (HasSetting(settings, property.Name))
            {
                values[property.Name] = ReadLiveProperty(property, state);
            }
        }

        kernel.CommitSynchronizedLiveValues(values, state, version);
    }

    private static object? ReadLiveProperty(PropertyInfo property, object? state)
    {
        ArgumentNullException.ThrowIfNull(state);
        try
        {
            return property.GetValue(state);
        }
        catch (TargetInvocationException ex)
        {
            throw AccessorFailure(property, "getter", ex);
        }
    }

    private static void WriteLiveProperty(PropertyInfo property, object? state, object? value)
    {
        ArgumentNullException.ThrowIfNull(state);
        try
        {
            property.SetValue(state, value);
        }
        catch (TargetInvocationException ex)
        {
            throw AccessorFailure(property, "setter", ex);
        }
    }

    private static Exception AccessorFailure(PropertyInfo property, string accessor, TargetInvocationException exception)
        => new InvalidOperationException(
            $"Live setting '{property.Name}' {accessor} failed.",
            exception.InnerException ?? exception);

    private static bool HasSetting(IReadOnlyList<LiveSettingDefinition> settings, string name)
    {
        for (var i = 0; i < settings.Count; i++)
        {
            if (string.Equals(settings[i].Name, name, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }
}
