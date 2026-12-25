using DotBoxD.Plugins.Analyzer.Analysis.Lowering;
using Microsoft.CodeAnalysis;

namespace DotBoxD.Plugins.Analyzer.Analysis.MergeableIr;

internal static class MergeableIrContractNames
{
    // An interceptor signature must repeat nullable annotations exactly (CS9148).
    private static readonly SymbolDisplayFormat TypeFormat = SymbolDisplayFormat.FullyQualifiedFormat
        .AddMiscellaneousOptions(SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier);

    /// <summary>The source of a type as it appears in the generated interceptor.</summary>
    public static string TypeSource(ITypeSymbol type) => type.ToDisplayString(TypeFormat);

    public const string LoweredPipelineStep = "DotBoxD.Abstractions.LoweredPipelineStep";
    public const string IRFunc = "DotBoxD.Abstractions.IRFunc`2";
    public const string IRInvocation = "DotBoxD.Abstractions.IRInvocation`2";
    public const string IRInvocationWithCaptures = "DotBoxD.Abstractions.IRInvocation`3";
    public const string GlobalLoweredPipelineStep = DotBoxDGenerationNames.TypeNames.GlobalPrefix + LoweredPipelineStep;
    public const string GlobalIRFunc = DotBoxDGenerationNames.TypeNames.GlobalPrefix + "DotBoxD.Abstractions.IRFunc";
    public const string GlobalLoweredPipelineStepKind =
        DotBoxDGenerationNames.TypeNames.GlobalPrefix + "DotBoxD.Abstractions.LoweredPipelineStepKind";
}
