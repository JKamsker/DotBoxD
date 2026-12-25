using System.Reflection;
using MessagePack;
using MessagePack.Formatters;
using MessagePack.Internal;
using MessagePack.Resolvers;

namespace DotBoxD.Codecs.MessagePack;

/// <summary>What one resolver's formatter for a type means for constructor replay.</summary>
internal sealed class ConstructorReplayDecision
{
    private const string DynamicResolverPrefix = "MessagePack.Resolvers.Dynamic";

    public static readonly ConstructorReplayDecision Unresolved = new(null, true, false, false);

    private static readonly MessagePackSerializerOptions BuiltinOptions =
        MessagePackSerializerOptions.Standard.WithResolver(BuiltinResolver.Instance);

    private static readonly MessagePackSerializerOptions NativeDateTimeOptions =
        MessagePackSerializerOptions.Standard.WithResolver(NativeDateTimeResolver.Instance);

    private readonly WeakReference<IFormatterResolver>? _resolver;
    private int _preservesArguments;

    private ConstructorReplayDecision(
        IFormatterResolver? resolver,
        bool infersConstructor,
        bool allowsPrivate,
        bool dispatches)
    {
        _resolver = resolver is null ? null : new(resolver);
        InfersConstructor = infersConstructor;
        AllowsPrivate = allowsPrivate;
        Dispatches = dispatches;
    }

    /// <summary>False when the resolver has no formatter for the type.</summary>
    public bool IsResolved => _resolver is not null;

    public bool InfersConstructor { get; }

    /// <summary>True when the formatter uses private members and constructors of any type.</summary>
    public bool AllowsPrivate { get; }

    /// <summary>True when the formatter hands values to the formatter of their runtime type.</summary>
    public bool Dispatches { get; }

    public static ConstructorReplayDecision Create<T>(IFormatterResolver resolver, IMessagePackFormatter<T> formatter)
    {
        var type = formatter.GetType();
        var infers = Infers(type);
        var isUnion = infers && typeof(T).IsDefined(typeof(UnionAttribute), false);
        return new(
            resolver,
            infers,
            infers && !isUnion && type.Assembly.IsDynamic && !IsPublicOnly(formatter),
            isUnion || DispatchesObjects(type));
    }

    // Private-access formatters share the dynamic assembly of the public ones, so only identity tells them apart.
    private static bool IsPublicOnly<T>(IMessagePackFormatter<T> formatter) =>
        ReferenceEquals(formatter, TryGetFormatter<T>(DynamicObjectResolver.Instance)) ||
        ReferenceEquals(formatter, TryGetFormatter<T>(DynamicContractlessObjectResolver.Instance));

    private static IMessagePackFormatter<T>? TryGetFormatter<T>(IFormatterResolver resolver)
    {
        try
        {
            return resolver.GetFormatter<T>();
        }
        catch (Exception ex) when (!ConstructorReplayValidatorCompiler.IsFatal(ex))
        {
            // This resolver rejects the type, so it did not create the formatter.
            return null;
        }
    }

    public bool IsFor(IFormatterResolver resolver) =>
        _resolver is not null && _resolver.TryGetTarget(out var target) && ReferenceEquals(target, resolver);

    /// <summary>
    /// True when the constructor receives equal arguments after a round trip, because no custom formatter
    /// writes them. Only then can a check that skips the formatters stand in for the round trip.
    /// </summary>
    public bool PreservesArguments(PropertyInfo[] properties, MessagePackSerializerOptions options)
    {
        if (!IsResolved)
        {
            // This instance is shared by every type, so it must not remember an answer.
            return false;
        }

        var known = Volatile.Read(ref _preservesArguments);
        if (known == 0)
        {
            known = PreservesAll(properties, options) ? 1 : -1;
            Volatile.Write(ref _preservesArguments, known);
        }

        return known > 0;
    }

    private static bool PreservesAll(PropertyInfo[] properties, MessagePackSerializerOptions options)
    {
        try
        {
            return properties.All(property => Preserves(property.PropertyType, options));
        }
        catch (Exception ex) when (!ConstructorReplayValidatorCompiler.IsFatal(ex))
        {
            // The round trip still decides, so a type that cannot be inspected only stays slower.
            return false;
        }
    }

    private static bool Preserves(Type type, MessagePackSerializerOptions options)
    {
        var element = type.IsArray ? type.GetElementType()
            : type.IsGenericType ? type.GetGenericArguments()[0]
            : null;
        if (element is not null && !Preserves(element, options))
        {
            return false;
        }

        if (RuntimeTypeCodec.For(type).TryGetFormatter(options) is not { } instance)
        {
            return false;
        }

        var formatter = instance.GetType();
        if (IsGeneric(formatter, typeof(StaticNullableFormatter<>)))
        {
            // It wraps an element formatter that it does not expose, so only the built-in instances are known.
            return ReferenceEquals(instance, RuntimeTypeCodec.For(type).TryGetFormatter(
                type == typeof(DateTime?) ? NativeDateTimeOptions : BuiltinOptions));
        }

        return IsLossless(type, formatter);
    }

    private static bool IsLossless(Type type, Type formatter) =>
        // Only the native format keeps DateTime.Kind, and MessagePack writes arrays without the element formatter.
        type == typeof(DateTime) ? formatter == typeof(NativeDateTimeFormatter)
            : type == typeof(DateTime[]) ? formatter == typeof(NativeDateTimeArrayFormatter)
            : type == typeof(DateTime?) ? IsGeneric(formatter, typeof(NullableFormatter<>))
            : Infers(formatter) ||
                formatter.Assembly == typeof(ConstructorReplayDecision).Assembly ||
                formatter.Assembly == typeof(MessagePackSerializer).Assembly && !IsGeneric(formatter, typeof(IgnoreFormatter<>));

    private static bool DispatchesObjects(Type formatter) =>
        formatter == typeof(TypelessFormatter) ||
        IsGeneric(formatter, typeof(ForceTypelessFormatter<>)) ||
        // Internal to MessagePack. The standard resolvers use it for object.
        formatter.Assembly == typeof(MessagePackSerializer).Assembly &&
            formatter.Name == "DynamicObjectTypeFallbackFormatter";

    private static bool IsGeneric(Type type, Type definition) =>
        type.IsGenericType && type.GetGenericTypeDefinition() == definition;

    private static bool Infers(Type formatter)
    {
        if (formatter == typeof(RpcObjectFormatter))
        {
            return true;
        }

        var assembly = formatter.Assembly;
        return assembly.IsDynamic
            ? assembly.GetName().Name?.StartsWith(DynamicResolverPrefix, StringComparison.Ordinal) == true
            : IsSourceGenerated(formatter, assembly);
    }

    private static bool IsSourceGenerated(Type formatter, Assembly assembly)
    {
        var resolver = assembly.GetCustomAttribute<GeneratedAssemblyMessagePackResolverAttribute>()?.ResolverType;
        if (resolver is null)
        {
            return false;
        }

        // Formatters that need private access are nested in the contract itself, under a fixed name.
        if (formatter.DeclaringType is { } contract &&
            contract.IsDefined(typeof(MessagePackObjectAttribute), false) &&
            !contract.IsDefined(typeof(MessagePackFormatterAttribute), false))
        {
            var arity = contract.Name.IndexOf('`');
            return formatter.Name == (arity < 0 ? contract.Name : contract.Name[..arity]) + "Formatter";
        }

        for (var outer = formatter.DeclaringType; outer is not null; outer = outer.DeclaringType)
        {
            if (outer == resolver)
            {
                return true;
            }
        }

        return false;
    }
}
