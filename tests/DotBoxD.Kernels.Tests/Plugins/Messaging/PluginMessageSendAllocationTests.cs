using Xunit.Abstractions;

namespace DotBoxD.Kernels.Tests.Plugins.Messaging;

[Collection(AllocationMeasurementCollection.Name)]
[Trait(AllocationMeasurementCollection.TraitName, AllocationMeasurementCollection.TraitValue)]
public sealed class PluginMessageSendAllocationTests(ITestOutputHelper output)
{
    private const int Sends = 1_000;

    [Fact]
    public void Audited_send_stays_within_its_allocation_budget()
    {
        _ = Measure();
        var minimum = long.MaxValue;
        for (var sample = 0; sample < 5; sample++)
        {
            minimum = Math.Min(minimum, Measure());
        }

        var perSend = minimum / (double)Sends;
        output.WriteLine($"audited host.message.send: {perSend} B/send");
        // 394 B when written; an AsyncLocal audit flow or a copied event would each add more than this leaves.
        Assert.InRange(perSend, 1, 440);
    }

    // Includes the arguments, the retained event and the growth of the in-memory sink's list.
    private static long Measure()
    {
        var (context, _, audit) = PluginMessageExplicitAuditTests.Create(new DiscardingSink());
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < Sends; i++)
        {
            PluginMessageExplicitAuditTests.SendCompiled(context);
        }

        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(Sends, audit.EventsWritten);
        return allocated;
    }

    private sealed class DiscardingSink : IPluginMessageSink
    {
        public ValueTask SendAsync(string targetId, string message, CancellationToken cancellationToken = default)
            => ValueTask.CompletedTask;
    }
}
