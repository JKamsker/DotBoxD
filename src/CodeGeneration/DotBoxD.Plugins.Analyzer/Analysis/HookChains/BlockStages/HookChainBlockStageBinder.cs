using System.Text;
using DotBoxD.Plugins.Analyzer.Analysis.Lowering;
using DotBoxD.Plugins.Analyzer.Analysis.Lowering.Expressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace DotBoxD.Plugins.Analyzer.Analysis.HookChains;

/// <summary>A <c>Select</c> body whose names and types are known, ready to be lowered.</summary>
internal sealed record HookChainBoundBlock(
    BlockSyntax Block,
    SemanticModel Model,
    string Element,
    string? Context,
    ITypeSymbol? ContextType,
    ITypeSymbol InputType,
    ITypeSymbol OutputType,
    bool ReturnsValueTask);

/// <summary>
/// Binds a <c>Select</c>'s statement body. On a generated plugin server the compiler does not know the lambda's
/// parameters or the context's <c>World</c> while the generator runs, because the same generator writes them. The
/// body is then bound once more on the side, as the same lambda with its parameter types spelled out.
/// </summary>
internal static class HookChainBlockStageBinder
{
    private const string WorldMember = "World";
    private const string WorldParameter = "__sir_world";

    public static HookChainBoundBlock Bind(
        HookChainStage stage,
        ITypeSymbol inputType,
        SemanticModel model,
        CancellationToken cancellationToken)
    {
        var (element, context) = HookChainStageLambdaReader.Parameters(stage.Lambda);
        if (element is null)
        {
            throw new NotSupportedException("a Select lambda takes the element, or the element and the context.");
        }

        var contextType = HookChainStageLambdaReader.ContextType(stage.Lambda, context, model, cancellationToken);
        var worldType = GeneratedWorldType(contextType, model.Compilation);
        var lambda = stage.Lambda;
        var bound = model;
        if (worldType is not null || lambda.Block is null || !ParametersAreKnown(lambda, model, cancellationToken))
        {
            var original = lambda;
            (lambda, bound) = BindOnTheSide(original, Source(returnType: null), model);
            if (ExplicitOutputType(stage, model, cancellationToken) is { } explicitType)
            {
                // Select<long>(…) decides what the lambda returns, so that its value is converted as at the call site.
                var isTask = original.AsyncKeyword.IsKind(SyntaxKind.AsyncKeyword) ||
                    HookChainStageBody.IsValueTask(ReturnType(lambda, bound, cancellationToken));
                (lambda, bound) = BindOnTheSide(
                    original,
                    Source(isTask ? DotBoxDGenerationNames.TypeNames.GlobalValueTask + "<" + explicitType + ">" : explicitType),
                    model);
            }

            string Source(string? returnType)
                => LambdaSource(original, returnType, element, context, inputType, contextType, worldType);
        }

        var returnType = ReturnType(lambda, bound, cancellationToken);
        var isAsync = lambda.AsyncKeyword.IsKind(SyntaxKind.AsyncKeyword);
        return new HookChainBoundBlock(
            lambda.Block!,
            bound,
            element,
            context,
            contextType,
            inputType,
            OutputType(returnType, isAsync, context is not null),
            isAsync || HookChainStageBody.IsValueTask(returnType));
    }

    private static ITypeSymbol? ReturnType(LambdaExpressionSyntax lambda, SemanticModel model, CancellationToken cancellationToken)
        => (model.GetSymbolInfo(lambda, cancellationToken).Symbol as IMethodSymbol)?.ReturnType;

    private static string? ExplicitOutputType(HookChainStage stage, SemanticModel model, CancellationToken cancellationToken)
        => stage.Invocation.Expression is MemberAccessExpressionSyntax { Name: GenericNameSyntax select } &&
           model.GetTypeInfo(select.TypeArgumentList.Arguments[0], cancellationToken).Type is { TypeKind: not TypeKind.Error } type
            ? type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)
            : null;

    private static ITypeSymbol OutputType(ITypeSymbol? returnType, bool isAsync, bool hasContext)
    {
        if (isAsync && !hasContext)
        {
            throw new NotSupportedException("an async Select takes the element and the context: async (e, ctx) => ….");
        }

        if (returnType is null or { TypeKind: TypeKind.Error } or { SpecialType: SpecialType.System_Void })
        {
            throw new NotSupportedException("the type the Select returns could not be resolved.");
        }

        if (!DotBoxDTypeNameReader.TryUnwrapTaskLike(returnType, out var output))
        {
            return returnType;
        }

        return isAsync || HookChainStageBody.IsValueTask(returnType)
            ? output
            : throw new NotSupportedException("a Select that returns a Task must be async, or return a ValueTask.");
    }

    // The world type when the context's World property is generator output, so only its declaration is known here.
    private static ITypeSymbol? GeneratedWorldType(ITypeSymbol? contextType, Compilation compilation)
    {
        for (var type = contextType; type is not null; type = type.BaseType)
        {
            if (!type.GetMembers(WorldMember).IsEmpty)
            {
                return null;
            }
        }

        return GeneratedContextWorldResolver.Resolve(contextType, compilation);
    }

    private static bool ParametersAreKnown(
        LambdaExpressionSyntax lambda,
        SemanticModel model,
        CancellationToken cancellationToken)
        => model.GetSymbolInfo(lambda, cancellationToken).Symbol is IMethodSymbol method &&
           method.Parameters.All(static parameter => parameter.Type.TypeKind != TypeKind.Error);

    private static string LambdaSource(
        LambdaExpressionSyntax lambda,
        string? returnType,
        string element,
        string? context,
        ITypeSymbol inputType,
        ITypeSymbol? contextType,
        ITypeSymbol? worldType)
    {
        var builder = new StringBuilder();
        builder.Append(lambda.AsyncKeyword.IsKind(SyntaxKind.AsyncKeyword) ? "async " : string.Empty)
            .Append(returnType).Append(" (");
        AppendParameter(builder, inputType, element);
        if (context is not null)
        {
            builder.Append(", ");
            AppendParameter(builder, contextType, context);
        }

        SyntaxNode body = lambda.Body;
        if (worldType is not null)
        {
            builder.Append(", ");
            AppendParameter(builder, worldType, WorldParameter);
            body = new WorldRewriter(context!).Visit(body);
        }

        builder.Append(") => ");
        if (lambda.Block is null)
        {
            return builder.Append("{ return ").Append(body.ToFullString()).Append("; }").ToString();
        }

        return builder.Append(body.ToFullString()).ToString();
    }

    private static void AppendParameter(StringBuilder builder, ITypeSymbol? type, string name)
    {
        if (type is { CanBeReferencedByName: false, TypeKind: not TypeKind.Array })
        {
            throw new NotSupportedException(
                "a Select with statements cannot follow one that returns an anonymous type here; return a named record.");
        }

        builder.Append(type?.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) ?? "object")
            .Append(name == "_" ? " " : " @").Append(name);
    }

    private static (LambdaExpressionSyntax Lambda, SemanticModel Model) BindOnTheSide(
        LambdaExpressionSyntax original,
        string source,
        SemanticModel model)
    {
        // Converting to Delegate gives the lambda its natural type, so its return type is inferred from the body.
        var expression = "(global::System.Delegate)(" + source + ")";
        var position = original.SpanStart;
        var options = original.SyntaxTree.Options;
        SyntaxNode root;
        SemanticModel? bound;
        if (original.FirstAncestorOrSelf<StatementSyntax>() is not null)
        {
            var statement = SyntaxFactory.ParseStatement("_ = " + expression + ";", options: options);
            root = statement;
            model.TryGetSpeculativeSemanticModel(position, statement, out bound);
        }
        else if (original.FirstAncestorOrSelf<ArrowExpressionClauseSyntax>() is not null)
        {
            var clause = SyntaxFactory.ArrowExpressionClause(SyntaxFactory.ParseExpression(expression, options: options));
            root = clause;
            model.TryGetSpeculativeSemanticModel(position, clause, out bound);
        }
        else
        {
            var value = SyntaxFactory.EqualsValueClause(SyntaxFactory.ParseExpression(expression, options: options));
            root = value;
            model.TryGetSpeculativeSemanticModel(position, value, out bound);
        }

        return bound is null
            ? throw new NotSupportedException("a Select with statements must be written inside a method body.")
            : (root.DescendantNodes().OfType<LambdaExpressionSyntax>().First(), bound);
    }

    private sealed class WorldRewriter(string context) : CSharpSyntaxRewriter
    {
        public override SyntaxNode? VisitMemberAccessExpression(MemberAccessExpressionSyntax node)
            => node is
            {
                Expression: IdentifierNameSyntax receiver,
                Name.Identifier.ValueText: WorldMember
            } && string.Equals(receiver.Identifier.ValueText, context, StringComparison.Ordinal)
                ? SyntaxFactory.IdentifierName(WorldParameter).WithTriviaFrom(node)
                : base.VisitMemberAccessExpression(node);
    }
}
