using DotBoxD.Plugins.Analyzer.Analysis.Lowering;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace DotBoxD.Plugins.Analyzer.Analysis.InvokeAsync;

internal static partial class InvokeAsyncReceiverResolver
{
    public static bool TryResolve(
        SemanticModel model,
        ExpressionSyntax receiver,
        CancellationToken cancellationToken,
        out string receiverType,
        out string? serverAccessType,
        out INamedTypeSymbol worldType)
    {
        receiverType = string.Empty;
        serverAccessType = null;
        worldType = null!;

        var semanticType = model.GetTypeInfo(receiver, cancellationToken).Type as INamedTypeSymbol;
        if (semanticType is not null && TryResolveGeneratedFacadeType(model.Compilation, semanticType, out receiverType, out serverAccessType, out worldType))
        {
            return true;
        }

        if (semanticType is not null &&
            IsGeneratedServerInterfaceCandidate(semanticType, model.Compilation) &&
            (TryResolveGeneratedServerShape(
                 semanticType,
                 model.Compilation,
                 out receiverType,
                 out serverAccessType,
                 out worldType) ||
             InvokeAsyncGeneratedServerInterfaceResolver.TryResolve(
                 model.Compilation,
                 semanticType,
                 cancellationToken,
                 out receiverType,
                 out serverAccessType,
                 out worldType)))
        {
            return true;
        }

        if (InvokeAsyncGeneratedBuilderResolver.TryResolve(
                model,
                receiver,
                cancellationToken,
                out var generatedType) &&
            TryResolveWorld(model.Compilation, generatedType, out worldType))
        {
            receiverType = PluginServerInterfaceTypeName(worldType);
            serverAccessType = ServerInterfaceTypeName(generatedType, worldType);
            return true;
        }

        return TryResolveGeneratedServicesReceiver(
            model,
            receiver,
            cancellationToken,
            out receiverType,
            out serverAccessType,
            out worldType);
    }

    internal static bool TryResolveGeneratedFacadeType(
        Compilation compilation,
        INamedTypeSymbol type,
        out string receiverType,
        out string? serverAccessType,
        out INamedTypeSymbol worldType)
    {
        receiverType = string.Empty;
        serverAccessType = null;
        worldType = null!;
        if (TryResolveWorld(compilation, type, out worldType))
        {
            receiverType = TypeName(type);
            return true;
        }

        if (!TryResolveGeneratedFacadeBase(compilation, type, out var facadeBaseType, out worldType))
        {
            return false;
        }

        receiverType = TypeName(facadeBaseType);
        return true;
    }

    private static bool TryResolveGeneratedFacadeBase(
        Compilation compilation,
        INamedTypeSymbol type,
        out INamedTypeSymbol worldType)
        => TryResolveGeneratedFacadeBase(compilation, type, out _, out worldType);

    private static bool TryResolveGeneratedFacadeBase(
        Compilation compilation,
        INamedTypeSymbol type,
        out INamedTypeSymbol facadeBaseType,
        out INamedTypeSymbol worldType)
    {
        for (var current = type.BaseType; current is not null; current = current.BaseType)
        {
            if (TryResolveWorld(compilation, current, out worldType))
            {
                facadeBaseType = current;
                return true;
            }
        }

        facadeBaseType = null!;
        worldType = null!;
        return false;
    }

    internal static bool IsGeneratedServerInterfaceNameCandidate(string name)
        => name.Length > "IServer".Length &&
           name.StartsWith("I", StringComparison.Ordinal) &&
           name.EndsWith("Server", StringComparison.Ordinal);

    private static bool IsGeneratedServerInterfaceCandidate(INamedTypeSymbol type, Compilation compilation)
        => IsGeneratedServerInterfaceNameCandidate(type.Name) &&
           (type.TypeKind == TypeKind.Error ||
            (type.TypeKind == TypeKind.Interface &&
             InheritsPluginServerInterface(type, compilation) &&
             HasGeneratedServerShape(type)));

    private static bool InheritsPluginServerInterface(INamedTypeSymbol type, Compilation compilation)
        => PluginServerInterfaceType(compilation) is { } pluginServerType &&
           type.AllInterfaces.Any(candidate =>
               SymbolEqualityComparer.Default.Equals(candidate.OriginalDefinition, pluginServerType));

    private static bool TryResolveGeneratedServerShape(
        INamedTypeSymbol type,
        Compilation compilation,
        out string receiverType,
        out string? serverAccessType,
        out INamedTypeSymbol worldType)
    {
        receiverType = string.Empty;
        serverAccessType = null;
        worldType = null!;
        if (!TryPluginServerWorld(type, compilation, out worldType))
        {
            return false;
        }

        receiverType = PluginServerInterfaceTypeName(worldType);
        serverAccessType = TypeName(type);
        return true;
    }

    private static bool TryPluginServerWorld(
        INamedTypeSymbol type,
        Compilation compilation,
        out INamedTypeSymbol worldType)
    {
        var pluginServerType = PluginServerInterfaceType(compilation);
        foreach (var candidate in type.AllInterfaces)
        {
            if (SymbolEqualityComparer.Default.Equals(candidate.OriginalDefinition, pluginServerType) &&
                candidate.TypeArguments.Length == 1 &&
                candidate.TypeArguments[0] is INamedTypeSymbol named)
            {
                worldType = named;
                return true;
            }
        }

        worldType = null!;
        return false;
    }

    private static INamedTypeSymbol? PluginServerInterfaceType(Compilation compilation)
        => compilation.GetTypeByMetadataName(DotBoxDMetadataNames.IRBodyOfAttribute)?
            .ContainingAssembly.GetTypeByMetadataName("DotBoxD.Abstractions.IPluginServer`1");

    private static bool HasGeneratedServerShape(INamedTypeSymbol type)
        => type.GetMembers("Services").OfType<IPropertySymbol>().Any(property =>
               SymbolEqualityComparer.Default.Equals(property.Type, type)) &&
           type.GetMembers("WireClient").OfType<IPropertySymbol>().Any() &&
           type.GetMembers("EnsureAnonymousKernelAsync").OfType<IMethodSymbol>().Any();

    private static bool TryResolveWorld(
        Compilation compilation,
        INamedTypeSymbol type,
        out INamedTypeSymbol worldType)
    {
        worldType = null!;
        if (!HasGeneratePluginServerAttribute(type))
        {
            return false;
        }

        var found = false;
        foreach (var candidate in type.Interfaces)
        {
            if (HasRpcServiceAttribute(candidate, compilation))
            {
                if (found)
                {
                    worldType = null!;
                    return false;
                }

                worldType = candidate;
                found = true;
            }
        }

        return found;
    }

    private static bool HasGeneratePluginServerAttribute(INamedTypeSymbol type)
        => InvokeAsyncAttributeMatcher.HasGeneratePluginServerAttribute(type);

    private static bool HasRpcServiceAttribute(INamedTypeSymbol type, Compilation compilation)
        => InvokeAsyncAttributeMatcher.HasRpcServiceAttribute(type, compilation);
}
