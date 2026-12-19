using DotBoxD.Kernels.Bindings;
using DotBoxD.Kernels.Model;
using DotBoxD.Kernels.Sandbox;
using DotBoxD.Kernels.Validation;
using DotBoxD.Kernels.Validation.Model;

namespace DotBoxD.Kernels.Tests.Validation;

// An untrusted package can chain thousands of functions (f0 -> f1 -> ... -> fN) in well under the import size
// limits. Validation must reject it without recursing once per link: a stack overflow cannot be caught and would take
// down the host process.
public sealed class ModuleValidatorCallDepthTests
{
    private static readonly SourceSpan Span = new(0, 0);

    [Fact]
    public void A_call_chain_within_the_limit_is_accepted()
    {
        var result = new ModuleValidator().Validate(Chain(200), new BindingRegistry([]));

        Assert.DoesNotContain(result.Diagnostics, d => d.Code == "E-CALL-DEPTH");
        Assert.True(result.Succeeded, string.Join("; ", result.Diagnostics.Select(d => d.Code + " " + d.Message)));
    }

    [Fact]
    public void A_call_chain_past_the_limit_is_rejected()
    {
        var result = new ModuleValidator().Validate(Chain(300), new BindingRegistry([]));

        Assert.False(result.Succeeded);
        Assert.Contains(result.Diagnostics, d => d.Code == "E-CALL-DEPTH");
    }

    [Fact]
    public void A_very_long_call_chain_is_rejected_on_a_small_stack_without_overflowing()
    {
        var module = Chain(20_000);
        ModuleValidationResult? result = null;
        var thread = new Thread(() => result = new ModuleValidator().Validate(module, new BindingRegistry([])), 256 * 1024);
        thread.Start();
        thread.Join();

        Assert.NotNull(result);
        Assert.Contains(result.Diagnostics, d => d.Code == "E-CALL-DEPTH");
    }

    // main -> f1 -> f2 -> ... -> f{length-1}; every function returns the next one's result.
    private static SandboxModule Chain(int length)
    {
        var functions = new List<SandboxFunction>(length);
        for (var i = 0; i < length; i++)
        {
            Expression value = i == length - 1
                ? new LiteralExpression(SandboxValue.FromInt32(1), Span)
                : new CallExpression(Name(i + 1), [], null, Span);
            functions.Add(new SandboxFunction(Name(i), IsEntrypoint: i == 0, [], SandboxType.I32, [new ReturnStatement(value, Span)]));
        }

        return new SandboxModule(
            "call-depth",
            SemVersion.One,
            SandboxLanguage.CurrentVersion,
            [],
            functions,
            new Dictionary<string, string>());
    }

    private static string Name(int index) => index == 0 ? "main" : "f" + index.ToString(System.Globalization.CultureInfo.InvariantCulture);
}
