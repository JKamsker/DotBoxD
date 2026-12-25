using System.Text;
using System.Text.Json;
using DotBoxD.Abstractions;
using DotBoxD.Hosting.Execution;
using DotBoxD.Kernels;
using DotBoxD.Kernels.Bindings;
using DotBoxD.Kernels.Policies;
using DotBoxD.Kernels.Runtime.Bindings;
using DotBoxD.Kernels.Sandbox;
using DotBoxD.Kernels.Serialization.Json;
using DotBoxD.Plugins;
using DotBoxD.Plugins.Inspection;
using DotBoxD.Plugins.Json;
using DotBoxD.Plugins.Runtime;

namespace DotBoxD.Cli;

internal sealed record EntrypointExecution(string Entrypoint, ExecutionExplanation FirstRun, ExecutionExplanation WarmRun);

internal sealed record ExplainReport(KernelInspection Inspection, IReadOnlyList<EntrypointExecution> Execution)
{
    public bool HasUnknownCalls => Inspection.Diagnostics.Any(diagnostic => diagnostic.Code == "E-CALL-UNKNOWN");
}

internal static class ExplainCommand
{
    // The importers accept at most 1 MiB, so a larger file is refused before it is read.
    private const long MaxFileBytes = 1_048_576 + 3;

    public static async Task<ExplainReport> RunAsync(ExplainOptions options, CancellationToken cancellationToken)
    {
        var text = await ReadAsync(options.Path, cancellationToken).ConfigureAwait(false);
        var bindings = new BindingRegistryBuilder()
            .AddDefaultPureBindings()
            .AddFileBindings()
            .AddTimeBindings()
            .AddRandomBindings()
            .AddLogBindings()
            .Add(PluginMessageBindings.CreateSend(new InMemoryPluginMessageSink()))
            .Build();
        var policy = Policy(options.Grants, bindings);
        var inspection = IsPackage(text)
            ? await ExplainPackageAsync(PluginPackageJsonSerializer.Import(text), policy, cancellationToken).ConfigureAwait(false)
            : await ExplainModuleAsync(JsonImporter.Import(text), bindings, policy, cancellationToken).ConfigureAwait(false);
        return new ExplainReport(inspection, Execution(inspection.Plan));
    }

    private static async ValueTask<KernelInspection> ExplainPackageAsync(
        PluginPackage package,
        SandboxPolicy policy,
        CancellationToken cancellationToken)
    {
        // PluginServer already registers the pure, log and message bindings.
        using var server = PluginServer.Create(
            configureHost: builder => builder.AddFileBindings().AddTimeBindings().AddRandomBindings());
        return await server.ExplainInstallAsync(package, policy, cancellationToken).ConfigureAwait(false);
    }

    private static async ValueTask<KernelInspection> ExplainModuleAsync(
        SandboxModule module,
        BindingRegistry bindings,
        SandboxPolicy policy,
        CancellationToken cancellationToken)
    {
        var inspection = PluginInspection.Explain(module, bindings, policy);
        if (!inspection.Accepted)
        {
            return inspection;
        }

        using var host = SandboxHost.Create(builder =>
        {
            foreach (var signature in bindings.Signatures)
            {
                builder.AddBinding(bindings.GetDescriptor(signature.Id));
            }
        });
        return inspection with { Plan = await host.PrepareAsync(module, policy, cancellationToken).ConfigureAwait(false) };
    }

    // Like the SandboxPolicyBuilder grant helpers, a grant also allows the effects of the bindings it opens.
    private static SandboxPolicy Policy(IReadOnlyList<string> grants, BindingRegistry bindings)
    {
        var builder = SandboxPolicyBuilder.Create().WithPolicyId("command-line");
        foreach (var grant in grants)
        {
            if (grant == RuntimeCapabilityIds.Async)
            {
                builder.AllowRuntimeAsync();
                continue;
            }

            var effects = bindings.Signatures
                .Where(binding => binding.RequiredCapability is { } required && CapabilityPattern.Matches(grant, required))
                .Aggregate(SandboxEffect.None, (all, binding) => all | binding.Effects);
            builder.Grant(grant, new { }, effects);
        }

        return builder.Build();
    }

    private static EntrypointExecution[] Execution(ExecutionPlan? plan)
    {
        if (plan is null)
        {
            return [];
        }

        var options = new SandboxExecutionOptions();
        return
        [
            .. plan.Module.Functions.Where(function => function.IsEntrypoint).Select(function => new EntrypointExecution(
                function.Id,
                PluginInspection.ExplainExecution(plan, function.Id, options),
                PluginInspection.ExplainExecution(plan, function.Id, options, options.AutoCompileThreshold)))
        ];
    }

    private static bool IsPackage(string text)
    {
        using var document = JsonDocument.Parse(text);
        return document.RootElement.ValueKind == JsonValueKind.Object
            ? document.RootElement.TryGetProperty("manifest", out _)
            : throw new JsonException("Expected a plugin package or kernel module JSON object.");
    }

    private static async Task<string> ReadAsync(string path, CancellationToken cancellationToken)
    {
        await using var stream = File.OpenRead(path);
        var buffer = new byte[8192];
        using var content = new MemoryStream();
        int read;
        while ((read = await stream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
        {
            content.Write(buffer, 0, read);
            if (content.Length > MaxFileBytes)
            {
                throw new IOException("The input file exceeds the 1 MiB import limit.");
            }
        }

        content.Position = 0;
        using var reader = new StreamReader(content, new UTF8Encoding(false, throwOnInvalidBytes: true));
        return await reader.ReadToEndAsync(cancellationToken).ConfigureAwait(false);
    }
}
