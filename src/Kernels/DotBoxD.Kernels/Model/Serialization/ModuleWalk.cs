using System.Runtime.CompilerServices;

namespace DotBoxD.Kernels.Model;

/// <summary>Checks that every recursive walk over a module's IR makes on each level it enters.</summary>
internal static class ModuleWalk
{
    /// <summary>
    /// Stops a cancelled walk, and turns a stack that is about to run out into an
    /// <see cref="InsufficientExecutionStackException"/>: a real overflow would end the host process.
    /// </summary>
    public static void Enter(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        RuntimeHelpers.EnsureSufficientExecutionStack();
    }
}
