using DotBoxD.Kernels.Model;

namespace DotBoxD.Kernels.Validation;

/// <summary>What <see cref="ModuleBudgetValidator"/> has counted so far, and the first limit that was exceeded.</summary>
internal sealed class PreparationBudget(CancellationToken cancellationToken)
{
    /// <summary>Deepest allowed nesting of statements, expressions, literal values and types in one function.</summary>
    public const int MaxNesting = 512;

    /// <summary>
    /// Most nodes a module may have. Equals the JSON import's token limit; each imported node takes at least one
    /// token, so this limit never refuses a module that JSON import accepts.
    /// </summary>
    public const int MaxNodes = 100_000;

    /// <summary>Most characters of names and text a module may have, twice what JSON import accepts.</summary>
    public const int MaxTextLength = 1_048_576;

    private const int CancellationInterval = 1024;

    private int _nodes;
    private long _text;

    public SandboxDiagnostic? Violation { get; set; }

    public void AddNode()
    {
        if (++_nodes % CancellationInterval == 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
        }

        if (_nodes > MaxNodes)
        {
            Violation ??= OverLimit($"{MaxNodes} nodes, counting a shared node each time it is used");
        }
    }

    public void AddText(string? text)
    {
        _text += text?.Length ?? 0;
        if (_text > MaxTextLength)
        {
            Violation ??= OverLimit(
                $"{MaxTextLength} characters of names and text, counting shared text each time it is used");
        }
    }

    /// <summary>Whether this depth or anything counted before is over a limit.</summary>
    public bool IsExceededAt(int depth)
    {
        if (depth > MaxNesting)
        {
            Violation ??= new SandboxDiagnostic(
                "E-IR-DEPTH", $"function nests statements, expressions, literals or types deeper than {MaxNesting} levels");
        }

        return Violation is not null;
    }

    private static SandboxDiagnostic OverLimit(string limit) => new("E-IR-LIMIT", $"module has more than {limit}");
}
