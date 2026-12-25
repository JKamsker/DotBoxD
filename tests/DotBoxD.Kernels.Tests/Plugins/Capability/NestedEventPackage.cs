using DotBoxD.Kernels.Model;
using DotBoxD.Kernels.Sandbox;
using DotBoxD.Plugins;

namespace DotBoxD.Kernels.Tests.Plugins;

/// <summary>Hand-written packages, and short names for the IR they are made of.</summary>
internal static class NestedEventPackage
{
    public static readonly SourceSpan Span = new(1, 1);

    public static PluginPackage Create(
        string eventName,
        IReadOnlyList<Parameter> parameters,
        Statement[] shouldHandle,
        string[] capabilities,
        Statement[]? handle = null,
        SandboxFunction[]? helpers = null,
        ExecutionMode mode = ExecutionMode.Interpreted)
    {
        handle ??= [Return(new LiteralExpression(SandboxValue.Unit, Span))];
        var allocates = shouldHandle.Concat(handle)
            .OfType<ReturnStatement>()
            .Any(static returned => Allocates(returned.Value));
        return PluginPackage.Create(
            new PluginManifest(
                "nested-gated",
                $"IEventKernel<{eventName}>",
                mode,
                allocates ? [nameof(SandboxEffect.Cpu), nameof(SandboxEffect.Alloc)] : [nameof(SandboxEffect.Cpu)],
                [],
                [new HookSubscriptionManifest(eventName, "NestedGatedKernel")])
            {
                RequiredCapabilities = capabilities
            },
            new SandboxModule(
                "nested-gated",
                SemVersion.One,
                SemVersion.One,
                [],
                [
                    new SandboxFunction("ShouldHandle", true, parameters, SandboxType.Bool, shouldHandle),
                    new SandboxFunction("Handle", true, parameters, SandboxType.Unit, handle),
                    .. helpers ?? [],
                ],
                new Dictionary<string, string>
                {
                    ["pluginId"] = "nested-gated",
                    ["kernel"] = "NestedGatedKernel"
                }));
    }

    public static ReturnStatement Return(Expression value) => new(value, Span);

    public static VariableExpression Var(string name) => new(name, Span);

    public static LiteralExpression Int(int value) => new(SandboxValue.FromInt32(value), Span);

    public static LiteralExpression Text(string value) => new(SandboxValue.FromString(value), Span);

    public static CallExpression Call(string name, params Expression[] arguments) => new(name, arguments, null, Span);

    public static CallExpression Get(Expression record, int index) => Call("record.get", record, Int(index));

    public static BinaryExpression IsPositive(Expression value) => new(value, ">", Int(0), Span);

    private static bool Allocates(Expression expression)
        => expression switch
        {
            CallExpression call => call.Name is "record.new" or "list.add" || call.Arguments.Any(Allocates),
            BinaryExpression binary => Allocates(binary.Left) || Allocates(binary.Right),
            LiteralExpression literal => literal.Value is StringValue,
            _ => false
        };
}
