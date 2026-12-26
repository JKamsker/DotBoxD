using DotBoxD.Kernels.Model;
using DotBoxD.Kernels.Sandbox;
using DotBoxD.Kernels.Tests._TestSupport;
using DotBoxD.Plugins;
using DotBoxD.Plugins.Json;

namespace DotBoxD.Kernels.Tests.Validation.Budget;

// A backslash doubles on each level of nesting in the canonical form that is hashed. A plugin package of about 3 KB
// that arrives as JSON could make installing it use all memory of the host, and so could long names in messages.
[Collection(AllocationMeasurementCollection.Name)]
public sealed class PluginInstallBudgetTests
{
    private const long ModestAllocation = 64L * 1024 * 1024;
    private static readonly SourceSpan Span = new(0, 0);

    [Fact]
    public async Task Installing_a_small_package_with_nested_escapes_uses_little_memory()
    {
        using var server = PluginServer.Create(defaultPolicy: PluginAddendumTestPolicies.LongWall());
        await server.InstallAsync(FireDamagePluginPackage.Create());
        var package = Import(levels: 24);
        using var target = PluginServer.Create(defaultPolicy: PluginAddendumTestPolicies.LongWall());
        var before = GC.GetTotalAllocatedBytes(precise: true);

        await target.InstallAsync(package);

        Assert.InRange(GC.GetTotalAllocatedBytes(precise: true) - before, 0, ModestAllocation);
    }

    [Fact]
    public async Task A_small_package_with_too_many_nested_escapes_is_refused()
    {
        using var server = PluginServer.Create(defaultPolicy: PluginAddendumTestPolicies.LongWall());
        var package = Import(levels: 45);
        using var patience = new CancellationTokenSource(TimeSpan.FromSeconds(30));

        var failure = await Assert.ThrowsAsync<SandboxValidationException>(async () => await server.InstallAsync(package, cancellationToken: patience.Token));

        Assert.Equal("E-IR-LIMIT", Assert.Single(failure.Diagnostics).Code);
    }

    // Each of the subscriptions used to be reported in a message that repeats the kernel name of 65,000 characters.
    [Fact]
    public async Task Many_wrong_subscriptions_do_not_repeat_a_long_kernel_name()
    {
        using var server = PluginServer.Create(defaultPolicy: PluginAddendumTestPolicies.LongWall());
        var package = FireDamagePluginPackage.Create();
        var subscription = package.Manifest.Subscriptions[0] with { Kernel = "other" };
        var wrong = package with
        {
            Manifest = package.Manifest with { Subscriptions = [.. Enumerable.Repeat(subscription, 5_000)] },
            Module = package.Module with
            {
                Metadata = new Dictionary<string, string>(package.Module.Metadata) { ["kernel"] = new string('k', 65_000) }
            }
        };
        var before = GC.GetTotalAllocatedBytes(precise: true);

        var failure = await Assert.ThrowsAsync<SandboxValidationException>(async () => await server.InstallAsync(wrong));

        Assert.InRange(GC.GetTotalAllocatedBytes(precise: true) - before, 0, ModestAllocation);
        Assert.Contains(failure.Diagnostics, static d => d.Code == "DBXK031");
        Assert.Contains(failure.Diagnostics, static d => d.Code == "DBXK013");
    }

    private static PluginPackage Import(int levels)
    {
        var text = new LiteralExpression(SandboxValue.FromString("\\"), Span);
        Expression value = new BinaryExpression(text, "==", text, Span);
        for (var level = 0; level < levels; level++)
        {
            value = new UnaryExpression("!", value, Span);
        }

        var package = FireDamagePluginPackage.Create();
        var escapes = new SandboxFunction("escapes", false, [], SandboxType.Bool, [new ReturnStatement(value, Span)]);
        var json = PluginPackageJsonSerializer.Export(package with
        {
            Module = package.Module with { Functions = [.. package.Module.Functions, escapes] }
        });

        Assert.InRange(json.Length, 0, 4_000);
        return PluginPackageJsonSerializer.Import(json);
    }
}
