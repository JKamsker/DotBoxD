using System.Text;
using DotBoxD.Kernels.Model;
using DotBoxD.Kernels.Policies;
using DotBoxD.Kernels.Sandbox;
using DotBoxD.Kernels.Serialization.Json.Hosting;
using DotBoxD.Kernels.Tests._TestSupport;

namespace DotBoxD.Kernels.Tests.Validation;

// Validation runs on the host, on input an untrusted peer chose. What it costs must follow the size of the
// module, not a shape picked to make a small module expensive.
public sealed class ValidationCostTests
{
    // list.of(list.of(...)) assigned to a fresh local, repeated: each statement used to add nesting to an inferred
    // type nobody depth-checked, and every mismatch then rendered that whole type into its own message. A 30 KB
    // module produced gigabytes of strings.
    [Fact]
    public async Task A_type_inferred_from_nested_calls_cannot_grow_without_limit()
    {
        var statements = new StringBuilder("""{ "op": "set", "name": "a0", "value": { "i32": 1 } }""");
        for (var local = 1; local <= 24; local++)
        {
            var value = $$"""{ "var": "a{{local - 1}}" }""";
            for (var level = 0; level < 20; level++)
            {
                value = $$"""{ "call": "list.of", "args": [{{value}}] }""";
            }

            statements.Append(',').Append($$"""{ "op": "set", "name": "a{{local}}", "value": {{value}} }""");
        }

        var mismatched = string.Join(',', Enumerable.Repeat("""{ "i32": 1 }""", 800));
        statements.Append(',').Append($$"""{ "op": "expr", "value": { "call": "list.of", "args": [{ "var": "a24" }, {{mismatched}}] } }""");
        var json = Module($$"""{ "id": "main", "visibility": "entrypoint", "parameters": [], "returnType": "I32", "body": [{{statements}}, { "op": "return", "value": { "i32": 0 } }] }""");
        var host = SandboxTestHost.Create();
        var module = await host.ImportJsonAsync(json);
        var before = GC.GetTotalAllocatedBytes(precise: true);

        var ex = await Assert.ThrowsAsync<SandboxValidationException>(async () =>
            await host.PrepareAsync(module, SandboxPolicyBuilder.Create().Build()));

        var allocated = GC.GetTotalAllocatedBytes(precise: true) - before;
        Assert.Contains(ex.Diagnostics, d => d.Code == "E-TYPE-UNKNOWN" && d.Message.Contains("nested too deeply", StringComparison.Ordinal));
        Assert.All(ex.Diagnostics, d => Assert.InRange(d.Message.Length, 1, 600));
        Assert.InRange(ex.Message.Length, 1, 32 * 1024);
        Assert.InRange(allocated, 0, 64L * 1024 * 1024);
    }

    [Fact]
    public void A_type_is_shown_in_messages_without_building_all_of_it()
    {
        var deep = SandboxType.I32;
        for (var level = 0; level < 5_000; level++)
        {
            deep = SandboxType.List(deep);
        }

        var wide = SandboxType.Record([.. Enumerable.Range(0, 2_000).Select(_ => SandboxType.String)]);

        Assert.Equal("List<I32>", SandboxType.List(SandboxType.I32).ToDisplayString());
        Assert.InRange(deep.ToDisplayString().Length, 1, 161);
        Assert.EndsWith("…", deep.ToDisplayString(), StringComparison.Ordinal);
        Assert.InRange(wide.ToDisplayString(40).Length, 1, 41);
    }

    [Fact]
    public void A_validation_failure_spells_out_a_bounded_number_of_diagnostics()
    {
        var diagnostics = Enumerable.Range(0, 500).Select(i => new SandboxDiagnostic("E-TEST", "problem " + i)).ToArray();

        var ex = new SandboxValidationException(diagnostics);

        Assert.Equal(500, ex.Diagnostics.Count);
        Assert.Contains("problem 31", ex.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("problem 32", ex.Message, StringComparison.Ordinal);
        Assert.Contains("(and 468 more)", ex.Message, StringComparison.Ordinal);
    }

    // The call-depth limit counts function hops and the JSON depth limit counts nesting inside one function; the
    // validator recurses through both at once. On a thread with a small stack that used to end the process.
    [Fact]
    public void Deep_call_chains_of_deep_expressions_fail_validation_instead_of_overflowing_the_stack()
    {
        const int Functions = 200;
        var functions = new StringBuilder();
        for (var i = 0; i < Functions; i++)
        {
            var value = i == Functions - 1 ? """{ "i32": 1 }""" : $$"""{ "call": "f{{i + 1}}", "args": [] }""";
            for (var level = 0; level < 40; level++)
            {
                value = $$"""{ "unary": "-", "operand": {{value}} }""";
            }

            var visibility = i == 0 ? "entrypoint" : "private";
            functions.Append(i == 0 ? string.Empty : ",").Append(
                $$"""{ "id": "f{{i}}", "visibility": "{{visibility}}", "parameters": [], "returnType": "I32", "body": [{ "op": "return", "value": {{value}} }] }""");
        }

        Exception? failure = null;
        var completed = false;
        var thread = new Thread(
            () =>
            {
                try
                {
                    var host = SandboxTestHost.Create();
                    var module = host.ImportJsonAsync(Module(functions.ToString())).AsTask().GetAwaiter().GetResult();
                    host.PrepareAsync(module, SandboxPolicyBuilder.Create().Build()).AsTask().GetAwaiter().GetResult();
                    completed = true;
                }
                catch (Exception ex)
                {
                    failure = ex;
                }
            },
            maxStackSize: 256 * 1024);
        thread.Start();
        thread.Join();

        // Reaching this line is the point: the process is still alive. With this little stack the module is refused.
        Assert.False(completed);
        Assert.IsNotType<StackOverflowException>(failure);
        Assert.True(
            failure is InsufficientExecutionStackException ||
            failure is SandboxValidationException validation && validation.Diagnostics.Any(d => d.Code is "E-IR-DEPTH" or "E-CALL-DEPTH"),
            failure?.ToString());
    }

    // Names are copied into every path, message and key built from them; one 64 KB function id used to make the
    // work after validation grow with name length times module size.
    [Theory]
    [InlineData("function")]
    [InlineData("local")]
    [InlineData("call")]
    public async Task Over_long_names_are_refused(string where)
    {
        var name = new string('n', 300);
        var json = where switch
        {
            "function" => Module($$"""{ "id": "{{name}}", "visibility": "entrypoint", "parameters": [], "returnType": "I32", "body": [{ "op": "return", "value": { "i32": 0 } }] }"""),
            "local" => Module($$"""{ "id": "main", "visibility": "entrypoint", "parameters": [], "returnType": "I32", "body": [{ "op": "set", "name": "{{name}}", "value": { "i32": 0 } }, { "op": "return", "value": { "i32": 0 } }] }"""),
            _ => Module($$"""{ "id": "main", "visibility": "entrypoint", "parameters": [], "returnType": "I32", "body": [{ "op": "return", "value": { "call": "{{name}}", "args": [] } }] }"""),
        };
        var host = SandboxTestHost.Create();
        var module = await host.ImportJsonAsync(json);

        var ex = await Assert.ThrowsAsync<SandboxValidationException>(async () =>
            await host.PrepareAsync(module, SandboxPolicyBuilder.Create().Build()));

        Assert.Contains(ex.Diagnostics, d => d.Code == "E-IR-ID" && d.Message.Contains("256", StringComparison.Ordinal));
        Assert.InRange(ex.Message.Length, 1, 2_000);
    }

    [Fact]
    public void A_cut_type_name_never_ends_in_half_a_surrogate_pair()
    {
        var type = SandboxType.Scalar("A" + string.Concat(Enumerable.Repeat("\U0001F600", 100)));

        var shown = type.ToDisplayString(10);

        Assert.False(char.IsHighSurrogate(shown[^2]), shown);
        Assert.EndsWith("…", shown, StringComparison.Ordinal);
    }

    private static string Module(string functions)
        => $$"""{ "id": "validation-cost", "version": "1.0.0", "functions": [{{functions}}] }""";
}
