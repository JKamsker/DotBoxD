using DotBoxD.Kernels.Bindings;
using DotBoxD.Kernels.Model;
using DotBoxD.Kernels.Runtime;

namespace DotBoxD.Hosting;

internal static class WorkerAuditTextSafety
{
    public static bool TextIsSafe(string? value)
        => value is null ||
           string.Equals(AuditTextSanitizer.SanitizeAndRedact(value), value, StringComparison.Ordinal);

    // A run summary states the policy id followed by the binding hash, so a policy id such as "basic" reads like an
    // authorization header. The host knows that exact text; only the rest of the message has to be checked.
    public static bool MessageIsSafe(ExecutionPlan plan, SandboxAuditEvent auditEvent)
    {
        if (TextIsSafe(auditEvent.Message))
        {
            return true;
        }

        if (auditEvent.Kind != "RunSummary")
        {
            return false;
        }

        var policyId = RunSummaryAuditFields.SafePolicyId(plan.Policy.PolicyId);
        var policyText = $" policyId={policyId} bindings={plan.BindingManifestHash} ";
        return TextIsSafe(auditEvent.Message!.Replace(policyText, " ", StringComparison.Ordinal));
    }
}
