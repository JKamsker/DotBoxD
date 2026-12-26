using DotBoxD.Plugins.Analyzer.Analysis.HookChains;
using DotBoxD.Plugins.Analyzer.Analysis.InvokeAsync;
using DotBoxD.Plugins.Analyzer.Analysis.Lowering;
using DotBoxD.Plugins.Analyzer.Analysis.Lowering.Expressions;
using DotBoxD.Plugins.Analyzer.Analysis.Rpc;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace DotBoxD.Plugins.Analyzer.Analysis.MergeableIr;

internal static class MergeableIrStepModelFactory
{
    private const string CurrentValueName = "$dotboxd.current";

    public static MergeableIrStepCreateResult? Create(
        GeneratorSyntaxContext context,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (context.Node is not InvocationExpressionSyntax invocation)
        {
            return null;
        }

        // TryRead throws NotSupportedException for malformed *marked* calls (wrong delegate type,
        // filter not returning bool, out-of-range kind). Keep it inside the try so those surface as a
        // PluginKernelDiagnostic instead of escaping and crashing the incremental generator.
        try
        {
            if (MergeableIrMarkedCallReader.TryRead(invocation, context.SemanticModel, cancellationToken) is not { } call)
            {
                return null;
            }

            if (MergeableIrErrorObsoleteTypeValidator.TryGetUnsupportedTypeName(
                    call,
                    context.SemanticModel.Compilation) is { } typeName)
            {
                throw new NotSupportedException(
                    $"type '{typeName}' is marked [Obsolete(..., error: true)]; generated mergeable IR source cannot reference compiler-error obsolete types.");
            }

            EnsureNameableTypes(call);
            return new MergeableIrStepCreateResult(
                Create(invocation, context.SemanticModel, call, cancellationToken),
                null);
        }
        catch (NotSupportedException ex)
        {
            return new MergeableIrStepCreateResult(
                    null,
                    new PluginKernelDiagnostic(
                    "mergeable IR step could not be lowered: " + ex.Message,
                    PluginDiagnosticLocation.From(invocation.GetLocation())));
        }
    }

    private static void EnsureNameableTypes(MergeableIrMarkedLoweringCall call)
    {
        if (call.Method.ContainingType.IsValueType)
        {
            throw new NotSupportedException("a struct receiver cannot be intercepted; use a class or interface pipeline.");
        }

        ITypeSymbol[] named =
            [call.InputType, call.OutputType, call.Method.ContainingType, call.Method.ReturnType, .. call.Method.TypeArguments];
        foreach (var type in named)
        {
            if (ContainsTypeParameter(type))
            {
                throw new NotSupportedException(
                    $"type '{type.ToDisplayString()}' uses a type parameter of the caller; generated mergeable IR source cannot name it.");
            }

            RpcGeneratedClientAccessibility.EnsureAccessible(type, $"type '{type.ToDisplayString()}'");
        }
    }

    private static bool ContainsTypeParameter(ITypeSymbol? type)
        => type switch
        {
            ITypeParameterSymbol => true,
            IArrayTypeSymbol array => ContainsTypeParameter(array.ElementType),
            INamedTypeSymbol named => named.TypeArguments.Any(ContainsTypeParameter) || ContainsTypeParameter(named.ContainingType),
            _ => false
        };

    private static MergeableIrStepModel Create(
        InvocationExpressionSyntax invocation,
        SemanticModel model,
        MergeableIrMarkedLoweringCall call,
        CancellationToken cancellationToken)
    {
        if (call.Argument.Expression is not LambdaExpressionSyntax { ExpressionBody: { } body } lambda)
        {
            throw new NotSupportedException("the marked argument must be an expression-bodied lambda.");
        }

        var parameterName = LambdaParameterName(lambda);
        var inputType = call.InputType;
        var inputTypeSource = SandboxTypeSourceEmitter.TryEmit(inputType)
            ?? throw new NotSupportedException("the input type is not wire-eligible.");
        var inputTag = SandboxTypeSourceEmitter.ManifestTag(inputType);

        // An anonymous-type projection (e.g. Select(e => new { e.TargetId })) has no C#-nameable type, so its
        // display string cannot be emitted as interceptor source. Reject it as a diagnostic instead of
        // generating code that fails to compile.
        if (call.OutputType.IsAnonymousType)
        {
            throw new NotSupportedException(
                "anonymous-type projections are not supported; project to a named type so the generated interceptor can name it.");
        }

        if (call.InterceptionKind == MergeableIrInterceptionKind.IRFuncParameter &&
            call.InputType.IsAnonymousType)
        {
            throw new NotSupportedException(
                "anonymous input types are not supported; use a named input type so the generated IRFunc can name it.");
        }

        var outputTag = OutputTag(call.Kind, call.OutputType);
        var irFuncType = IRFuncType(call);
        var receiverType = ReceiverType(invocation, model, cancellationToken)
            ?? throw new NotSupportedException("the marked method must be called on an instance receiver.");
        var generatedAttributeSource = ExperimentalAttributeSource.FromCallWithSharedSupportedPlatform(
            CalledMethod(call, model),
            receiverType,
            call.InputType,
            call.OutputType);
        var capabilities = new SortedSet<string>(StringComparer.Ordinal);
        var effects = new SortedSet<string>(StringComparer.Ordinal);

        var current = new DotBoxDExpressionModel(
            $"{DotBoxDGenerationNames.Helpers.Var}({LiteralReader.StringLiteral(CurrentValueName)})",
            inputTag,
            false);
        var loweringContext = new DotBoxDExpressionLoweringContext(
            eventParameterName: string.Empty,
            eventProperties: default,
            liveSettings: default,
            model,
            cancellationToken,
            projectedElementName: parameterName,
            projectedElement: current,
            projectedElementType: inputType,
            capabilities: capabilities,
            effects: effects);
        var value = DotBoxDExpressionModelFactory.Create(body, loweringContext);
        ValidateOutput(call.Kind, outputTag, value);

        var id = MergeableIrStepIdentity.Compute(invocation);
        var ns = HookChainIdentity.Namespace(invocation);
        var className = "LoweredPipelineStep_" + id;
        var fullName = string.IsNullOrEmpty(ns)
            ? DotBoxDGenerationNames.TypeNames.GlobalPrefix + className
            : DotBoxDGenerationNames.TypeNames.GlobalPrefix + ns + "." + className;

        var interception = Interception(
            invocation,
            model,
            call,
            fullName,
            generatedAttributeSource,
            cancellationToken);
        return new MergeableIrStepModel(
            HintName(ns, className),
            ns,
            className,
            call.Kind.ToString(),
            inputTag,
            outputTag,
            irFuncType,
            generatedAttributeSource,
            MergeableIrClsCompliance.IsEnabled(model.Compilation),
            $"new {DotBoxDGenerationNames.TypeNames.GlobalParameter}({LiteralReader.StringLiteral(CurrentValueName)}, {inputTypeSource})",
            value.Source,
            EquatableArray<string>.FromOwned([.. capabilities]),
            EquatableArray<string>.FromOwned([.. effects]),
            interception);
    }

    private static MergeableIrStepInterception Interception(
        InvocationExpressionSyntax invocation,
        SemanticModel model,
        MergeableIrMarkedLoweringCall call,
        string stepFullName,
        string generatedAttributeSource,
        CancellationToken cancellationToken)
    {
        var location = model.GetInterceptableLocation(invocation, cancellationToken)
            ?? throw new NotSupportedException("the call site is not interceptable.");
        var method = call.Method;
        return new MergeableIrStepInterception(
            location.GetInterceptsLocationAttributeSyntax(),
            generatedAttributeSource,
            MergeableIrContractNames.TypeSource(method.ContainingType),
            MergeableIrContractNames.TypeSource(call.Parameter.Type),
            MergeableIrContractNames.TypeSource(method.ReturnType),
            InvokeAsyncSourceIdentifier.Escape(method.Name),
            MethodTypeArguments(method),
            stepFullName,
            call.InterceptionKind,
            call.Parameter.Name,
            ParameterRefKindSource(call.Parameter.RefKind),
            call.IRParameter?.Name,
            call.IRParameter is { } irParameter ? ParameterRefKindSource(irParameter.RefKind) : null,
            IRFuncType(call));
    }

    private static string ParameterRefKindSource(RefKind refKind)
        => refKind switch
        {
            RefKind.None => string.Empty,
            RefKind.In => "in ",
            RefKind.Ref => "ref ",
            RefKind.Out => "out ",
            _ => throw new NotSupportedException($"parameter passing mode '{refKind}' is not supported.")
        };

    // The method that the interceptor calls: the step overload, or the marked method with its IR argument.
    private static IMethodSymbol CalledMethod(MergeableIrMarkedLoweringCall call, SemanticModel model)
    {
        var method = call.Method;
        if (call.InterceptionKind == MergeableIrInterceptionKind.LoweredPipelineStepOverload)
        {
            return MergeableIrStepOverloadResolver.FindCompatibleOverload(method, model)
                ?? throw new NotSupportedException(
                    $"receiver type '{method.ContainingType.Name}' must expose a compatible '{method.Name}(LoweredPipelineStep)' overload.");
        }

        return MergeableIrErrorObsoleteTypeValidator.IsErrorObsolete(method, model.Compilation)
            ? throw new NotSupportedException($"method '{method.Name}' is marked [Obsolete(..., error: true)].")
            : method;
    }

    private static string? IRFuncType(MergeableIrMarkedLoweringCall call)
    {
        if (call.InterceptionKind != MergeableIrInterceptionKind.IRFuncParameter)
        {
            return null;
        }

        return MergeableIrContractNames.GlobalIRFunc +
               "<" +
               MergeableIrContractNames.TypeSource(call.InputType) +
               ", " +
               MergeableIrContractNames.TypeSource(call.OutputType) +
               ">";
    }

    private static string LambdaParameterName(LambdaExpressionSyntax lambda)
        => lambda switch
        {
            SimpleLambdaExpressionSyntax simple => simple.Parameter.Identifier.ValueText,
            ParenthesizedLambdaExpressionSyntax { ParameterList.Parameters.Count: 1 } parenthesized =>
                parenthesized.ParameterList.Parameters[0].Identifier.ValueText,
            _ => throw new NotSupportedException("the lambda must have exactly one parameter.")
        };

    private static string OutputTag(MergeableIrLoweredStepKind kind, ITypeSymbol outputType)
        => kind == MergeableIrLoweredStepKind.Filter
            ? DotBoxDGenerationNames.ManifestTypes.Bool
            : SandboxTypeSourceEmitter.ManifestTag(outputType);

    private static void ValidateOutput(
        MergeableIrLoweredStepKind kind,
        string outputTag,
        DotBoxDExpressionModel value)
    {
        if (kind == MergeableIrLoweredStepKind.Filter &&
            !string.Equals(value.Type, DotBoxDGenerationNames.ManifestTypes.Bool, StringComparison.Ordinal))
        {
            throw new NotSupportedException("filter expressions must lower to bool.");
        }

        if (kind == MergeableIrLoweredStepKind.Projection &&
            string.Equals(outputTag, DotBoxDGenerationNames.ManifestTypes.Unsupported, StringComparison.Ordinal))
        {
            throw new NotSupportedException("the projection output type is not wire-eligible.");
        }
    }

    private static INamedTypeSymbol? ReceiverType(
        InvocationExpressionSyntax invocation,
        SemanticModel model,
        CancellationToken cancellationToken)
        => invocation.Expression is MemberAccessExpressionSyntax member &&
           model.GetTypeInfo(member.Expression, cancellationToken).Type is INamedTypeSymbol receiver
            ? receiver
            : null;

    private static string MethodTypeArguments(IMethodSymbol method)
    {
        if (!method.IsGenericMethod)
        {
            return string.Empty;
        }

        return "<" + string.Join(", ", method.TypeArguments.Select(MergeableIrContractNames.TypeSource)) + ">";
    }

    private static string HintName(string ns, string className)
        => string.IsNullOrEmpty(ns)
            ? className + ".g.cs"
            : ns.Replace(DotBoxDGenerationNames.CSharpIdentifiers.EscapePrefix, string.Empty) + "." + className + ".g.cs";

}
