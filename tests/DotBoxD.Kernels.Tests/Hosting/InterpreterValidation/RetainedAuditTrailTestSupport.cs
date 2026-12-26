using DotBoxD.Hosting;
using DotBoxD.Kernels.Interpreter;
using DotBoxD.Kernels.Sandbox;

namespace DotBoxD.Kernels.Tests.Hosting;

internal static class RetainedAuditTrailTestSupport
{
    public static SandboxExecutionOptions Options(bool throughWorker)
        => new()
        {
            Mode = ExecutionMode.Interpreted,
            Isolation = throughWorker ? SandboxIsolation.WorkerProcess : SandboxIsolation.InProcess
        };

    public static string Call(string bindingId, params string[] arguments)
        => $$"""{ "call": "{{bindingId}}", "args": [{{string.Join(", ", arguments.Select(a => $$"""{ "string": "{{a}}" }"""))}}] }""";

    public static string Module(params string[] calls)
        => $$"""
        {
          "id": "interpreter-retained-audit-trail",
          "version": "1.0.0",
          "functions": [
            {
              "id": "main",
              "visibility": "entrypoint",
              "parameters": [],
              "returnType": "Unit",
              "body": [
                {{string.Concat(calls[..^1].Select(call => $$"""{ "op": "expr", "value": {{call}} }, """))}}
                { "op": "return", "value": {{calls[^1]}} }
              ]
            }
          ]
        }
        """;

    public sealed class InterpreterWorker(ISandboxInterpreter? interpreter = null) : ISandboxWorkerClient
    {
        public ValueTask<SandboxExecutionResult> ExecuteInWorkerAsync(
            ExecutionPlan plan,
            string entrypoint,
            SandboxValue input,
            SandboxExecutionOptions options,
            CancellationToken cancellationToken = default)
            => (interpreter ?? new SandboxInterpreter()).ExecuteAsync(plan, entrypoint, input, options, cancellationToken);
    }
}
