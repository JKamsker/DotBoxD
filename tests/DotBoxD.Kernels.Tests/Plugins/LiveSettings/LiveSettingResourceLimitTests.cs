using DotBoxD.Kernels.Model;
using DotBoxD.Kernels.Policies;
using DotBoxD.Kernels.Sandbox;
using DotBoxD.Plugins;

namespace DotBoxD.Kernels.Tests.Plugins.LiveSettings;

/// <summary>
/// Regression: live settings are held per installed kernel and copied into every run's input, but neither
/// their string length nor their number was bounded, so an untrusted manifest (or settings update) could pin
/// arbitrary host memory. String values are now bounded by the kernel policy's MaxStringLength at update time
/// and a manifest may declare at most 64 live settings.
/// </summary>
public sealed class LiveSettingResourceLimitTests
{
    private static readonly SourceSpan Span = new(1, 1);

    [Fact]
    public async Task String_updates_longer_than_the_policy_limit_are_rejected()
    {
        using var server = PluginServer.Create();
        var kernel = await server.InstallServerExtensionAsync(EchoPackage(settingCount: 1), Policy(maxStringLength: 16));

        kernel.Value.Set("Name0", new string('a', 16));
        var error = Assert.Throws<SandboxValidationException>(() => kernel.Value.Set("Name0", new string('a', 17)));
        var batchError = Assert.Throws<SandboxValidationException>(() => kernel.Value.SetMany(
            new Dictionary<string, object?> { ["Name0"] = new string('b', 17) }));

        Assert.Equal("DBXK023", Assert.Single(error.Diagnostics).Code);
        Assert.Equal("DBXK023", Assert.Single(batchError.Diagnostics).Code);
        Assert.Equal(new string('a', 16), kernel.Value.Get<string>("Name0"));
        Assert.Equal(new string('a', 16), Assert.IsType<StringValue>(await kernel.InvokeServerExtensionAsync([])).Value);
    }

    [Fact]
    public async Task A_default_value_longer_than_the_policy_limit_fails_the_install()
    {
        using var server = PluginServer.Create();

        var error = await Assert.ThrowsAsync<SandboxValidationException>(
            () => server.InstallServerExtensionAsync(
                EchoPackage(settingCount: 1, defaultValue: new string('d', 17)),
                Policy(maxStringLength: 16)).AsTask());

        Assert.Contains(error.Diagnostics, diagnostic => diagnostic.Code == "DBXK023");
    }

    [Fact]
    public async Task A_manifest_may_not_declare_more_than_64_live_settings()
    {
        using var server = PluginServer.Create();
        _ = await server.InstallServerExtensionAsync(EchoPackage(settingCount: 64), Policy(maxStringLength: 16));

        var error = await Assert.ThrowsAsync<SandboxValidationException>(
            () => server.InstallServerExtensionAsync(EchoPackage(settingCount: 65, id: "echo-65")).AsTask());

        Assert.Contains(error.Diagnostics, diagnostic => diagnostic.Code == "DBXK025");
    }

    private static SandboxPolicy Policy(int maxStringLength)
        => SandboxPolicyBuilder.Create().WithFuel(10_000).WithMaxStringLength(maxStringLength).Build();

    // Echo(Name0..NameN) returns its first live setting; every parameter is a live setting.
    private static PluginPackage EchoPackage(int settingCount, string defaultValue = "x", string id = "echo")
    {
        var parameters = new Parameter[settingCount];
        var settings = new LiveSettingDefinition[settingCount];
        for (var i = 0; i < settingCount; i++)
        {
            parameters[i] = new Parameter("Name" + i, SandboxType.String);
            settings[i] = new LiveSettingDefinition("Name" + i, PluginManifestNames.LiveSettingTypes.String, defaultValue);
        }

        var function = new SandboxFunction(
            "Echo",
            IsEntrypoint: true,
            parameters,
            SandboxType.String,
            [new ReturnStatement(new VariableExpression("Name0", Span), Span)]);
        var module = new SandboxModule(
            id,
            SemVersion.One,
            SemVersion.One,
            [],
            [function],
            new Dictionary<string, string> { ["pluginId"] = id, ["kernel"] = "EchoKernel" });
        var manifest = new PluginManifest(id, "IEchoService", ExecutionMode.Auto, ["Cpu"], settings, [])
        {
            RpcEntrypoint = "Echo"
        };
        return PluginPackage.Create(manifest, module, new KernelEntrypoints("Echo", "Echo"));
    }
}
