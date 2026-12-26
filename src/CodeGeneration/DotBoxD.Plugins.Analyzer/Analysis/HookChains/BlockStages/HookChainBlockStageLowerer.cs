using DotBoxD.Plugins.Analyzer.Analysis.Lowering.Expressions;
using DotBoxD.Plugins.Analyzer.Analysis.Rpc;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using static DotBoxD.Plugins.Analyzer.Analysis.Rpc.DotBoxDRpcJsonLowerer;

namespace DotBoxD.Plugins.Analyzer.Analysis.HookChains;

/// <summary>
/// Where a stage reads its element from. A chain's first stage reads the event from one parameter per property
/// (<paramref name="Variable"/> is null); every other stage reads one variable that holds the whole value.
/// </summary>
/// <param name="Variable">The variable that holds the element.</param>
/// <param name="EventProperties">The event's properties when the element is the event, else empty.</param>
internal readonly record struct HookChainBlockInput(string? Variable, EquatableArray<EventPropertyModel> EventProperties);

/// <summary>
/// Lowers a <c>Select</c>'s statement body with the lowerer server extensions use, so both accept the same C#. The
/// result is statements that leave the stage's value in one variable.
/// </summary>
internal static class HookChainBlockStageLowerer
{
    public static DotBoxDStatementBodyModel Lower(
        HookChainBoundBlock stage,
        HookChainBlockInput input,
        string valueVariable,
        ICollection<string> capabilities,
        ICollection<string> effects,
        CancellationToken cancellationToken)
    {
        HookChainBlockStageRules.Validate(stage, cancellationToken);
        var lowerer = new DotBoxDRpcJsonLowerer(
            stage.Model,
            capabilities,
            effects,
            cancellationToken,
            serverContextParameterName: stage.Context,
            serverContextType: stage.ContextType,
            allowLiveSettings: false);
        var element = Element(stage, input, capabilities, cancellationToken);
        var body = lowerer.LowerBody(
            stage.Block,
            element.Locals,
            returnRecordFields: [],
            returnRecordType: null,
            assignmentOverride: null,
            element.Read,
            stage.OutputType);
        var outputType = DotBoxDRpcReturnType.JsonType(stage.OutputType, stage.Model.Compilation);
        return new DotBoxDStatementBodyModel(
            HookChainBlockStageJson.StatementsSource(body, outputType, valueVariable),
            lowerer.Allocates || element.Allocates);
    }

    private static ElementAccess Element(
        HookChainBoundBlock stage,
        HookChainBlockInput input,
        ICollection<string> capabilities,
        CancellationToken cancellationToken)
    {
        var uses = ElementUses(stage, cancellationToken);
        if (uses.Count == 0)
        {
            return new ElementAccess([], null, Allocates: false);
        }

        var isRead = uses.Select(PropertyName).ToArray();
        var needsWhole = isRead.Contains(null);
        AddCapabilities(input.EventProperties, needsWhole ? null : isRead, capabilities);
        AddNestedCapabilities(stage, input, needsWhole ? null : uses, capabilities, cancellationToken);
        if (input.Variable is { } variable)
        {
            return new ElementAccess(
                [(stage.Element, HookChainBlockStageJson.StageInput(variable))], null, Allocates: false);
        }

        if (needsWhole)
        {
            var properties = input.EventProperties.Select(property => EventProperty(property.Name)).ToArray();
            var eventType = DotBoxDRpcTypeMapper.JsonType(stage.InputType, stage.Model.Compilation);
            return new ElementAccess(
                [(stage.Element, Call("record.new", eventType, properties))], null, Allocates: true);
        }

        // Reading a property of the event reads that parameter directly, so the event is never built.
        return new ElementAccess(
            [],
            expression => expression is MemberAccessExpressionSyntax { Expression: IdentifierNameSyntax read } member &&
                uses.Contains(read)
                ? EventProperty(DeclaredProperty(member.Name.Identifier.ValueText, input.EventProperties))
                : null,
            Allocates: false);
    }

    private static HashSet<IdentifierNameSyntax> ElementUses(HookChainBoundBlock stage, CancellationToken cancellationToken)
        => new(stage.Block.DescendantNodes().OfType<IdentifierNameSyntax>().Where(identifier =>
            string.Equals(identifier.Identifier.ValueText, stage.Element, StringComparison.Ordinal) &&
            !HookChainBlockStageRules.IsNameOnly(identifier, stage.Model, cancellationToken) &&
            stage.Model.GetSymbolInfo(identifier, cancellationToken).Symbol is IParameterSymbol));

    // The property when the element is only read through it; null when the whole element is used.
    private static string? PropertyName(IdentifierNameSyntax use)
        => use.Parent is MemberAccessExpressionSyntax member && member.Expression == use
            ? member.Name.Identifier.ValueText
            : null;

    private static string DeclaredProperty(string name, EquatableArray<EventPropertyModel> properties)
        => properties.Any(property => string.Equals(property.Name, name, StringComparison.Ordinal))
            ? name
            : throw new NotSupportedException($"Unknown event property '{name}'.");

    private static string EventProperty(string name)
        => HookChainBlockStageJson.StageInput(DotBoxDExpressionModelFactory.EventVariable(name));

    private static void AddCapabilities(
        EquatableArray<EventPropertyModel> properties,
        IReadOnlyCollection<string?>? read,
        ICollection<string> capabilities)
    {
        foreach (var property in properties)
        {
            if (property.Capability is { Length: > 0 } capability && (read is null || read.Contains(property.Name)))
            {
                capabilities.Add(capability);
            }
        }
    }

    private static void AddNestedCapabilities(
        HookChainBoundBlock stage,
        HookChainBlockInput input,
        IEnumerable<IdentifierNameSyntax>? propertyReads,
        ICollection<string> capabilities,
        CancellationToken cancellationToken)
    {
        if (input.Variable is not null)
        {
            // Either an earlier stage already used the value whole, or this lowers a standalone step, whose input is
            // not an event parameter. The complete chain is lowered separately, without a variable.
            return;
        }

        if (propertyReads is null)
        {
            EventMemberCapabilities.AddWholeEvent((INamedTypeSymbol)stage.InputType, stage.Model.Compilation, capabilities);
            return;
        }

        foreach (var read in propertyReads)
        {
            EventMemberCapabilities.AddRead(
                (MemberAccessExpressionSyntax)read.Parent!, stage.Model, capabilities, cancellationToken);
        }
    }

    private sealed record ElementAccess(
        IReadOnlyList<(string Name, string Value)> Locals,
        Func<ExpressionSyntax, string?>? Read,
        bool Allocates);
}
