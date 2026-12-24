using DotBoxD.Kernels.Sandbox;

namespace DotBoxD.Kernels.Tests.PluginAnalyzer.HostBinding.Returns;

// A framework host-service binding marshals its DTO return through the cached outbound converter; a hand-written
// binding returns a SandboxValue it built itself. The runtime must charge and reject both returns identically, in
// both execution modes, whatever fast path it takes for either of them.
public sealed class HostBindingReturnChargingParityTests
{
    public static TheoryData<ExecutionMode> Modes() => new() { ExecutionMode.Interpreted, ExecutionMode.Compiled };

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task Flat_record_return_is_charged_identically(ExecutionMode mode)
    {
        var dot = ReturnProbe.Dot("dot-17", "near");

        var (framework, handWritten) = await ReturnProbe.RunBothAsync(
            ReturnProbe.DotBinding, dot, ReturnProbe.DotValue(dot), ReturnProbe.Policy(), mode);

        AssertSameSuccess(framework, handWritten);
        Assert.Equal(7, framework.ResourceUsage.CollectionElements);
        Assert.True(framework.ResourceUsage.StringBytes >= 2 * ("dot-17".Length + "near".Length));
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task Flat_list_return_is_charged_identically(ExecutionMode mode)
    {
        List<string> ids = ["a", "bb", "ccc", "dddd"];

        var (framework, handWritten) = await ReturnProbe.RunBothAsync(
            ReturnProbe.IdsBinding, ids, ReturnProbe.IdsValue(ids), ReturnProbe.Policy(), mode);

        AssertSameSuccess(framework, handWritten);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task Nested_list_return_is_charged_identically(ExecutionMode mode)
    {
        List<ReturnProbe.ProbeDot> dots = [ReturnProbe.Dot("a", "x"), ReturnProbe.Dot("b", "y")];

        var (framework, handWritten) = await ReturnProbe.RunBothAsync(
            ReturnProbe.DotsBinding, dots, ReturnProbe.DotsValue(dots), ReturnProbe.Policy(), mode);

        AssertSameSuccess(framework, handWritten);
    }

    public static TheoryData<ExecutionMode, string, int, long, string> StringLimitCases()
    {
        var data = new TheoryData<ExecutionMode, string, int, long, string>();
        foreach (var mode in new[] { ExecutionMode.Interpreted, ExecutionMode.Compiled })
        {
            data.Add(mode, "dot-17", 3, 1_000_000, "string length budget exhausted");
            data.Add(mode, "dot-17", 1_000, 10, "string byte budget exhausted");
            // The first field already breaks the byte budget; the later, longer field breaks the length limit. The
            // general walk reports the byte budget, and so must every faster path.
            data.Add(mode, "aaaa", 9, 6, "string byte budget exhausted");
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(StringLimitCases))]
    public async Task Oversized_text_is_rejected_identically(
        ExecutionMode mode,
        string id,
        int maxStringLength,
        long maxStringBytes,
        string message)
    {
        var dot = ReturnProbe.Dot(id, "bbbbbbbbbb");
        var policy = ReturnProbe.Policy(p => p.WithMaxStringLength(maxStringLength).WithMaxTotalStringBytes(maxStringBytes));

        var (framework, handWritten) = await ReturnProbe.RunBothAsync(
            ReturnProbe.DotBinding, dot, ReturnProbe.DotValue(dot), policy, mode);

        AssertSameFailure(framework, handWritten, SandboxErrorCode.QuotaExceeded, message);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task Overlong_list_is_rejected_identically(ExecutionMode mode)
    {
        List<string> ids = ["a", "b", "c", "d", "e"];

        var (framework, handWritten) = await ReturnProbe.RunBothAsync(
            ReturnProbe.IdsBinding, ids, ReturnProbe.IdsValue(ids), ReturnProbe.Policy(p => p.WithMaxListLength(4)), mode);

        AssertSameFailure(framework, handWritten, SandboxErrorCode.QuotaExceeded, "list length budget exhausted");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task Record_beyond_the_collection_element_budget_is_rejected_identically(ExecutionMode mode)
    {
        var dot = ReturnProbe.Dot("dot", "x");
        var policy = ReturnProbe.Policy(p => p.WithMaxTotalCollectionElements(6));

        var (framework, handWritten) = await ReturnProbe.RunBothAsync(
            ReturnProbe.DotBinding, dot, ReturnProbe.DotValue(dot), policy, mode);

        AssertSameFailure(framework, handWritten, SandboxErrorCode.QuotaExceeded, "collection element budget exhausted");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task Return_deeper_than_the_depth_limit_is_rejected_identically(ExecutionMode mode)
    {
        List<ReturnProbe.ProbeDot> dots = [ReturnProbe.Dot("a", "x")];
        var policy = ReturnProbe.Policy(p => p.WithMaxCollectionDepth(1));

        var (framework, handWritten) = await ReturnProbe.RunBothAsync(
            ReturnProbe.DotsBinding, dots, ReturnProbe.DotsValue(dots), policy, mode);

        AssertSameFailure(framework, handWritten, SandboxErrorCode.QuotaExceeded, "collection depth budget exhausted");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task Non_finite_number_from_a_framework_dto_is_rejected(ExecutionMode mode)
    {
        // SandboxValue.FromDouble refuses a non-finite number, so only the framework path can meet one.
        var dot = ReturnProbe.Dot("dot", "x") with { Heat = double.NaN };

        var (framework, _) = await ReturnProbe.RunBothAsync(
            ReturnProbe.DotBinding, dot, SandboxValue.Unit, ReturnProbe.Policy(), mode);

        Assert.False(framework.Succeeded);
        Assert.Equal(SandboxErrorCode.BindingFailure, framework.Error!.Code);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task Hand_written_record_with_a_mistyped_field_is_rejected(ExecutionMode mode)
    {
        var dot = ReturnProbe.Dot("dot", "x");
        var mistyped = SandboxValue.FromRecord(
        [
            SandboxValue.FromInt32(17), SandboxValue.FromString("x"), SandboxValue.FromInt32(dot.X),
            SandboxValue.FromInt64(dot.Score), SandboxValue.FromBool(dot.Alive), SandboxValue.FromDouble(dot.Heat),
            SandboxValue.FromGuid(dot.Tag)
        ]);

        var (framework, handWritten) = await ReturnProbe.RunBothAsync(
            ReturnProbe.DotBinding, dot, mistyped, ReturnProbe.Policy(), mode);

        Assert.True(framework.Succeeded, framework.Error?.SafeMessage);
        Assert.False(handWritten.Succeeded);
        AssertRejectedReturn(handWritten, mode);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task Hand_written_list_of_the_wrong_item_type_is_rejected(ExecutionMode mode)
    {
        List<string> ids = ["a"];
        var mistyped = SandboxValue.FromList([SandboxValue.FromInt32(1)], SandboxType.I32);

        var (_, handWritten) = await ReturnProbe.RunBothAsync(
            ReturnProbe.IdsBinding, ids, mistyped, ReturnProbe.Policy(), mode);

        Assert.False(handWritten.Succeeded);
        AssertRejectedReturn(handWritten, mode);
    }

    // The hand-written binding audits success before its return is validated. The compiled runner reports the
    // validation failure; the interpreter's result boundary rejects the success-then-failure audit trail and reports a
    // host failure instead (as it did before any return fast path existed). Either way nothing is returned.
    private static void AssertRejectedReturn(SandboxExecutionResult result, ExecutionMode mode)
    {
        Assert.False(result.Succeeded);
        Assert.Null(result.Value);
        Assert.Equal(
            mode == ExecutionMode.Compiled ? SandboxErrorCode.BindingFailure : SandboxErrorCode.HostFailure,
            result.Error!.Code);
    }

    private static void AssertSameSuccess(SandboxExecutionResult framework, SandboxExecutionResult handWritten)
    {
        Assert.True(framework.Succeeded, framework.Error?.SafeMessage);
        Assert.True(handWritten.Succeeded, handWritten.Error?.SafeMessage);
        Assert.Equal(handWritten.Value, framework.Value);
        AssertSameCharges(framework.ResourceUsage, handWritten.ResourceUsage);
    }

    private static void AssertSameFailure(
        SandboxExecutionResult framework,
        SandboxExecutionResult handWritten,
        SandboxErrorCode code,
        string message)
    {
        Assert.False(framework.Succeeded);
        Assert.False(handWritten.Succeeded);
        Assert.Equal(code, framework.Error!.Code);
        Assert.Equal(code, handWritten.Error!.Code);
        Assert.Contains(message, framework.Error.SafeMessage, StringComparison.Ordinal);
        Assert.Equal(framework.Error.SafeMessage, handWritten.Error.SafeMessage);
        AssertSameCharges(framework.ResourceUsage, handWritten.ResourceUsage);
    }

    private static void AssertSameCharges(SandboxResourceUsage framework, SandboxResourceUsage handWritten)
    {
        Assert.Equal(handWritten.FuelUsed, framework.FuelUsed);
        Assert.Equal(handWritten.AllocatedBytes, framework.AllocatedBytes);
        Assert.Equal(handWritten.CollectionElements, framework.CollectionElements);
        Assert.Equal(handWritten.StringBytes, framework.StringBytes);
        Assert.Equal(handWritten.HostCalls, framework.HostCalls);
    }
}
