using DotBoxD.Plugins.Analyzer.Analysis.HookChains;
using DotBoxD.Plugins.Analyzer.Analysis.InvokeAsync;
using DotBoxD.Plugins.Analyzer.Analysis.Lowering;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace DotBoxD.Plugins.Analyzer.Analysis.MergeableIr;

internal static class MergeableIrMarkedCallReader
{
    public static MergeableIrMarkedLoweringCall? TryRead(
        InvocationExpressionSyntax invocation,
        SemanticModel model,
        CancellationToken cancellationToken)
    {
        if (model.GetSymbolInfo(invocation, cancellationToken).Symbol is not IMethodSymbol method)
        {
            return null;
        }

        MergeableIrMarkedMethodDetector.ThrowIfUnsupportedExtensionReceiver(method, model.Compilation);
        if (MergeableIrMarkedMethodDetector.IsExtensionReceiver(method) || method.IsStatic)
        {
            return null;
        }

        if (InvokeAsyncServerSurface.IsDotBoxDInvokeAsync(method, model.Compilation))
        {
            return null;
        }

        if (PipelineRoleReader.RoleOf(method, model.Compilation) is not null)
        {
            return null;
        }

        return TryReadIrBodyOf(invocation, model, method) ??
               TryReadLowerToIr(invocation, model, method);
    }

    private static MergeableIrMarkedLoweringCall? TryReadIrBodyOf(
        InvocationExpressionSyntax invocation,
        SemanticModel model,
        IMethodSymbol method)
    {
        if (MergeableIrBodyParameterReader.Read(method, model.Compilation) is not { } irBody)
        {
            return null;
        }

        // A hand-written body needs no lowering, so the declaration rules below do not apply to it.
        var irArgument = MergeableIrArgumentReader.For(invocation, model, irBody.Parameter);
        if (MergeableIrArgumentReader.IsManual(irArgument) || IsInvocationOrKernel(irBody.Parameter.Type, model.Compilation))
        {
            return null;
        }

        var (inputType, outputType) = IrFuncTypes(irBody, model.Compilation);
        var sourceParameter = SourceParameter(method, irBody);
        ValidateSourceParameterShape(sourceParameter, irBody, inputType, outputType, model.Compilation);
        var sourceArgument = RequiredSourceArgument(invocation, model, sourceParameter);

        ValidateOptionalIrParameter(irBody.Parameter);
        var kind = irBody.HasExplicitKind ? irBody.Kind : InferKind(outputType);
        ValidateDelegateKind(kind, outputType);

        return new MergeableIrMarkedLoweringCall(
            method,
            sourceParameter,
            sourceArgument,
            kind,
            inputType,
            outputType,
            MergeableIrInterceptionKind.IRFuncParameter,
            irBody.Parameter);
    }

    private static (ITypeSymbol Input, ITypeSymbol Output) IrFuncTypes(
        MergeableIrBodyParameter irBody,
        Compilation compilation)
    {
        if (IsIrFunc(irBody.Parameter.Type, compilation, out var inputType, out var outputType))
        {
            return (inputType, outputType);
        }

        throw new NotSupportedException("the [IRBodyOf] parameter must be IRFunc<TInput, TOutput>.");
    }

    private static IParameterSymbol SourceParameter(IMethodSymbol method, MergeableIrBodyParameter irBody)
    {
        var sourceParameter = method.Parameters.FirstOrDefault(parameter =>
            string.Equals(parameter.Name, irBody.SourceParameterName, StringComparison.Ordinal));
        return sourceParameter ??
               throw new NotSupportedException(
                   $"the [IRBodyOf] source parameter '{irBody.SourceParameterName}' does not exist.");
    }

    private static void ValidateSourceParameterShape(
        IParameterSymbol sourceParameter,
        MergeableIrBodyParameter irBody,
        ITypeSymbol inputType,
        ITypeSymbol outputType,
        Compilation compilation)
    {
        if (sourceParameter.ContainingSymbol is not IMethodSymbol { Parameters.Length: 2 })
        {
            throw new NotSupportedException("an [IRBodyOf] method must contain only the source delegate and its IRFunc parameter.");
        }
        if (SymbolEqualityComparer.Default.Equals(sourceParameter, irBody.Parameter))
        {
            throw new NotSupportedException("the [IRBodyOf] parameter cannot reference itself.");
        }
        if (DelegateTypes(sourceParameter.Type, compilation) is not { } delegateTypes)
        {
            throw new NotSupportedException("the [IRBodyOf] source parameter must be Func<TInput, TOutput>.");
        }
        if (!SymbolEqualityComparer.Default.Equals(delegateTypes.Input, inputType) ||
            !SymbolEqualityComparer.Default.Equals(delegateTypes.Output, outputType))
        {
            throw new NotSupportedException(
                "the [IRBodyOf] source delegate type must match the IRFunc<TInput, TOutput> type arguments.");
        }
    }

    private static ArgumentSyntax RequiredSourceArgument(
        InvocationExpressionSyntax invocation,
        SemanticModel model,
        IParameterSymbol sourceParameter)
        => MergeableIrArgumentReader.For(invocation, model, sourceParameter) ??
           throw new NotSupportedException("the [IRBodyOf] source argument must be supplied at the call site.");

    private static void ValidateOptionalIrParameter(IParameterSymbol parameter)
    {
        if (!MergeableIrArgumentReader.IsOptionalNullDefault(parameter))
        {
            throw new NotSupportedException(
                "the [IRBodyOf] IRFunc parameter must be optional with a null default value.");
        }
    }

    private static MergeableIrMarkedLoweringCall? TryReadLowerToIr(
        InvocationExpressionSyntax invocation,
        SemanticModel model,
        IMethodSymbol method)
    {
        var parameter = method.Parameters.FirstOrDefault(parameter =>
            MergeableIrMarkedParameterReader.Kind(parameter, model.Compilation) is not null);
        if (parameter is null)
        {
            return null;
        }

        if (invocation.ArgumentList.Arguments.Count != 1 ||
            method.Parameters.Length != 1)
        {
            throw new NotSupportedException(
                "a [LowerToIr] method must have exactly one marked parameter and one call argument.");
        }

        if (MergeableIrMarkedParameterReader.Kind(parameter, model.Compilation) is not { } kind)
        {
            return null;
        }

        if (DelegateTypes(parameter.Type, model.Compilation, kind) is not { } types)
        {
            throw new NotSupportedException("the marked parameter must be Func<T, bool> or Func<T, TNext>.");
        }

        return new MergeableIrMarkedLoweringCall(
            method,
            parameter,
            invocation.ArgumentList.Arguments[0],
            kind,
            types.Input,
            types.Output,
            MergeableIrInterceptionKind.LoweredPipelineStepOverload,
            null);
    }

    private static (ITypeSymbol Input, ITypeSymbol Output)? DelegateTypes(
        ITypeSymbol type,
        Compilation compilation,
        MergeableIrLoweredStepKind kind)
    {
        if (DelegateTypes(type, compilation) is not { } types)
        {
            return null;
        }

        ValidateDelegateKind(kind, types.Output);
        return types;
    }

    private static (ITypeSymbol Input, ITypeSymbol Output)? DelegateTypes(
        ITypeSymbol type,
        Compilation compilation)
    {
        if (type is not INamedTypeSymbol { Name: "Func", ContainingNamespace: { } ns } func ||
            !string.Equals(ns.ToDisplayString(), "System", StringComparison.Ordinal) ||
            func.TypeArguments.Length != 2 ||
            compilation.GetTypeByMetadataName("System.Func`2") is not { } expected ||
            !SymbolEqualityComparer.Default.Equals(func.OriginalDefinition, expected))
        {
            return null;
        }

        return (func.TypeArguments[0], func.TypeArguments[1]);
    }

    private static void ValidateDelegateKind(MergeableIrLoweredStepKind kind, ITypeSymbol outputType)
    {
        if (kind == MergeableIrLoweredStepKind.Filter &&
            outputType.SpecialType != SpecialType.System_Boolean)
        {
            throw new NotSupportedException("filter steps must return bool.");
        }
    }

    private static MergeableIrLoweredStepKind InferKind(ITypeSymbol outputType)
        => outputType.SpecialType == SpecialType.System_Boolean
            ? MergeableIrLoweredStepKind.Filter
            : MergeableIrLoweredStepKind.Projection;

    // Other generators lower these bodies. A consumer's own method with one of them is not a mergeable step.
    private static bool IsInvocationOrKernel(ITypeSymbol type, Compilation compilation)
    {
        string[] names = [MergeableIrContractNames.IRInvocation, MergeableIrContractNames.IRInvocationWithCaptures, DotBoxDGenerationNames.TypeNames.IRKernel];
        return Array.Exists(names, name => compilation.GetTypeByMetadataName(name) is { } contract &&
            SymbolEqualityComparer.Default.Equals(type.OriginalDefinition, contract));
    }

    private static bool IsIrFunc(
        ITypeSymbol type,
        Compilation compilation,
        out ITypeSymbol inputType,
        out ITypeSymbol outputType)
    {
        inputType = null!;
        outputType = null!;
        if (type is not INamedTypeSymbol { TypeArguments.Length: 2 } named ||
            compilation.GetTypeByMetadataName(MergeableIrContractNames.IRFunc) is not { } expected ||
            !SymbolEqualityComparer.Default.Equals(named.OriginalDefinition, expected))
        {
            return false;
        }

        inputType = named.TypeArguments[0];
        outputType = named.TypeArguments[1];
        return true;
    }
}
