using System.Text;
using System.Text.Json;
using DotBoxD.Cli;

namespace DotBoxD.Kernels.Tests.Tooling;

// A small hostile file must not turn into a huge report.
public sealed partial class CommandLineTests
{
    [Fact]
    public async Task Oversized_and_undecodable_files_are_invalid_input()
    {
        var oversized = await ExplainAsync(PureModule + new string(' ', 1_100_000));
        Assert.Equal(CommandLine.InvalidInput, oversized.Exit);
        Assert.Contains("1 MiB", oversized.Error, StringComparison.Ordinal);

        await File.WriteAllBytesAsync(_path, Encoding.Latin1.GetBytes(PureModule.Replace("example", "ex\u00E9", StringComparison.Ordinal)));
        var undecodable = await RunAsync("explain", _path);
        Assert.Equal(CommandLine.InvalidInput, undecodable.Exit);
        Assert.Contains("[E9]", undecodable.Error, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Duplicate_parameters_of_a_long_function_id_stay_a_short_report(bool json)
    {
        var parameters = string.Join(',', Enumerable.Range(0, 9_000).Select(i => $$"""{"name":"p{{i / 2}}","type":"I32"}"""));
        var input = PureModule.Replace("main", new string('f', 60_000), StringComparison.Ordinal)
            .Replace("\"parameters\":[]", $"\"parameters\":[{parameters}]", StringComparison.Ordinal);

        var result = await ExplainAsync(input, json ? ["--json"] : []);

        Assert.Equal(CommandLine.Rejected, result.Exit);
        Assert.Contains("function id is longer than 256 characters", result.Output, StringComparison.Ordinal);
        Assert.InRange(result.Output.Length, 1, 200_000);
    }

    [Fact]
    public async Task Many_subscriptions_with_a_long_kernel_name_stay_a_short_error()
    {
        var subscriptions = string.Join(',', Enumerable.Repeat("""{"event":"e","kernel":"k"}""", 5_000));
        var input = $$$"""
            {"manifest":{"pluginId":"example","contract":"IEventKernel<e>","mode":"Auto","effects":["Cpu"],"liveSettings":[],
            "subscriptions":[{{{subscriptions}}}]},"module":{{{PureModule[..^1]}}},
            "metadata":{"pluginId":"example","kernel":"{{{new string('K', 60_000)}}}"} } }
            """;

        var result = await ExplainAsync(input);

        Assert.Equal(CommandLine.InvalidInput, result.Exit);
        Assert.Contains("exactly one hook subscription", result.Error, StringComparison.Ordinal);
        Assert.InRange(result.Error.Length, 1, 10_000);
    }

    [Fact]
    public async Task A_json_error_does_not_repeat_a_long_value()
    {
        var input = PureModule.Replace("1.0.0", new string('9', 60_000), StringComparison.Ordinal);

        var result = await ExplainAsync(input, "--json");

        Assert.Equal(CommandLine.InvalidInput, result.Exit);
        Assert.InRange(result.Output.Length, 1, 5_000);
    }

    [Fact]
    public async Task A_long_list_of_problems_is_cut()
    {
        const string call = """{"op":"return","value":{"call":"shop.price","args":[]}}""";
        var bad = string.Join(',', Enumerable.Repeat(call, 300));
        var input = PureModule.Replace("""{"op":"return","value":{"i32":42}}""", bad, StringComparison.Ordinal);
        var result = await ExplainAsync(input);

        Assert.Equal(CommandLine.Rejected, result.Exit);
        Assert.Matches(@"\(and \d+ more\)", result.Output);
        Assert.Equal(100, result.Output.Split('\n').Count(line => line.StartsWith("  E-", StringComparison.Ordinal)));
        Assert.Contains("  E-CALL-UNKNOWN (2:", result.Output, StringComparison.Ordinal);

        using var json = JsonDocument.Parse((await ExplainAsync(input, "--json")).Output);
        Assert.Equal(100, json.RootElement.GetProperty("diagnostics").GetArrayLength());
        Assert.True(json.RootElement.GetProperty("diagnosticsTruncated").GetBoolean());
    }

    [Fact]
    public async Task A_long_function_id_is_not_repeated_for_every_operation()
    {
        var body = string.Join(',', Enumerable.Repeat("{\"op\":\"break\"}", 2_000));
        var input = PureModule.Replace("main", new string('f', 8_000), StringComparison.Ordinal)
            .Replace("{\"op\":\"return\",\"value\":{\"i32\":42}}", body, StringComparison.Ordinal);

        var result = await ExplainAsync(input, "--json");

        Assert.Equal(CommandLine.Rejected, result.Exit);
        Assert.InRange(result.Output.Length, 100_000, 1_000_000);
    }
}
