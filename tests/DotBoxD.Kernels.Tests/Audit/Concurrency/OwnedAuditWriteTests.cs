using DotBoxD.Kernels.Bindings;
using DotBoxD.Kernels.Sandbox;

namespace DotBoxD.Kernels.Tests.Audit;

/// <summary>
/// Framework-created audit events are numbered in place instead of being copied with their sequence number. That
/// must stay invisible: caller-supplied events are still copied and never change, and the recorded trail keeps one
/// gap-free sequence in list order however owned and public writes interleave.
/// </summary>
public sealed class OwnedAuditWriteTests
{
    [Fact]
    public void Public_write_copies_the_callers_event_and_leaves_it_unnumbered()
    {
        var sink = new InMemoryAuditSink();
        var auditEvent = EventFor(SandboxRunId.New(), "public");

        sink.Write(auditEvent);
        sink.Write(auditEvent);

        Assert.Equal(0, auditEvent.SequenceNumber);
        Assert.Equal([1L, 2L], sink.Events.Select(e => e.SequenceNumber));
        Assert.All(sink.Events, e => Assert.NotSame(auditEvent, e));
        Assert.All(sink.Events, e => Assert.Equal(auditEvent with { SequenceNumber = e.SequenceNumber }, e));
    }

    [Fact]
    public void Owned_write_numbers_the_event_in_sequence_with_public_writes()
    {
        var sink = new InMemoryAuditSink();
        var runId = SandboxRunId.New();
        var owned = EventFor(runId, "owned");

        sink.Write(EventFor(runId, "first"));
        OwnedAuditWrites.Write(sink, owned);
        sink.Write(EventFor(runId, "third"));

        var events = sink.Events;
        Assert.Equal([1L, 2L, 3L], events.Select(e => e.SequenceNumber));
        Assert.Equal(["first", "owned", "third"], events.Select(e => e.ResourceId));
        Assert.Same(owned, events[1]);
        Assert.Equal(2, owned.SequenceNumber);
    }

    [Fact]
    public void Owned_write_to_a_custom_sink_uses_its_public_write_unchanged()
    {
        var sink = new RecordingSink();
        var owned = EventFor(SandboxRunId.New(), "owned");

        OwnedAuditWrites.Write(sink, owned);

        Assert.Same(owned, Assert.Single(sink.Written));
        Assert.Equal(0, owned.SequenceNumber);
    }

    [Fact]
    public async Task Concurrent_owned_and_public_writes_keep_one_gap_free_sequence_in_list_order()
    {
        const int writers = 8;
        const int eventsPerWriter = 5_000;
        var sink = new InMemoryAuditSink();
        var runId = SandboxRunId.New();
        using var start = new ManualResetEventSlim();

        var tasks = Enumerable.Range(0, writers)
            .Select(writer => Task.Run(() =>
            {
                start.Wait();
                for (var index = 0; index < eventsPerWriter; index++)
                {
                    var auditEvent = EventFor(runId, $"{writer}:{index}");
                    if ((writer + index) % 2 == 0)
                    {
                        OwnedAuditWrites.Write(sink, auditEvent);
                    }
                    else
                    {
                        sink.Write(auditEvent);
                    }
                }
            }))
            .ToArray();
        start.Set();
        await Task.WhenAll(tasks);

        var events = sink.Events;
        Assert.Equal(writers * eventsPerWriter, events.Count);
        Assert.Equal(writers * eventsPerWriter, sink.EventsWritten);
        for (var i = 0; i < events.Count; i++)
        {
            Assert.Equal(i + 1, events[i].SequenceNumber);
        }

        Assert.Equal(events.Count, events.Select(e => e.ResourceId).Distinct(StringComparer.Ordinal).Count());
    }

    private static SandboxAuditEvent EventFor(SandboxRunId runId, string resourceId)
        => new(
            runId,
            BindingAuditKinds.BindingCall,
            DateTimeOffset.UnixEpoch,
            Success: true,
            BindingId: "test.owned",
            ResourceId: resourceId);

    private sealed class RecordingSink : IAuditSink
    {
        public List<SandboxAuditEvent> Written { get; } = [];

        public long EventsWritten => Written.Count;

        public void Write(SandboxAuditEvent auditEvent) => Written.Add(auditEvent);

        public bool HasBindingAuditSince(
            BindingDescriptor descriptor,
            long checkpoint,
            bool success,
            SandboxErrorCode? expectedErrorCode,
            SandboxRunId runId,
            string moduleHash,
            string policyHash)
            => false;
    }
}
