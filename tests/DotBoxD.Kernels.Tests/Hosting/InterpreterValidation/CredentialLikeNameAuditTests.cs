using DotBoxD.Hosting;
using DotBoxD.Hosting.Http.Policy;
using DotBoxD.Kernels.Interpreter;
using DotBoxD.Kernels.Policies;
using DotBoxD.Kernels.Runtime;
using DotBoxD.Kernels.Sandbox;
using DotBoxD.Kernels.Serialization.Json.Hosting;
using DotBoxD.Kernels.Tests._TestSupport;

namespace DotBoxD.Kernels.Tests.Hosting;

using static InterpreterSecurityValidationTestSupport;

/// <summary>
/// The host refuses a run whose audit text the redactor would still change. Ordinary names can look like
/// credentials ("basic plan.txt" reads like an authorization header), so every audit record has to be
/// redacted completely when it is written. Otherwise a run that did its work is reported as HostFailure.
/// </summary>
public sealed class CredentialLikeNameAuditTests
{
    [Theory]
    [InlineData("basic plan.txt", "basic [redacted]", false)]
    [InlineData("basic plan.txt", "basic [redacted]", true)]
    [InlineData("bearer list.txt", "bearer [redacted]", false)]
    [InlineData("my token=abc.txt", "my token=[redacted]", false)]
    [InlineData("notes.basic plan", "notes.basic [redacted]", false)]
    [InlineData("basic-plan.txt", "basic-plan.txt", false)]
    public async Task File_write_keeps_result_and_redacted_audit(string path, string auditedPath, bool throughWorker)
    {
        using var root = new TempRoot();
        var outcome = await ExecuteAsync(
            CallModule("file.write", "file.writeText", "Unit", $$"""{ "path": "{{path}}" }, { "string": "ok" }"""),
            SandboxPolicyBuilder.Create()
                .AllowRuntimeAsync()
                .GrantFileWrite(root.Path, 1024, allowCreate: true, allowOverwrite: false)
                .WithFuel(5_000)
                .Build(),
            configure: Configure,
            options: Options(throughWorker));

        AssertSucceeded(outcome, "file.writeText", $"sandbox://file.write/{auditedPath}");
        Assert.Equal("ok", await File.ReadAllTextAsync(Path.Combine(root.Path, path)));
    }

    [Fact]
    public async Task Compiled_file_write_records_the_redacted_path()
    {
        using var root = new TempRoot();
        var host = SandboxTestHost.Create(compiler: true);
        var module = await host.ImportJsonAsync(
            CallModule("file.write", "file.writeText", "Unit", """{ "path": "basic plan.txt" }, { "string": "ok" }"""));
        var plan = await host.PrepareAsync(
            module,
            SandboxPolicyBuilder.Create()
                .AllowRuntimeAsync()
                .GrantFileWrite(root.Path, 1024, allowCreate: true, allowOverwrite: false)
                .WithFuel(5_000)
                .Build());

        var result = await host.ExecuteAsync(
            plan,
            "main",
            SandboxValue.Unit,
            new SandboxExecutionOptions { Mode = ExecutionMode.Compiled, AllowFallbackToInterpreter = false });

        Assert.True(result.Succeeded, result.Error?.SafeMessage);
        Assert.Equal(ExecutionMode.Compiled, result.ActualMode);
        var audit = Assert.Single(result.AuditEvents, e => e.BindingId == "file.writeText");
        Assert.Equal("sandbox://file.write/basic [redacted]", audit.ResourceId);
    }

    [Fact]
    public async Task Failed_file_read_keeps_its_error_and_redacted_audit()
    {
        using var root = new TempRoot();
        var outcome = await ExecuteAsync(
            CallModule("file.read", "file.readText", "String", """{ "path": "basic plan.txt" }"""),
            SandboxPolicyBuilder.Create()
                .AllowRuntimeAsync()
                .GrantFileRead(root.Path, 1024)
                .WithFuel(5_000)
                .Build(),
            configure: Configure);

        Assert.Equal(SandboxErrorCode.NotFound, outcome.Result.Error?.Code);
        var audit = Assert.Single(outcome.Result.AuditEvents, e => e.BindingId == "file.readText");
        Assert.Equal("basic [redacted]", audit.ResourceId);
    }

    [Fact]
    public async Task File_write_with_allowed_extensions_accepts_redaction_inside_a_segment()
    {
        using var root = new TempRoot();
        var outcome = await ExecuteAsync(
            CallModule("file.write", "file.writeText", "Unit", """{ "path": "basic plan.txt" }, { "string": "ok" }"""),
            SandboxPolicyBuilder.Create()
                .AllowRuntimeAsync()
                .Grant(
                    "file.write",
                    new Dictionary<string, string>
                    {
                        ["root"] = root.Path,
                        ["allowCreate"] = "true",
                        ["maxBytesPerRun"] = "1024",
                        ["allowedExtensions"] = ".txt"
                    },
                    SandboxEffect.FileWrite | SandboxEffect.Audit,
                    limits => limits with { MaxFileBytesWritten = 1024 })
                .WithFuel(5_000)
                .Build(),
            configure: Configure);

        AssertSucceeded(outcome, "file.writeText", "sandbox://file.write/basic [redacted]");
    }

    [Theory]
    [InlineData("basic plan.txt", "basic [redacted]")]
    [InlineData("docs/Basic plan/notes.txt", "docs/Basic [redacted]")]
    public async Task File_read_keeps_result_and_redacted_audit(string path, string auditedPath)
    {
        using var root = new TempRoot();
        var file = Path.Combine(root.Path, path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        await File.WriteAllTextAsync(file, "content");
        var outcome = await ExecuteAsync(
            CallModule("file.read", "file.readText", "String", $$"""{ "path": "{{path}}" }"""),
            SandboxPolicyBuilder.Create()
                .AllowRuntimeAsync()
                .GrantFileRead(root.Path, 1024)
                .WithFuel(5_000)
                .Build(),
            configure: Configure);

        AssertSucceeded(outcome, "file.readText", $"sandbox://file.read/{auditedPath}");
        Assert.Equal(SandboxValue.FromString("content"), outcome.Result.Value);
    }

    [Theory]
    [InlineData("api.example.com", "basic%20plan", "basic [redacted]")]
    [InlineData("api.example.com", "my%20token%3Dabc/file", "my token=[redacted]")]
    [InlineData("api.example.com", "line%0Abreak", "line break")]
    [InlineData("api.example.com", "x://%2Btoken:a/b,c@h", "x://[redacted]@h")]
    [InlineData("api.example.com", "plan", "plan")]
    [InlineData("auth-token:8443", "plan", "plan")]
    [InlineData("auth-token:8443", "basic%20plan", "basic [redacted]")]
    public async Task Http_get_keeps_result_and_redacted_audit(string authority, string path, string auditedPath)
    {
        var host = SandboxTestHost.Create(networkInvoker: NetworkTestFixtures.FakeInvoker("ok"));
        var module = await host.ImportJsonAsync(NetworkTestFixtures.NetworkJson($"https://{authority}/{path}"));
        var plan = await host.PrepareAsync(
            module,
            NetworkTestFixtures.NetworkPolicyBuilder()
                .GrantHttpGet([authority], maxResponseBytes: 1024)
                .WithFuel(5_000)
                .Build());

        var result = await host.ExecuteAsync(plan, "main", SandboxValue.Unit, Options(throughWorker: false));

        Assert.True(result.Succeeded, result.Error?.SafeMessage);
        var audit = Assert.Single(result.AuditEvents, e => e.BindingId == "net.http.get");
        Assert.Equal($"https://{authority}/{auditedPath}", audit.ResourceId);
    }

    [Theory]
    [InlineData("basic", "basic", false)]
    [InlineData("basic", "basic", true)]
    [InlineData("tenant:Basic", "tenant:Basic", false)]
    [InlineData("tenant-basic-readonly-v1", "tenant-basic-readonly-v1", false)]
    [InlineData("accountkey:abc", "[redacted]", false)]
    [InlineData("privatekey:abc", "[redacted]", false)]
    [InlineData("privatekey-rotation", "privatekey-rotation", false)]
    public async Task Policy_id_does_not_fail_the_run(string policyId, string auditedPolicyId, bool throughWorker)
    {
        var outcome = await ExecuteAsync(
            MathModuleWithUnrelatedHelper(),
            Policy() with { PolicyId = policyId },
            configure: Configure,
            options: Options(throughWorker));

        Assert.True(outcome.Result.Succeeded, outcome.Result.Error?.SafeMessage);
        var summary = Assert.Single(outcome.Result.AuditEvents, e => e.Kind == "RunSummary");
        Assert.Equal(auditedPolicyId, summary.Fields!["policyId"]);
        Assert.Contains($"policyId={auditedPolicyId} ", summary.Message!, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("policyId=basic dXNlcjpwYXNz")]
    [InlineData("policyId=basic bindings=dXNlcjpwYXNz ")]
    [InlineData("{summary} token=abc")]
    [InlineData("basic{summary}")]
    public async Task Summary_message_with_credentials_is_still_refused_for_policy_named_basic(string message)
    {
        var interpreter = new TransformingInterpreter((_, result) => ReplaceFirstAudit(
            result,
            e => e.Kind == "RunSummary",
            e => e with { Message = message.Replace("{summary}", " " + e.Message, StringComparison.Ordinal) }));

        var outcome = await ExecuteAsync(
            MathModuleWithUnrelatedHelper(),
            Policy() with { PolicyId = "basic" },
            interpreter);

        AssertRejectedWithoutPublication(outcome, message);
    }

    [Fact]
    public void Redacted_text_is_not_changed_by_redacting_it_again()
    {
        string[] parts =
        [
            "basic", "bearer", "authorization", "token", "api_key", "://", "a", "b c", "[redacted]",
            " ", ":", "=", "@", "/", "+token:a/b,c@h", ",", ";", ".", "\n"
        ];
        foreach (var first in parts)
            foreach (var second in parts)
                foreach (var third in parts)
                    foreach (var fourth in parts)
                    {
                        var once = AuditTextSanitizer.SanitizeAndRedact(first + second + third + fourth + " a:b@c");
                        Assert.Equal(once, AuditTextSanitizer.SanitizeAndRedact(once));
                    }
    }

    [Theory]
    [InlineData("https://token:8443/plan", true)]
    [InlineData("http://token:8443", true)]
    [InlineData("https://host:8443\0/plan", false)]
    [InlineData("https://token:abc/plan", false)]
    [InlineData("https://token:8443/my token=abc", false)]
    [InlineData("https://user:123@host/plan", false)]
    [InlineData("https://token:99999/plan", false)]
    [InlineData("target:token:8443", false)]
    public void Only_a_port_number_is_exempt_from_the_resource_check(string resourceId, bool safe)
        => Assert.Equal(safe, WorkerAuditTextSafety.ResourceIsSafe(resourceId));

    private static void AssertSucceeded(InterpreterValidationOutcome outcome, string bindingId, string resourceId)
    {
        Assert.True(outcome.Result.Succeeded, outcome.Result.Error?.SafeMessage);
        var audit = Assert.Single(outcome.Result.AuditEvents, e => e.BindingId == bindingId);
        Assert.True(audit.Success);
        Assert.Equal(resourceId, audit.ResourceId);
        Assert.All(
            audit.Fields!.Values,
            value => Assert.Equal(value, AuditTextSanitizer.SanitizeAndRedact(value)));
    }

    private static void Configure(SandboxHostBuilder builder)
    {
        builder.AddFileBindings();
        builder.UseWorkerClient(new InterpreterWorker(), SandboxWorkerProfile.HardenedOutOfProcess);
    }

    private static SandboxExecutionOptions Options(bool throughWorker)
        => new()
        {
            Mode = ExecutionMode.Interpreted,
            Isolation = throughWorker ? SandboxIsolation.WorkerProcess : SandboxIsolation.InProcess
        };

    private static string CallModule(string capability, string binding, string returnType, string args)
        => $$"""
        {
          "id": "credential-like-names",
          "version": "1.0.0",
          "capabilityRequests": [{ "id": "{{capability}}" }],
          "functions": [
            {
              "id": "main",
              "visibility": "entrypoint",
              "parameters": [],
              "returnType": "{{returnType}}",
              "body": [
                { "op": "return", "value": { "call": "{{binding}}", "args": [{{args}}] } }
              ]
            }
          ]
        }
        """;

    private sealed class InterpreterWorker : ISandboxWorkerClient
    {
        public ValueTask<SandboxExecutionResult> ExecuteInWorkerAsync(
            ExecutionPlan plan,
            string entrypoint,
            SandboxValue input,
            SandboxExecutionOptions options,
            CancellationToken cancellationToken = default)
            => new SandboxInterpreter().ExecuteAsync(plan, entrypoint, input, options, cancellationToken);
    }

    private sealed class TempRoot : IDisposable
    {
        public string Path { get; } = Directory.CreateTempSubdirectory("dotboxd-credential-names-").FullName;

        public void Dispose() => Directory.Delete(Path, recursive: true);
    }
}
