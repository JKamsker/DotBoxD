using System.Globalization;
using DotBoxD.Kernels.Bindings;
using DotBoxD.Kernels.Model;
using DotBoxD.Kernels.Runtime;

namespace DotBoxD.Hosting;

internal static class WorkerAuditTextSafety
{
    public static bool TextIsSafe(string? value)
        => value is null ||
           string.Equals(AuditTextSanitizer.SanitizeAndRedact(value), value, StringComparison.Ordinal);

    // A host name followed by its port, such as "https://token:8443/", reads like a secret assignment. The port
    // number is not a secret; the rest of the resource still has to be safe.
    public static bool ResourceIsSafe(string? resourceId)
        => TextIsSafe(resourceId) ||
           (TryRemoveHttpPort(resourceId!, out var withoutPort) && TextIsSafe(withoutPort));

    private static bool TryRemoveHttpPort(string resourceId, out string withoutPort)
    {
        withoutPort = resourceId;
        if (!resourceId.StartsWith("https://", StringComparison.Ordinal) &&
            !resourceId.StartsWith("http://", StringComparison.Ordinal))
        {
            return false;
        }

        var authorityStart = resourceId.IndexOf("://", StringComparison.Ordinal) + 3;
        var authorityEnd = resourceId.IndexOf('/', authorityStart);
        authorityEnd = authorityEnd < 0 ? resourceId.Length : authorityEnd;
        var portSeparator = resourceId.IndexOf(':', authorityStart, authorityEnd - authorityStart);
        if (portSeparator < 0)
        {
            return false;
        }

        // TryParse ignores trailing NUL characters, so the digits are checked as well.
        var port = resourceId.AsSpan(portSeparator + 1, authorityEnd - portSeparator - 1);
        if (port.ContainsAnyExceptInRange('0', '9') ||
            !ushort.TryParse(port, NumberStyles.None, CultureInfo.InvariantCulture, out _))
        {
            return false;
        }

        withoutPort = resourceId.Remove(portSeparator, authorityEnd - portSeparator);
        return true;
    }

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
