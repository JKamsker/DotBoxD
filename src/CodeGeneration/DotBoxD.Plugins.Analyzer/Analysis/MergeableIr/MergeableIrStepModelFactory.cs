using DotBoxD.Plugins.Analyzer.Analysis.HookChains;
using DotBoxD.Plugins.Analyzer.Analysis.InvokeAsync;
using DotBoxD.Plugins.Analyzer.Analysis.Lowering;
using DotBoxD.Plugins.Analyzer.Analysis.Lowering.Expressions;
using DotBoxD.Plugins.Analyzer.Analysis.Rpc;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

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

            var receiverType = ReceiverType(invocation, context.SemanticModel, cancellationToken)
                ?? throw new NotSupportedException("the marked method must be called on an instance receiver.");
            var typeContext = MergeableIrTypeSupport.GenericTypeContext.Create(receiverType);
            MergeableIrTypeSupport.EnsureNameableTypes(call, typeContext);
            return new MergeableIrStepCreateResult(
                Create(invocation, context.SemanticModel, call, receiverType, typeContext, cancellationToken),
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

    private static MergeableIrStepModel Create(
        InvocationExpressionSyntax invocation,
        SemanticModel model,
        MergeableIrMarkedLoweringCall call,
        INamedTypeSymbol receiverType,
        MergeableIrTypeSupport.GenericTypeContext typeContext,
        CancellationToken cancellationToken)
    {
        if (call.Argument.Expression is not LambdaExpressionSyntax { ExpressionBody: { } body } lambda)
        {
            throw new NotSupportedException("the marked argument must be an expression-bodied lambda.");
        }

        var parameterName = LambdaParameterName(lambda);
        var inputType = call.InputType;
        var inputTypeSource = SandboxTypeSourceEmitter.TryEmit(inputType)
            ?? MergeableIrTypeSupport.GenericSandboxTypeSource(inputType, typeContext.Map)
            ?? throw new NotSupportedException("the input type is not wire-eligible.");
        var inputTag = SandboxTypeSourceEmitter.TryEmit(inputType) is not null
            ? SandboxTypeSourceEmitter.ManifestTag(inputType)
            : DotBoxDGenerationNames.ManifestTypes.Record;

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

        var outputTag = OutputTag(call.Kind, call.OutputType, typeContext.Map);
        var irFuncType = IRFuncType(call, typeContext.Map);
        var generatedAttributeSource = ExperimentalAttributeSource.FromCallWithSharedSupportedPlatform(
            CalledMethod(call, model, receiverType),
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
            typeContext,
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
            typeContext.TypeParameters,
            typeContext.TypeParameterConstraints,
            interception);
    }

    private static MergeableIrStepInterception Interception(
        InvocationExpressionSyntax invocation,
        SemanticModel model,
        MergeableIrMarkedLoweringCall call,
        MergeableIrTypeSupport.GenericTypeContext typeContext,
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
            MergeableIrTypeSupport.RewriteType(method.ContainingType, typeContext.Map),
            MergeableIrTypeSupport.RewriteType(call.Parameter.Type, typeContext.Map),
            MergeableIrTypeSupport.RewriteType(method.ReturnType, typeContext.Map),
            InvokeAsyncSourceIdentifier.Escape(method.Name),
            MethodTypeArguments(method),
            stepFullName,
            typeContext.TypeParameters,
            typeContext.TypeParameterConstraints,
            typeContext.TypeArguments,
            call.InterceptionKind,
            call.Parameter.Name,
            call.IRParameter?.Name,
            IRFuncType(call, typeContext.Map));
    }

    // The method that the interceptor calls: the step overload, or the marked method with its IR argument.
    private static IMethodSymbol CalledMethod(
        MergeableIrMarkedLoweringCall call,
        SemanticModel model,
        INamedTypeSymbol receiverType)
    {
        var method = call.Method;
        if (call.InterceptionKind == MergeableIrInterceptionKind.LoweredPipelineStepOverload)
        {
            return MergeableIrStepOverloadResolver.FindCompatibleOverload(method, receiverType, model)
                ?? throw new NotSupportedException(
                    $"receiver type '{method.ContainingType.Name}' must expose a compatible '{method.Name}(LoweredPipelineStep)' overload.");
        }

        if (!model.Compilation.IsSymbolAccessibleWithin(method, model.Compilation.Assembly))
        {
            throw new NotSupportedException($"method '{method.Name}' must be accessible from the generated interceptor.");
        }

        return MergeableIrErrorObsoleteTypeValidator.IsErrorObsolete(method, model.Compilation)
            ? throw new NotSupportedException($"method '{method.Name}' is marked [Obsolete(..., error: true)].")
            : method;
    }

    private static string? IRFuncType(
        MergeableIrMarkedLoweringCall call,
        IReadOnlyDictionary<ISymbol, string> substitution)
    {
        if (call.InterceptionKind != MergeableIrInterceptionKind.IRFuncParameter)
        {
            return null;
        }

        return MergeableIrContractNames.GlobalIRFunc +
               "<" +
               MergeableIrTypeSupport.RewriteType(call.InputType, substitution) +
               ", " +
               MergeableIrTypeSupport.RewriteType(call.OutputType, substitution) +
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

    private static string OutputTag(
        MergeableIrLoweredStepKind kind,
        ITypeSymbol outputType,
        IReadOnlyDictionary<ISymbol, string> substitution)
        => kind == MergeableIrLoweredStepKind.Filter
            ? DotBoxDGenerationNames.ManifestTypes.Bool
            : SandboxTypeSourceEmitter.TryEmit(outputType) is not null
                ? SandboxTypeSourceEmitter.ManifestTag(outputType)
                : substitution.ContainsKey(outputType)
                    ? DotBoxDGenerationNames.ManifestTypes.Record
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
    {
        if (invocation.Expression is MemberAccessExpressionSyntax member &&
            model.GetTypeInfo(member.Expression, cancellationToken).Type is INamedTypeSymbol receiver)
        {
            return receiver;
        }

        return model.GetOperation(invocation, cancellationToken) is IInvocationOperation { Instance.Type: INamedTypeSymbol implicitReceiver }
            ? implicitReceiver
            : null;
    }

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
