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

    // PluginServer registers the pure, log and message bindings itself, so these are the only ones to add to it.
    private static readonly BindingDescriptor[] ExtraBindings =
    [
        SafeFileBindings.ReadText, SafeFileBindings.WriteText, SafeTimeBindings.NowUnixMillis, SafeRandomBindings.NextI32
    ];

    public static async Task<ExplainReport> RunAsync(ExplainOptions options, CancellationToken cancellationToken)
    {
        var text = await ReadAsync(options.Path, cancellationToken).ConfigureAwait(false);
        var bindings = new BindingRegistryBuilder()
            .AddDefaultPureBindings()
            .AddLogBindings()
            .AddRange(ExtraBindings)
            .Add(PluginMessageBindings.CreateSend(new InMemoryPluginMessageSink()))
            .Build();
        var policy = Policy(options.Grants, bindings);
        var inspection = IsPackage(text)
            ? await ExplainPackageAsync(text, policy, cancellationToken).ConfigureAwait(false)
            : await ExplainModuleAsync(JsonImporter.Import(text), bindings, policy, cancellationToken).ConfigureAwait(false);
        return new ExplainReport(inspection, Execution(inspection.Plan));
    }

    private static async ValueTask<KernelInspection> ExplainPackageAsync(
        string json,
        SandboxPolicy policy,
        CancellationToken cancellationToken)
    {
        var package = PluginPackageJsonSerializer.Import(json);
        using var server = PluginServer.Create(configureHost: builder => AddBindings(builder, ExtraBindings));
        var inspection = await server.ExplainInstallAsync(package, policy, cancellationToken).ConfigureAwait(false);
        return PackagePositions.ToFile(inspection, json);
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

        using var host = SandboxHost.Create(builder => AddBindings(
            builder, bindings.Signatures.Select(signature => bindings.GetDescriptor(signature.Id))));
        return inspection with { Plan = await host.PrepareAsync(module, policy, cancellationToken).ConfigureAwait(false) };
    }

    private static void AddBindings(SandboxHostBuilder builder, IEnumerable<BindingDescriptor> bindings)
    {
        foreach (var binding in bindings)
        {
            builder.AddBinding(binding);
        }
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
                .Aggregate(
                    CapabilityPattern.Matches(grant, RuntimeCapabilityIds.Async) ? SandboxEffect.Concurrency : SandboxEffect.None,
                    (all, binding) => all | binding.Effects);
            builder.Grant(grant, new { }, effects);
        }

        try
        {
            return builder.Build();
        }
        catch (InvalidOperationException exception)
        {
            // The builder refuses reserved capabilities, such as dotboxd.runtime.reentrant.
            throw new ArgumentException(exception.Message, exception);
        }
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
        if (document.RootElement.ValueKind != JsonValueKind.Object)
        {
            throw new JsonException("Expected a plugin package or kernel module JSON object.");
        }

        try
        {
            return document.RootElement.TryGetProperty("manifest", out _);
        }
        catch (InvalidOperationException exception)
        {
            // An escaped property name that is not valid text, such as a lone surrogate.
            throw new JsonException("The input contains an invalid property name.", exception);
        }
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
