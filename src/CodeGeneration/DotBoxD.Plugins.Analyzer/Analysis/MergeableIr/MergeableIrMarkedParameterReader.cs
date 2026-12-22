using DotBoxD.Plugins.Analyzer.Analysis.Lowering;
using Microsoft.CodeAnalysis;

namespace DotBoxD.Plugins.Analyzer.Analysis.MergeableIr;

internal static class MergeableIrMarkedParameterReader
{
    public static MergeableIrLoweredStepKind? Kind(IParameterSymbol parameter, Compilation compilation)
    {
        foreach (var attribute in parameter.GetAttributes())
        {
            if (!MergeableIrAttributeReader.IsDotBoxDAttribute(
                    attribute,
                    compilation,
                    DotBoxDMetadataNames.LowerToIrAttribute) ||
                attribute.ConstructorArguments.Length != 1 ||
                attribute.ConstructorArguments[0].Value is not int value)
            {
                continue;
            }

            return MergeableIrStepKindReader.Parse(value);
        }

        return null;
    }
}
