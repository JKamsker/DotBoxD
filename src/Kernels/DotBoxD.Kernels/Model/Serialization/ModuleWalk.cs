using System.Runtime.CompilerServices;

namespace DotBoxD.Kernels.Model;

/// <summary>Checks that recursive walks over a module's IR make on each level they enter.</summary>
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
