using DotBoxD.Plugins.Analyzer.Analysis.Lowering;
using DotBoxD.Plugins.Analyzer.Analysis.Lowering.Expressions;
using DotBoxD.Plugins.Analyzer.Analysis.MergeableIr;
using DotBoxD.Plugins.Analyzer.Analysis.Rpc;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace DotBoxD.Plugins.Analyzer.Analysis.HookChains;

internal static class HookChainStageIrFactory
{
    private const string CurrentValueName = "$dotboxd.current";
    private const string StageValueName = "$dotboxd.value";

    public static EquatableArray<HookChainStageIrModel> Create(
        InvocationExpressionSyntax terminalInvocation,
        IReadOnlyList<HookChainStage> stages,
        INamedTypeSymbol eventType,
        GeneratedRemoteHookChainKind? generatedRemoteKind,
        string? generatedRemoteServerContextTypeFullName,
        SemanticModel model,
        CancellationToken cancellationToken)
    {
        if (stages.Count == 0)
        {
            return default;
        }

        var results = new List<HookChainStageIrModel>(stages.Count);
        ITypeSymbol currentType = eventType;
        var receiverIsStage = false;
        for (var i = 0; i < stages.Count; i++)
        {
            var stage = stages[i];
            if (TryCreate(
                    terminalInvocation,
                    stage,
                    currentType,
                    eventType,
                    generatedRemoteKind,
                    generatedRemoteServerContextTypeFullName,
                    receiverIsStage,
                    model,
                    cancellationToken) is { } lowered)
            {
                results.Add(lowered);
            }

            if (stage.IsSelect)
            {
                if (!HookChainStageIrOutputFactory.TryOutputType(
                        stage, currentType, model, cancellationToken, out currentType))
                {
                    break;
                }

                receiverIsStage = true;
            }
        }

        return EquatableArray<HookChainStageIrModel>.FromOwned([.. results]);
    }

    private static HookChainStageIrModel? TryCreate(
        InvocationExpressionSyntax terminalInvocation,
        HookChainStage stage,
        ITypeSymbol inputType,
        INamedTypeSymbol eventType,
        GeneratedRemoteHookChainKind? generatedRemoteKind,
        string? generatedRemoteServerContextTypeFullName,
        bool receiverIsStage,
        SemanticModel model,
        CancellationToken cancellationToken)
    {
        try
        {
            return Create(
                terminalInvocation,
                stage,
                inputType,
                eventType,
                generatedRemoteKind,
                generatedRemoteServerContextTypeFullName,
                receiverIsStage,
                model,
                cancellationToken);
        }
        catch (NotSupportedException)
        {
            return null;
        }
    }

    private static HookChainStageIrModel Create(
        InvocationExpressionSyntax terminalInvocation,
        HookChainStage stage,
        ITypeSymbol inputType,
        INamedTypeSymbol eventType,
        GeneratedRemoteHookChainKind? generatedRemoteKind,
        string? generatedRemoteServerContextTypeFullName,
        bool receiverIsStage,
        SemanticModel model,
        CancellationToken cancellationToken)
    {
        var inputTypeSource = SandboxTypeSourceEmitter.TryEmit(inputType)
            ?? throw new NotSupportedException("the stage input type is not wire-eligible.");
        var inputTag = SandboxTypeSourceEmitter.ManifestTag(inputType);
        var capabilities = new SortedSet<string>(StringComparer.Ordinal);
        var effects = new SortedSet<string>(StringComparer.Ordinal);
        var body = stage.IsSelect && HookChainStageBody.NeedsStatements(stage.Lambda, model, cancellationToken)
            ? StatementBody(stage, inputType, eventType, model, capabilities, effects, cancellationToken)
            : ExpressionBody(stage, inputType, inputTag, eventType, model, capabilities, effects, cancellationToken);
        var outputShape = HookChainStageIrOutputFactory.OutputShape(
            stage, inputType, body.Value, model, cancellationToken);
        Validate(stage, body.Value, outputShape.Tag);
        HookChainStageIrOutputFactory.TryOutputType(stage, inputType, model, cancellationToken, out var outputType);
        var generatedAttributeSource = ExperimentalAttributeSource.FromTypes(inputType, outputType, body.ContextType);

        var ns = HookChainIdentity.Namespace(terminalInvocation);
        var className = "HookChainStageStep_" + MergeableIrStepIdentity.Compute(stage.Invocation);
        var fullName = string.IsNullOrEmpty(ns)
            ? DotBoxDGenerationNames.TypeNames.GlobalPrefix + className
            : DotBoxDGenerationNames.TypeNames.GlobalPrefix + ns + "." + className;
        var signature = HookChainStageIrSignatureFactory.Create(
            stage,
            inputType,
            outputShape.FullName,
            body.ReturnsValueTask,
            eventType,
            generatedRemoteKind,
            generatedRemoteServerContextTypeFullName,
            receiverIsStage,
            model,
            cancellationToken);

        return new HookChainStageIrModel(
            HintName(ns, className),
            ns,
            className,
            stage.IsSelect ? "Projection" : "Filter",
            inputTag,
            outputShape.Tag,
            signature.IRFuncType,
            signature.TypeParameters,
            generatedAttributeSource,
            $"new {DotBoxDGenerationNames.TypeNames.GlobalParameter}({LiteralReader.StringLiteral(CurrentValueName)}, {inputTypeSource})",
            body.PrefixSource,
            body.Value.Source,
            EquatableArray<string>.FromOwned([.. capabilities]),
            EquatableArray<string>.FromOwned([.. effects]),
            Interception(stage, model, fullName, signature, generatedAttributeSource, cancellationToken));
    }

    private static StageBody StatementBody(
        HookChainStage stage,
        ITypeSymbol inputType,
        INamedTypeSymbol eventType,
        SemanticModel model,
        ICollection<string> capabilities,
        ICollection<string> effects,
        CancellationToken cancellationToken)
    {
        var bound = HookChainBlockStageBinder.Bind(stage, inputType, model, cancellationToken);
        var properties = SymbolEqualityComparer.Default.Equals(inputType, eventType)
            ? PluginSymbolReader.EventProperties(eventType, model.Compilation)
            : default;
        var prefix = HookChainBlockStageLowerer.Lower(
            bound,
            new HookChainBlockInput(CurrentValueName, properties),
            StageValueName,
            capabilities,
            effects,
            cancellationToken);
        var value = DotBoxDStatementBodyModelFactory.Variable(
            StageValueName, SandboxTypeSourceEmitter.ManifestTag(bound.OutputType));
        return new StageBody(prefix.Source, value, bound.ContextType, bound.ReturnsValueTask);
    }

    private static StageBody ExpressionBody(
        HookChainStage stage,
        ITypeSymbol inputType,
        string inputTag,
        INamedTypeSymbol eventType,
        SemanticModel model,
        ICollection<string> capabilities,
        ICollection<string> effects,
        CancellationToken cancellationToken)
    {
        var (elementParam, contextParam) = HookChainStageIrOutputFactory.LambdaParameters(stage.Lambda);
        if (elementParam is null || stage.Lambda.ExpressionBody is not { } expression)
        {
            throw new NotSupportedException();
        }

        var serverContextType = contextParam is null
            ? null
            : HookChainStageIrOutputFactory.LambdaParameterType(stage.Lambda, contextParam, model, cancellationToken);
        var context = new DotBoxDExpressionLoweringContext(
            eventParameterName: string.Empty,
            eventProperties: default,
            liveSettings: default,
            model,
            cancellationToken,
            projectedElementName: elementParam,
            projectedElement: DotBoxDStatementBodyModelFactory.Variable(CurrentValueName, inputTag),
            projectedElementType: inputType,
            rootElementType: eventType,
            serverContextParameterName: contextParam,
            serverContextType: serverContextType,
            capabilities: capabilities,
            effects: effects);
        var value = DotBoxDExpressionModelFactory.Create(expression, context);
        return new StageBody(string.Empty, value, serverContextType, ReturnsValueTask: false);
    }

    private static void Validate(HookChainStage stage, DotBoxDExpressionModel value, string outputTag)
    {
        if (!stage.IsSelect && !string.Equals(value.Type, DotBoxDGenerationNames.ManifestTypes.Bool, StringComparison.Ordinal))
        {
            throw new NotSupportedException("filter expressions must lower to bool.");
        }

        if (stage.IsSelect &&
            string.Equals(outputTag, DotBoxDGenerationNames.ManifestTypes.Unsupported, StringComparison.Ordinal))
        {
            throw new NotSupportedException("the projection output type is not wire-eligible.");
        }
    }

    private static HookChainStageIrInterception Interception(
        HookChainStage stage,
        SemanticModel model,
        string stepFullName,
        HookChainStageIrSignature signature,
        string generatedAttributeSource,
        CancellationToken cancellationToken)
    {
        var location = model.GetInterceptableLocation(stage.Invocation, cancellationToken)
            ?? throw new NotSupportedException("the stage call site is not interceptable.");
        return new HookChainStageIrInterception(
            location.GetInterceptsLocationAttributeSyntax(),
            generatedAttributeSource,
            signature.ReceiverType,
            signature.DelegateType,
            signature.ReturnType,
            signature.MethodName,
            signature.MethodTypeArguments,
            stepFullName,
            signature.TypeParameters,
            signature.TypeArguments,
            signature.SourceParameterName,
            signature.IRParameterName,
            signature.IRFuncType);
    }

    private static string HintName(string ns, string className)
        => string.IsNullOrEmpty(ns)
            ? className + ".g.cs"
            : ns.Replace(DotBoxDGenerationNames.CSharpIdentifiers.EscapePrefix, string.Empty) + "." + className + ".g.cs";

    private sealed record StageBody(
        string PrefixSource,
        DotBoxDExpressionModel Value,
        ITypeSymbol? ContextType,
        bool ReturnsValueTask);
}
