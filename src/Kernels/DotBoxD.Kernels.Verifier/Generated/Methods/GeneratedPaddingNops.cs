using System.Reflection.Metadata;

namespace DotBoxD.Kernels.Verifier.Generated.Methods;

/// <summary>
/// System.Reflection.Emit pads the operand of a local access with index 256 or more, and the padding decodes as nops.
/// Removing them keeps straight-line operand checks working in methods with many locals. A nop that is a branch target
/// stays, so a jump into the middle of an operand sequence is still seen.
/// </summary>
internal static class GeneratedPaddingNops
{
    public static GeneratedMethodFlow Remove(
        GeneratedMethodFlow analysis,
        Func<GeneratedInstruction, GeneratedMeterState> stateFor)
    {
        var targets = analysis.Instructions
            .Where(i => i.BranchTarget is not null)
            .Select(i => i.BranchTarget!.Value)
            .ToHashSet();
        var kept = analysis.Instructions
            .Where(i => i.Opcode != ILOpCode.Nop || targets.Contains(i.Offset))
            .ToArray();
        return kept.Length == analysis.Instructions.Count
            ? analysis
            : GeneratedMethodFlowAnalyzer.Analyze(kept, stateFor);
    }
}
