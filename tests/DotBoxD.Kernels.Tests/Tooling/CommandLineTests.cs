using System.Globalization;
using System.Text.Json;
using DotBoxD.Cli;
using DotBoxD.Plugins.Json;

namespace DotBoxD.Kernels.Tests.Tooling;

public sealed class CommandLineTests : IDisposable
{
    private const string PureModule = """
        {"id":"example","version":"1.0.0","functions":[{"id":"main","visibility":"entrypoint","parameters":[],
        "returnType":"I32","body":[{"op":"return","value":{"i32":42}}]}]}
        """;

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
    public async Task Json_output_is_one_versioned_object()
    {
        var result = await ExplainAsync(PureModule, "--json");

        Assert.Equal(CommandLine.Accepted, result.Exit);
        using var json = JsonDocument.Parse(result.Output);
        Assert.Equal(1, json.RootElement.GetProperty("schemaVersion").GetInt32());
        Assert.Equal("example", json.RootElement.GetProperty("moduleId").GetString());
        Assert.True(json.RootElement.GetProperty("accepted").GetBoolean());
        Assert.Equal("return", json.RootElement.GetProperty("operations")[0].GetProperty("kind").GetString());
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

    [Fact]
    public async Task Text_output_escapes_control_and_direction_characters()
    {
        var result = await ExplainAsync(PureModule.Replace("example", @"\u001b[31mx\nResult: accepted\u202e", StringComparison.Ordinal));

        Assert.Contains(@"Module: \u001b[31mx\u000aResult: accepted\u202e", result.Output, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("null")]
    [InlineData("{")]
    [InlineData("{}")]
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
    [InlineData("explain", "a", "b")]
    [InlineData("explain", "a", "--grant")]
    [InlineData("explain", "a", "--grant", "--json")]
    [InlineData("explain", "a", "--unknown")]
    [InlineData("explain", "/missing/package.json")]
    public async Task Wrong_arguments_exit_with_two(params string[] args)
        => Assert.Equal(CommandLine.InvalidInput, (await RunAsync(args)).Exit);

    [Fact]
    public async Task Help_succeeds()
        => Assert.Contains("Exit codes", (await RunAsync("--help")).Output, StringComparison.Ordinal);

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
