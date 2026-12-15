using DotBoxD.Capabilities;
using Xunit;

namespace DotBoxD.Services.Tests.Capabilities;

public sealed class CapabilityAuditBufferTests
{
    [Fact]
    public void RecordBoundsDiagnosticTextFields()
    {
        var identity = new PluginIdentity("audit.plugin", "1.0.0");
        var buffer = new CapabilityAuditBuffer();
        var oversized = new string('x', 512);

        buffer.Record(new CapabilityAuditEvent(
            DateTimeOffset.UtcNow,
            Guid.NewGuid(),
            identity,
            1,
            oversized,
            oversized,
            false,
            oversized));

        var entry = Assert.Single(buffer.Snapshot());
        Assert.Equal(256, entry.Operation.Length);
        Assert.Equal(256, entry.Resource.Length);
        Assert.Equal(256, entry.Reason.Length);
    }
}
