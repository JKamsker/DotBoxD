using DotBoxD.Plugins.Analyzer.Analysis.Lowering;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace DotBoxD.Plugins.Analyzer.Analysis.HookChains;

/// <summary>Tells a <c>Select</c> that is one expression from one that needs statements, and reads its type.</summary>
internal static class HookChainStageBody
{
    /// <summary>
    /// True when the lambda has a statement body or awaits. Those are lowered as statements; every other lambda
    /// keeps the single-expression lowering.
    /// </summary>
    public static bool NeedsStatements(
        LambdaExpressionSyntax lambda,
        SemanticModel model,
        CancellationToken cancellationToken)
        => lambda.ExpressionBody is not { } body ||
           lambda.AsyncKeyword.IsKind(SyntaxKind.AsyncKeyword) ||
           IsValueTask(model.GetTypeInfo(body, cancellationToken).Type);

    /// <summary>
    /// The type a <c>Select</c> hands to the next stage, or null when an expression's type is unknown. A statement
    /// body that cannot be lowered throws, with the reason.
    /// </summary>
    public static ITypeSymbol? ProjectedType(
        HookChainStage stage,
        ITypeSymbol inputType,
        SemanticModel model,
        CancellationToken cancellationToken)
    {
        if (NeedsStatements(stage.Lambda, model, cancellationToken))
        {
            return HookChainBlockStageBinder.Bind(stage, inputType, model, cancellationToken).OutputType;
        }

        var typeInfo = model.GetTypeInfo(stage.Lambda.ExpressionBody!, cancellationToken);
        return typeInfo.ConvertedType ?? typeInfo.Type;
    }

    public static bool IsValueTask(ITypeSymbol? type)
        => type is { Name: "ValueTask" } && DotBoxDTypeNameReader.TryUnwrapTaskLike(type, out _);
}
