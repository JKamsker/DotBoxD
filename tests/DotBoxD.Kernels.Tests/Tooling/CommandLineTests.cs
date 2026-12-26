using System.Globalization;
using System.Text.Json;
using DotBoxD.Cli;
using DotBoxD.Kernels.Tests.Plugins.Rpc;
using DotBoxD.Plugins.Json;

namespace DotBoxD.Kernels.Tests.Tooling;

public sealed partial class CommandLineTests : IDisposable
{
    private const string PureModule = """
        {"id":"example","version":"1.0.0","functions":[{"id":"main","visibility":"entrypoint","parameters":[],
        "returnType":"I32","body":[{"op":"return","value":{"i32":42}}]}]}
        """;

    private const string TimeCall = """{"call":"time.nowUnixMillis","args":[]}""";

    private readonly string _path = Path.GetTempFileName();

    public void Dispose() => File.Delete(_path);

    [Fact]
    public async Task A_package_is_denied_without_grants_and_accepted_with_them()
    {
        var package = PluginPackageJsonSerializer.Export(FireDamagePluginPackage.Create());

        var denied = await ExplainAsync(package);
        Assert.Equal(CommandLine.Rejected, denied.Exit);
        Assert.Contains("denied  host.message.write (used by host.message.send)", denied.Output, StringComparison.Ordinal);
        Assert.Contains("call host.message.send", denied.Output, StringComparison.Ordinal);

        var accepted = await ExplainAsync(package, "--grant", "host.message.write", "--grant", RuntimeCapabilityIds.Async);
        Assert.True(accepted.Exit == CommandLine.Accepted, accepted.Output);
        Assert.Contains("Result: accepted", accepted.Output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_server_extension_package_is_explained()
    {
        var package = PluginPackageJsonSerializer.Export(RpcKernelTestPackages.MonsterKiller());
        var requested = RpcKernelTestPackages.MonsterKiller().Manifest.RequiredCapabilities;

        var result = await ExplainAsync(package, [.. requested.SelectMany(id => new[] { "--grant", id })]);

        Assert.Equal(CommandLine.Rejected, result.Exit);
        Assert.Contains("E-CALL-UNKNOWN", result.Output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Json_output_is_one_versioned_object()
    {
        var result = await ExplainAsync(PureModule, "--json");

        Assert.Equal(CommandLine.Accepted, result.Exit);
        using var json = JsonDocument.Parse(result.Output);
        Assert.Equal(1, json.RootElement.GetProperty("schemaVersion").GetInt32());
        Assert.Equal("example", json.RootElement.GetProperty("moduleId").GetString());
        Assert.True(json.RootElement.GetProperty("accepted").GetBoolean());
        Assert.Equal("return", json.RootElement.GetProperty("functions")[0].GetProperty("operations")[0].GetProperty("kind").GetString());
        var execution = json.RootElement.GetProperty("execution")[0];
        Assert.Equal("interpreted", execution.GetProperty("firstRun").GetProperty("mode").GetString());
        Assert.Equal("compiled", execution.GetProperty("warmRun").GetProperty("mode").GetString());
    }

    [Fact]
    public async Task An_unknown_call_points_to_the_host_api()
    {
        var result = await ExplainAsync(PureModule.Replace(
            """{"i32":42}""", """{"call":"shop.price","args":[]}""", StringComparison.Ordinal));

        Assert.Equal(CommandLine.Rejected, result.Exit);
        Assert.Contains("E-CALL-UNKNOWN", result.Output, StringComparison.Ordinal);
        Assert.Contains("ExplainInstallAsync", result.Output, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(CommandLine.Rejected)]
    [InlineData(CommandLine.Accepted, "--grant", "time.now")]
    [InlineData(CommandLine.Accepted, "--grant", "time.*")]
    [InlineData(CommandLine.Rejected, "--grant", "file.*")]
    public async Task A_module_can_use_the_other_built_in_bindings(int exit, params string[] grants)
    {
        var result = await ExplainAsync(
            PureModule.Replace("I32", "I64", StringComparison.Ordinal).Replace("""{"i32":42}""", TimeCall, StringComparison.Ordinal),
            grants);

        Assert.True(result.Exit == exit, result.Output);
        Assert.Contains("time.now (used by time.nowUnixMillis)", result.Output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_package_can_use_the_other_built_in_bindings()
    {
        var package = PluginPackageJsonSerializer.Export(FireDamagePluginPackage.Create());
        var call = package.IndexOf("host.message.send", StringComparison.Ordinal);
        var result = await ExplainAsync(
            string.Concat(package.AsSpan(0, call), "time.nowUnixMillis", package.AsSpan(call + "host.message.send".Length)),
            "--grant", "*");

        Assert.DoesNotContain("E-CALL-UNKNOWN", result.Output, StringComparison.Ordinal);
        Assert.Contains("time.now (used by time.nowUnixMillis)", result.Output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Text_output_escapes_control_and_direction_characters()
    {
        var result = await ExplainAsync(PureModule.Replace("example", @"\u001b[31mx\nResult: accepted\u202e\udb40\udc41", StringComparison.Ordinal));

        Assert.Contains(@"Module: \u001b[31mx\u000aResult: accepted\u202e\udb40\udc41", result.Output, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("null")]
    [InlineData("{")]
    [InlineData("{}")]
    [InlineData("{\"\\ud800anifest\":1}")]
    [InlineData("""{"manifest":1}""")]
    public async Task Unreadable_input_is_one_json_error(string input)
    {
        var result = await ExplainAsync(input, "--json");

        Assert.Equal(CommandLine.InvalidInput, result.Exit);
        using var json = JsonDocument.Parse(result.Output);
        Assert.NotEmpty(json.RootElement.GetProperty("error").GetString()!);
        Assert.Empty(result.Error);
    }

    [Theory]
    [InlineData]
    [InlineData("replay", "x")]
    [InlineData("explain")]
    [InlineData("explain", "/missing/package.json")]
    public async Task Wrong_arguments_exit_with_two(params string[] args)
        => Assert.Equal(CommandLine.InvalidInput, (await RunAsync(args)).Exit);

    [Theory]
    [InlineData("exactly one input file", "other.json")]
    [InlineData("needs a capability id", "--grant")]
    [InlineData("needs a capability id", "--grant", "--json")]
    [InlineData("Unknown option", "--unknown")]
    public async Task Wrong_options_are_refused_for_a_valid_file(string message, params string[] options)
    {
        var result = await ExplainAsync(PureModule, options);

        Assert.Equal(CommandLine.InvalidInput, result.Exit);
        Assert.Contains(message, result.Output + result.Error, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("*")]
    [InlineData("host.message.*", "dotboxd.*")]
    public async Task Wildcard_grants_allow_the_effects_they_cover(params string[] grants)
    {
        var result = await ExplainAsync(
            PluginPackageJsonSerializer.Export(FireDamagePluginPackage.Create()),
            [.. grants.SelectMany(grant => new[] { "--grant", grant })]);

        Assert.True(result.Exit == CommandLine.Accepted, result.Output);
    }

    [Fact]
    public async Task Json_output_keeps_its_field_names_and_values()
    {
        var package = PluginPackageJsonSerializer.Export(FireDamagePluginPackage.Create());
        using var denied = JsonDocument.Parse((await ExplainAsync(package, "--json")).Output);
        var root = denied.RootElement;
        Assert.Equal(
            ["schemaVersion", "moduleId", "accepted", "diagnostics", "diagnosticsTruncated", "capabilities", "bindings",
                "execution", "functions", "operationsTruncated"],
            Names(root));

        var capability = Only(root, "capabilities", "id", "host.message.write");
        Assert.Equal(["id", "allowed", "reason", "detail", "requested", "required", "bindings"], Names(capability));
        Assert.False(capability.GetProperty("allowed").GetBoolean());
        Assert.True(capability.GetProperty("required").GetBoolean());
        Assert.Equal("notGranted", capability.GetProperty("reason").GetString());
        Assert.Equal("host.message.send", Assert.Single(capability.GetProperty("bindings").EnumerateArray()).GetString());

        var binding = Only(root, "bindings", "id", "host.message.send");
        Assert.Equal(["id", "requiredCapability", "baseFuel", "perByteFuel", "maxCallsPerRun", "isAsync"], Names(binding));
        Assert.Equal("host.message.write", binding.GetProperty("requiredCapability").GetString());
        Assert.True(binding.GetProperty("isAsync").GetBoolean());

        var diagnostic = root.GetProperty("diagnostics").EnumerateArray().First();
        Assert.Equal(["code", "message", "severity", "position"], Names(diagnostic));
        Assert.Equal("error", diagnostic.GetProperty("severity").GetString());
    }

    [Theory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    [InlineData("\r")]
    public async Task Package_diagnostics_point_to_the_file(string lineEnding)
    {
        var package = PluginPackageJsonSerializer.Export(FireDamagePluginPackage.Create(), indented: true)
            .Replace("\"host.message.send\"", "\"shop.price\"", StringComparison.Ordinal).ReplaceLineEndings(lineEnding);
        var result = await ExplainAsync(package, "--json", "--grant", "*");

        using var json = JsonDocument.Parse(result.Output);
        var position = Only(json.RootElement, "diagnostics", "code", "E-CALL-UNKNOWN").GetProperty("position");
        var lines = package.ReplaceLineEndings("\n").Split('\n');
        var call = Array.FindIndex(lines, line => line.Contains("shop.price", StringComparison.Ordinal));
        Assert.Equal(call, position.GetProperty("line").GetInt32());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Package_positions_refer_to_the_file(bool indented)
    {
        var package = PluginPackageJsonSerializer.Export(FireDamagePluginPackage.Create(), indented);
        var result = await ExplainAsync(package, "--json");

        using var json = JsonDocument.Parse(result.Output);
        var position = json.RootElement.GetProperty("functions").EnumerateArray()
            .SelectMany(function => function.GetProperty("operations").EnumerateArray())
            .First(operation => operation.GetProperty("name").GetString() == "host.message.send")
            .GetProperty("position");
        var lines = package.ReplaceLineEndings("\n").Split('\n');
        var line = position.GetProperty("line").GetInt32() - 1;
        var node = string.Concat(lines[line..])[(position.GetProperty("column").GetInt32() - 1)..].Replace(" ", "", StringComparison.Ordinal);
        Assert.StartsWith("{\"call\":\"host.message.send\"", node, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Help_succeeds()
    {
        var help = await RunAsync("--help");

        Assert.Equal(CommandLine.Accepted, help.Exit);
        Assert.Contains("Exit codes", help.Output, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData]
    [InlineData("--json")]
    public async Task A_reserved_grant_is_an_argument_error(params string[] options)
    {
        var result = await ExplainAsync(PureModule, ["--grant", "dotboxd.runtime.reentrant", .. options]);

        Assert.Equal(CommandLine.InvalidInput, result.Exit);
        Assert.Contains("reserved", result.Output + result.Error, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData]
    [InlineData("--json")]
    [InlineData("--help")]
    public async Task A_report_that_cannot_be_written_is_an_error(params string[] options)
    {
        await File.WriteAllTextAsync(_path, PureModule);
        using var error = new StringWriter(CultureInfo.InvariantCulture);
        string[] args = ["explain", _path, .. options];

        var exit = await CommandLine.RunAsync(args, new FullWriter(), error);

        Assert.Equal(CommandLine.InvalidInput, exit);
        Assert.Equal(CommandLine.InvalidInput, await CommandLine.RunAsync(args, new FullWriter(), new FullWriter()));
        Assert.Contains("could not be written: disk full", error.ToString(), StringComparison.Ordinal);
    }

    private sealed class FullWriter : StringWriter
    {
        public override Task WriteLineAsync(string? value) => throw new UnauthorizedAccessException("disk full");
    }

    private static JsonElement Only(JsonElement root, string list, string key, string value)
        => Assert.Single(root.GetProperty(list).EnumerateArray(), item => item.GetProperty(key).GetString() == value);

    private static IEnumerable<string> Names(JsonElement item) => item.EnumerateObject().Select(property => property.Name);

    private async Task<(int Exit, string Output, string Error)> ExplainAsync(string input, params string[] options)
    {
        await File.WriteAllTextAsync(_path, input);
        return await RunAsync(["explain", _path, .. options]);
    }

    private static async Task<(int Exit, string Output, string Error)> RunAsync(params string[] args)
    {
        using var output = new StringWriter(CultureInfo.InvariantCulture);
        using var error = new StringWriter(CultureInfo.InvariantCulture);
        var exit = await CommandLine.RunAsync(args, output, error);
        return (exit, output.ToString(), error.ToString());
    }
}
