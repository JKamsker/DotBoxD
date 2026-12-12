using System.Collections.Concurrent;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace DotBoxD.Queryable.Execution;

/// <summary>
/// Reads dotted member paths (for example <c>AttackerId</c> or <c>Source.Id</c>) off runtime event objects
/// via cached reflection. Paths use the declared root type when one is supplied, otherwise the target's
/// runtime type. The resolved property/field chain is cached per (root type, path); a
/// <see langword="null"/> anywhere along the chain short-circuits to <see langword="null"/>. The reader is
/// thread-safe and intended to be shared across a dispatcher.
/// </summary>
public sealed class MemberValueReader
{
    private const BindingFlags MemberFlags = BindingFlags.Public | BindingFlags.Instance;

    // Only runtime readers need weak keys. A declared reader already owns its single root type.
    private readonly ConditionalWeakTable<Type, MemberPaths>? _runtimePaths;
    private MemberPaths? _declaredPaths;
    private readonly Type? _rootType;

    internal Type? DeclaredRootType => _rootType;

    /// <summary>Creates a reader that resolves paths from each target's runtime type.</summary>
    public MemberValueReader()
    {
        _runtimePaths = new();
    }

    /// <summary>
    /// Creates a reader that resolves paths from <paramref name="rootType"/>, preserving declared
    /// interface members and base members hidden by a target's runtime type. Targets must be instances
    /// of this closed, boxable type. Virtual getters still dispatch to their runtime overrides.
    /// </summary>
    public MemberValueReader(Type rootType)
    {
        ArgumentNullException.ThrowIfNull(rootType);
        if (rootType.ContainsGenericParameters || rootType.IsByRef || rootType.IsPointer ||
            rootType.IsFunctionPointer || rootType.IsByRefLike || rootType == typeof(void))
        {
            throw new ArgumentException("The root type must be a closed, boxable type.", nameof(rootType));
        }

        _rootType = rootType;
    }

    /// <summary>Reads the value at <paramref name="path"/> from <paramref name="target"/>, or <see langword="null"/>.</summary>
    public object? Read(object target, string path)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentException.ThrowIfNullOrEmpty(path);

        var type = _rootType ?? target.GetType();
        if (_rootType is not null && !type.IsInstanceOfType(target))
        {
            throw new ArgumentException($"The target must be an instance of '{type}'.", nameof(target));
        }

        var paths = Volatile.Read(ref _declaredPaths) ?? GetOrCreatePaths(type, path);
        var chain = paths.GetChain(type, path);
        object? current = target;
        foreach (var member in chain)
        {
            if (current is null)
            {
                return null;
            }

            try
            {
                current = member switch
                {
                    PropertyInfo property => property.GetValue(current),
                    FieldInfo field => field.GetValue(current),
                    _ => null,
                };
            }
            catch (Exception ex) when (ex is TargetInvocationException or MemberAccessException)
            {
                // A getter that throws (reflection wraps it in TargetInvocationException) degrades to an
                // unreadable value (null) — consistent with the comparer's "incomparable -> false" contract
                // — so one event's faulty member cannot abort dispatch for other subscribers.
                return null;
            }
        }

        return current;
    }

    private MemberPaths GetOrCreatePaths(Type type, string path)
    {
        if (_runtimePaths is not null)
        {
            return _runtimePaths.GetOrAdd(type, static (root, firstPath) => new MemberPaths(root, firstPath), path);
        }

        var candidate = new MemberPaths(type, path);
        return Interlocked.CompareExchange(ref _declaredPaths, candidate, null) ?? candidate;
    }

    // A single equality route often reads just one path. Publish that path and its
    // resolved members together and allocate a dictionary only for additional paths.
    private sealed class MemberPaths(Type rootType, string firstPath)
    {
        private readonly MemberInfo[] _first = ResolveChain(rootType, firstPath);
        private ConcurrentDictionary<string, MemberInfo[]>? _others;

        public MemberInfo[] GetChain(Type type, string path)
        {
            if (path == firstPath)
            {
                return _first;
            }

            var others = LazyInitializer.EnsureInitialized(ref _others,
                static () => new ConcurrentDictionary<string, MemberInfo[]>(concurrencyLevel: 1, capacity: 3, comparer: StringComparer.Ordinal));
            return others.GetOrAdd(path, static (key, root) => ResolveChain(root, key), type);
        }
    }

    internal static MemberInfo[] ResolveChain(Type rootType, string path)
    {
        if (!path.Contains('.'))
        {
            return [ResolveMember(rootType, path, path)];
        }

        var segments = path.Split('.');
        var chain = new MemberInfo[segments.Length];
        var current = rootType;
        for (var i = 0; i < segments.Length; i++)
        {
            var member = ResolveMember(current, segments[i], path);
            chain[i] = member;
            current = member switch
            {
                PropertyInfo property => property.PropertyType,
                FieldInfo field => field.FieldType,
                _ => current,
            };
        }

        return chain;
    }

    internal static Type ResolvePathType(Type rootType, string path) =>
        ResolveChain(rootType, path)[^1] switch
        {
            PropertyInfo property => property.PropertyType,
            FieldInfo field => field.FieldType,
            _ => throw new InvalidOperationException($"Query path '{path}' is not a property or field."),
        };

    private static MemberInfo ResolveMember(Type type, string name, string path)
    {
        try
        {
            var member = type.IsInterface ? ResolveInterfaceProperty(type, name) : ResolveClassMember(type, name);
            if (member is PropertyInfo property &&
                (property.GetMethod is not { IsPublic: true } || property.GetIndexParameters().Length != 0))
            {
                throw new InvalidOperationException(
                    $"Event property '{type.FullName}.{name}' must have a public parameterless getter for query path '{path}'.");
            }

            return member ?? throw new InvalidOperationException(
                $"Event type '{type.FullName}' has no public instance member '{name}' for query path '{path}'.");
        }
        catch (AmbiguousMatchException ex)
        {
            throw new InvalidOperationException(
                $"Event type '{type.FullName}' has an ambiguous member '{name}' for query path '{path}'.", ex);
        }
    }

    private static MemberInfo? ResolveClassMember(Type type, string name)
    {
        // Resolve each declaration level before moving to its base, so an inherited property
        // cannot displace a nearer field or make a nearer property appear ambiguous.
        const BindingFlags flags = MemberFlags | BindingFlags.DeclaredOnly;
        for (Type? current = type; current is not null; current = current.BaseType)
        {
            MemberInfo? member = current.GetProperty(name, flags);
            member ??= current.GetField(name, flags);
            if (member is not null)
            {
                return member;
            }
        }

        return null;
    }

    private static PropertyInfo? ResolveInterfaceProperty(Type type, string name)
    {
        var property = type.GetProperty(name, MemberFlags);
        if (property is not null)
        {
            return property;
        }

        // Interface reflection does not include inherited properties. Keep the most-derived
        // declarations, deduplicate diamonds, and reject unrelated declarations as ambiguous.
        var inherited = type.GetInterfaces()
            .SelectMany(parent => parent.GetProperties(MemberFlags))
            .Where(candidate => string.Equals(candidate.Name, name, StringComparison.Ordinal))
            .Distinct()
            .ToArray();
        var matches = inherited.Where(candidate => !inherited.Any(other =>
            other.DeclaringType!.GetInterfaces().Contains(candidate.DeclaringType!))).ToArray();
        return matches.Length switch
        {
            0 => null,
            1 => matches[0],
            _ => throw new AmbiguousMatchException($"Interface '{type.FullName}' has ambiguous property '{name}'.")
        };
    }
}
