using DotBoxD.Kernels.Model;
using DotBoxD.Kernels.Validation;

namespace DotBoxD.Hosting.Execution;

/// <summary>Lets an installer check a module's size before it reads the module itself; preparation checks it again.</summary>
internal static class ModuleLimits
{
    public static void ThrowIfExceeded(SandboxModule module, CancellationToken cancellationToken)
    {
        var diagnostics = new List<SandboxDiagnostic>();
        ModuleBudgetValidator.Validate(module, diagnostics, cancellationToken);
        if (diagnostics.Count > 0)
        {
            throw new SandboxValidationException(diagnostics);
        }
    }
}
