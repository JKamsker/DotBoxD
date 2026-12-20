using DotBoxD.Kernels.Sandbox;
using DotBoxD.Plugins.Runtime.Rpc;

namespace DotBoxD.Kernels.Tests.Plugins.Runtime.Bindings;

// One- and two-parameter host methods with plain scalar parameters get an invoker that reads the arguments straight
// from their sandbox values. It must convert exactly like the general marshaller and leave pending calls unchanged.
public sealed class HostServiceCallTargetTypedTests
{
    [Theory]
    [InlineData(nameof(Service.Echo), true)]
    [InlineData(nameof(Service.Offset), true)]
    [InlineData(nameof(Service.Mix), true)]
    [InlineData(nameof(Service.Pending), true)]
    [InlineData(nameof(Service.None), false)]
    [InlineData(nameof(Service.Three), false)]
    [InlineData(nameof(Service.ListOf), false)]
    [InlineData(nameof(Service.Id), false)]
    [InlineData(nameof(Service.Single), false)]
    public void Only_scalar_one_and_two_parameter_methods_get_a_typed_invoker(string method, bool expected)
        => Assert.Equal(expected, Target(method).TypedInvoker is not null);

    [Fact]
    public void Arguments_reach_the_method_as_their_clr_values()
    {
        var service = new Service();

        var echo = (HostServiceCallTarget.TypedCompletedInvoker1)Target(nameof(Service.Echo)).TypedInvoker!;
        var offset = (HostServiceCallTarget.TypedCompletedInvoker2)Target(nameof(Service.Offset)).TypedInvoker!;
        var mix = (HostServiceCallTarget.TypedCompletedInvoker2)Target(nameof(Service.Mix)).TypedInvoker!;

        Assert.True(echo(service, SandboxValue.FromString("dot-3"), out var echoed));
        Assert.Equal("dot-3", echoed);
        Assert.True(offset(service, SandboxValue.FromString("abc"), SandboxValue.FromInt32(4), out var offsetResult));
        Assert.Equal(7, offsetResult);
        Assert.True(mix(service, SandboxValue.FromInt64(5), SandboxValue.FromBool(true), out var mixed));
        Assert.Equal(10.0, mixed);
        Assert.True(mix(service, SandboxValue.FromInt64(5), SandboxValue.FromBool(false), out mixed));
        Assert.Equal(5.0, mixed);
    }

    [Fact]
    public void A_mismatched_argument_fails_like_the_general_marshaller()
    {
        var echo = (HostServiceCallTarget.TypedCompletedInvoker1)Target(nameof(Service.Echo)).TypedInvoker!;
        var value = SandboxValue.FromInt32(1);

        var expected = Record.Exception(() => KernelRpcMarshaller.FromSandboxValue(value, typeof(string)));
        var actual = Record.Exception(() => echo(new Service(), value, out _));

        Assert.NotNull(expected);
        Assert.IsType(expected.GetType(), actual);
        Assert.Equal(expected.Message, actual!.Message);
    }

    [Fact]
    public async Task Pending_calls_are_read_through_the_return_reader()
    {
        var service = new Service();
        var target = Target(nameof(Service.Pending));
        var pending = (HostServiceCallTarget.TypedCompletedInvoker1)target.TypedInvoker!;

        Assert.False(pending(service, SandboxValue.FromInt32(2), out var raw));
        var read = target.ReadReturnAsync(raw, CancellationToken.None);
        Assert.False(read.IsCompleted);
        service.Completion.SetResult(40);

        Assert.Equal(42, await read);
    }

    private static HostServiceCallTarget Target(string method)
        => new(typeof(Service).GetMethod(method)!);

    public sealed class Service
    {
        public TaskCompletionSource<int> Completion { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public string Echo(string value) => value;

        public ValueTask<int> Offset(string id, int delta) => ValueTask.FromResult(id.Length + delta);

        public double Mix(long value, bool twice) => twice ? value * 2.0 : value;

        public async ValueTask<int> Pending(int extra) => await Completion.Task.ConfigureAwait(false) + extra;

        public int None() => 0;

        public int Three(int a, int b, int c) => a + b + c;

        public int ListOf(List<string> values) => values.Count;

        public Guid Id(Guid value) => value;

        public float Single(float value) => value;
    }
}
