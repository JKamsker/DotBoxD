using System.Reflection;
using System.Runtime.CompilerServices;
using MessagePack;
using MessagePack.Formatters;
using MessagePack.Internal;

namespace DotBoxD.Codecs.MessagePack;

/// <summary>
/// Limits constructor replay to formatters that infer the constructor. Every other formatter decides
/// for itself how to rebuild a value, so the inferred constructor says nothing about it.
/// </summary>
internal static class ConstructorReplayPolicy
{
    private const string DynamicResolverPrefix = "MessagePack.Resolvers.Dynamic";

    // Formatter types can belong to an unloadable plugin, so never hold them strongly.
    private static readonly ConditionalWeakTable<Type, Classification> Classifications = new();

    public static bool InfersConstructor<T>(
        Type runtimeType,
        MessagePackSerializerOptions options,
        out bool dispatchesToRuntimeType)
    {
        var decision = GetDecision<T>(options);
        dispatchesToRuntimeType = decision.Dispatches && runtimeType != typeof(T);
        if (!dispatchesToRuntimeType)
        {
            return decision.Infers;
        }

        var runtimeFormatter = RuntimeTypeCodec.For(runtimeType).TryGetFormatter(options);
        return runtimeFormatter is null || Classify(runtimeFormatter).Infers;
    }

    private static Decision GetDecision<T>(MessagePackSerializerOptions options)
    {
        var resolver = options.Resolver;
        var cached = Volatile.Read(ref DeclaredType<T>.Decision);
        IFormatterResolver? cachedResolver = null;
        if (cached?.Resolver.TryGetTarget(out cachedResolver) == true && ReferenceEquals(cachedResolver, resolver))
        {
            return cached;
        }

        var formatter = TryGetFormatter<T>(options);
        if (formatter is null)
        {
            // Serialization is about to fail anyway. Keep the more specific replay error.
            return Decision.Unresolved;
        }

        var infers = Classify(formatter).Infers;
        var decision = new Decision(
            resolver,
            infers,
            formatter is TypelessFormatter || infers && typeof(T).IsDefined(typeof(UnionAttribute), false));
        if (cachedResolver is null)
        {
            // Keep the first live resolver, so serializers that alternate do not evict each other.
            Volatile.Write(ref DeclaredType<T>.Decision, decision);
        }

        return decision;
    }

    public static IMessagePackFormatter<T>? TryGetFormatter<T>(MessagePackSerializerOptions options)
    {
        try
        {
            return options.Resolver.GetFormatter<T>();
        }
        catch (Exception ex) when (ex is MessagePackSerializationException or TypeInitializationException)
        {
            return null;
        }
    }

    private static Classification Classify(object formatter) =>
        Classifications.GetValue(formatter.GetType(), static type => new Classification(Infers(type)));

    private static bool Infers(Type formatterType)
    {
        if (formatterType == typeof(RpcObjectFormatter))
        {
            return true;
        }

        var assembly = formatterType.Assembly;
        return assembly.IsDynamic
            ? assembly.GetName().Name?.StartsWith(DynamicResolverPrefix, StringComparison.Ordinal) == true
            : IsSourceGenerated(formatterType, assembly);
    }

    private static bool IsSourceGenerated(Type formatterType, Assembly assembly)
    {
        var resolverType = assembly.GetCustomAttribute<GeneratedAssemblyMessagePackResolverAttribute>()?.ResolverType;
        if (resolverType is null)
        {
            return false;
        }

        for (var outer = formatterType.DeclaringType; outer is not null; outer = outer.DeclaringType)
        {
            // MessagePack nests generated formatters in its resolver, or in the contract itself when
            // they need private access.
            if (outer == resolverType || outer.IsDefined(typeof(MessagePackObjectAttribute), false) &&
                !outer.IsDefined(typeof(MessagePackFormatterAttribute), false))
            {
                return true;
            }
        }

        return false;
    }

    private static class DeclaredType<T>
    {
        public static Decision? Decision;
    }

    // Holds the resolver weakly, because it can belong to an unloadable plugin.
    private sealed class Decision(IFormatterResolver? resolver, bool infers, bool dispatches)
    {
        public static readonly Decision Unresolved = new(null, infers: true, dispatches: false);

        public WeakReference<IFormatterResolver> Resolver { get; } = new(resolver!);

        public bool Infers { get; } = infers;

        public bool Dispatches { get; } = dispatches;
    }

    private sealed class Classification(bool infers)
    {
        public bool Infers { get; } = infers;
    }
}
