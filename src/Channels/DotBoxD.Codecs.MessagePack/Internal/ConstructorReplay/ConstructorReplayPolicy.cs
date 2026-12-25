using System.Runtime.CompilerServices;
using MessagePack;
using MessagePack.Formatters;

namespace DotBoxD.Codecs.MessagePack;

/// <summary>
/// Limits constructor replay to formatters that infer the constructor. Every other formatter decides
/// for itself how to rebuild a value, so the inferred constructor says nothing about it.
/// </summary>
internal static class ConstructorReplayPolicy
{
    /// <summary>
    /// Finds the formatter that writes the runtime type. A dispatching declared formatter, such as a union,
    /// hands the value to it. Any other formatter writes the value itself as the declared type.
    /// </summary>
    public static ConstructorReplayDecision Resolve<T>(
        Type runtimeType,
        MessagePackSerializerOptions options,
        out bool dispatchesToRuntimeType)
    {
        var decision = GetDecision<T>(options);
        dispatchesToRuntimeType = decision.Dispatches && runtimeType != typeof(T);
        return dispatchesToRuntimeType
            ? RuntimeTypeCodec.For(runtimeType).GetDecision(options)
            : decision;
    }

    public static ConstructorReplayDecision GetDecision<T>(MessagePackSerializerOptions options)
    {
        var resolver = options.Resolver;
        var recent = Volatile.Read(ref DeclaredType<T>.Recent);
        if (recent is not null && recent.IsFor(resolver))
        {
            return recent;
        }

        if (!DeclaredType<T>.Decisions.TryGetValue(resolver, out var decision))
        {
            var formatter = TryGetFormatter<T>(options);
            if (formatter is null)
            {
                // Serialization is about to fail anyway, so keep the more specific replay error. A subclass sent
                // as its base can still succeed. It repeats this lookup, because a resolver may recover.
                return ConstructorReplayDecision.Unresolved;
            }

            decision = DeclaredType<T>.Decisions.GetValue(
                resolver,
                key => ConstructorReplayDecision.Create<T>(key, formatter));
        }

        Volatile.Write(ref DeclaredType<T>.Recent, decision);
        return decision;
    }

    public static IMessagePackFormatter<T>? TryGetFormatter<T>(MessagePackSerializerOptions options)
    {
        try
        {
            return options.Resolver.GetFormatter<T>();
        }
        catch (Exception ex) when (!ConstructorReplayValidatorCompiler.IsFatal(ex))
        {
            // The real serialization call reports resolver failures the usual way.
            return null;
        }
    }

    private static class DeclaredType<T>
    {
        // Resolvers can belong to an unloadable plugin, so neither cache holds them strongly.
        public static readonly ConditionalWeakTable<IFormatterResolver, ConstructorReplayDecision> Decisions = new();
        public static ConstructorReplayDecision? Recent;
    }
}
