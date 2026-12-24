using DotBoxD.Plugins.Analyzer.Analysis.Rpc;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace DotBoxD.Plugins.Analyzer.Analysis.HookChains;

/// <summary>What a <c>Select</c>'s statement body may not do, checked before it is lowered.</summary>
internal static class HookChainBlockStageRules
{
    public static void Validate(HookChainBoundBlock stage, CancellationToken cancellationToken)
    {
        // The stage's value flows on into the next stage, so the body has one way out: its last statement.
        var returns = stage.Block.DescendantNodes().OfType<ReturnStatementSyntax>().ToArray();
        if (returns.Length != 1 || returns[0] != stage.Block.Statements[stage.Block.Statements.Count - 1])
        {
            throw new NotSupportedException(
                "a Select with statements must return once, as its last statement; keep the result in a local until then.");
        }

        foreach (var identifier in stage.Block.DescendantNodes().OfType<IdentifierNameSyntax>())
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (IsNameOnly(identifier, stage.Model, cancellationToken))
            {
                continue;
            }

            var symbol = stage.Model.GetSymbolInfo(identifier, cancellationToken).Symbol;
            if (symbol is ILocalSymbol { IsConst: false } or IParameterSymbol && !IsDeclaredByStage(symbol, stage.Block))
            {
                throw new NotSupportedException(
                    $"a Select runs on the server and cannot capture '{identifier.Identifier.ValueText}'; use a constant.");
            }
        }

        RequireAwaitedCalls(stage, cancellationToken);
        RpcLocalCollectionAliasValidator.Validate(stage.Block, stage.Model, cancellationToken, valueBoundary: true);
    }

    /// <summary>True for an identifier that is never read: an argument's name, or anything inside <c>nameof</c>.</summary>
    public static bool IsNameOnly(IdentifierNameSyntax identifier, SemanticModel model, CancellationToken cancellationToken)
        => identifier.Parent is NameColonSyntax ||
           identifier.Ancestors().OfType<InvocationExpressionSyntax>().Any(
               call => model.GetConstantValue(call, cancellationToken).HasValue);

    // The server completes every call before the next statement, so a call that is not awaited would behave differently
    // there. Only a Select that returns the call itself may leave the await out.
    private static void RequireAwaitedCalls(HookChainBoundBlock stage, CancellationToken cancellationToken)
    {
        foreach (var call in stage.Block.DescendantNodes().OfType<InvocationExpressionSyntax>())
        {
            var parent = call.Parent;
            while (parent is ParenthesizedExpressionSyntax)
            {
                parent = parent.Parent;
            }

            if (parent is not (AwaitExpressionSyntax or MemberAccessExpressionSyntax or ReturnStatementSyntax) &&
                stage.Model.GetTypeInfo(call, cancellationToken).Type is { Name: "Task" or "ValueTask" } type &&
                type.ContainingNamespace.ToDisplayString() == "System.Threading.Tasks")
            {
                throw new NotSupportedException($"a Select must await '{call}'; write it as async (e, ctx) => ….");
            }
        }
    }

    private static bool IsDeclaredByStage(ISymbol symbol, BlockSyntax block)
        => symbol.Locations.Length > 0 &&
           symbol.Locations[0].SourceTree == block.SyntaxTree &&
           block.Parent!.Span.Contains(symbol.Locations[0].SourceSpan);
}
