namespace DotBoxD.Kernels.Tests.Plugins.Runtime.Bindings;

// Host-service bindings read a synchronously completed return without boxing the task; anything else must reach
// ReadReturnAsync unchanged, so pending, faulted and cancelled calls behave as before.
public sealed class HostServiceCallTargetCompletedTests
{
    [Theory]
    [InlineData(nameof(Service.Sync), 42)]
    [InlineData(nameof(Service.CompletedValueTask), 42)]
    [InlineData(nameof(Service.CompletedTask), 42)]
    [InlineData(nameof(Service.Act), null)]
    [InlineData(nameof(Service.CompletedVoidValueTask), null)]
    [InlineData(nameof(Service.CompletedVoidTask), null)]
    public void Completed_calls_return_their_payload(string method, int? expected)
    {
        var service = new Service();

        var completed = Target(method).TryInvokeCompleted(service, [], out var result);

        Assert.True(completed);
        Assert.Equal(expected, (int?)result);
        Assert.Equal(1, service.Calls);
    }

    [Theory]
    [InlineData(nameof(Service.PendingValueTask))]
    [InlineData(nameof(Service.PendingTask))]
    public async Task Pending_calls_are_read_through_the_return_reader(string method)
    {
        var service = new Service();
        var target = Target(method);

        var completed = target.TryInvokeCompleted(service, [], out var raw);
        Assert.False(completed);
        var read = target.ReadReturnAsync(raw, CancellationToken.None);
        Assert.False(read.IsCompleted);
        service.Pending.SetResult(7);

        Assert.Equal(7, await read);
    }

    [Theory]
    [InlineData(nameof(Service.FaultedValueTask))]
    [InlineData(nameof(Service.FaultedTask))]
    public async Task Faulted_calls_surface_their_exception_from_the_return_reader(string method)
    {
        var target = Target(method);

        var completed = target.TryInvokeCompleted(new Service(), [], out var raw);

        Assert.False(completed);
        await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await target.ReadReturnAsync(raw, CancellationToken.None));
    }

    [Fact]
    public void Arguments_are_passed_and_synchronous_exceptions_propagate()
    {
        var target = Target(nameof(Service.Echo));

        Assert.True(target.TryInvokeCompleted(new Service(), ["dot-3"], out var echoed));
        Assert.Equal("dot-3", echoed);
        Assert.Throws<InvalidOperationException>(() =>
            Target(nameof(Service.Throws)).TryInvokeCompleted(new Service(), [], out _));
    }

    private static HostServiceCallTarget Target(string method)
        => new(typeof(Service).GetMethod(method)!);

    public sealed class Service
    {
        public int Calls { get; private set; }

        public TaskCompletionSource<int> Pending { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public int Sync() => ++Calls * 42;

        public void Act() => Calls++;

        public ValueTask<int> CompletedValueTask() => ValueTask.FromResult(++Calls * 42);

        public Task<int> CompletedTask() => Task.FromResult(++Calls * 42);

        public ValueTask CompletedVoidValueTask()
        {
            Calls++;
            return ValueTask.CompletedTask;
        }

        public Task CompletedVoidTask()
        {
            Calls++;
            return Task.CompletedTask;
        }

        public ValueTask<int> PendingValueTask() => new(Pending.Task);

        public Task<int> PendingTask() => Pending.Task;

        public ValueTask<int> FaultedValueTask() => ValueTask.FromException<int>(new InvalidOperationException("boom"));

        public Task<int> FaultedTask() => Task.FromException<int>(new InvalidOperationException("boom"));

        public string Echo(string value) => value;

        public int Throws() => throw new InvalidOperationException("boom");
    }
}
