using System.Globalization;
using DotBoxD.Kernels.Bindings;

namespace DotBoxD.Kernels.Tests.Audit;

// BindingAuditFields.Create returns an immutable field map instead of a dictionary. It must read exactly like
// the dictionary it replaced.
public sealed class BindingAuditFieldMapTests
{
    private static readonly DateTimeOffset StartedAt = DateTimeOffset.UtcNow;

    [Fact]
    public void Map_enumerates_like_the_dictionary_it_replaced()
    {
        var map = BindingAuditFields.Create("host-service", StartedAt, "module", "policy", deterministic: true, 3, 4);
        var dictionary = BindingAuditFields.CreateMutable(
            "host-service", StartedAt, "module", "policy", deterministic: true, extraCapacity: 0, 3, 4);

        Assert.Equal(dictionary, map);
        Assert.Equal(dictionary.Keys, map.Keys);
        Assert.Equal(dictionary.Values, map.Values);
        Assert.Equal(dictionary.Count, map.Count);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1_234)]
    public void Plugin_message_map_reads_like_the_dictionary_it_replaced(int messageLength)
    {
        var map = BindingAuditFields.CreateForPluginMessage(
            StartedAt, "module", "policy", deterministic: true, messageLength);
        var dictionary = BindingAuditFields.CreateMutable(
            "plugin-message", StartedAt, "module", "policy", deterministic: true, extraCapacity: 1);
        dictionary["messageLength"] = messageLength.ToString(CultureInfo.InvariantCulture);

        Assert.Equal(dictionary, map);
        Assert.Equal(dictionary.Count, map.Count);
        Assert.Equal(dictionary["messageLength"], map["messageLength"]);
        Assert.False(BindingAuditFields.Create("kind", StartedAt).ContainsKey("messageLength"));
    }

    [Fact]
    public void Map_skips_absent_optional_fields()
    {
        var map = BindingAuditFields.Create("host-service", StartedAt, deterministic: true);

        Assert.Equal(["resourceKind", "durationMs"], map.Keys);
        Assert.False(map.ContainsKey("bytesRead"));
        Assert.False(map.TryGetValue("moduleHash", out _));
        Assert.Throws<KeyNotFoundException>(() => map["policyHash"]);
    }

    [Fact]
    public void Map_formats_a_measured_duration_like_the_dictionary()
    {
        var map = BindingAuditFields.Create("host-service", StartedAt.AddMilliseconds(-5));

        var text = map["durationMs"];
        Assert.Equal(3, text.Length - text.IndexOf('.', StringComparison.Ordinal) - 1);
        Assert.True(double.Parse(text, CultureInfo.InvariantCulture) >= 5);
        Assert.Same(text, map["durationMs"]);
    }

    [Fact]
    public void Map_keeps_the_dictionary_argument_checks()
    {
        Assert.ThrowsAny<ArgumentException>(() => BindingAuditFields.Create(" ", StartedAt));
        Assert.Throws<ArgumentOutOfRangeException>(() => BindingAuditFields.Create("kind", StartedAt, bytesRead: -1));
        Assert.Throws<ArgumentNullException>(() => BindingAuditFields.Create("kind", StartedAt, null!, "policy", false));
    }

    [Fact]
    public void Audit_event_adopts_the_map_without_copying()
    {
        var map = BindingAuditFields.Create("host-service", StartedAt, "module", "policy", deterministic: true);

        var auditEvent = new SandboxAuditEvent(SandboxRunId.New(), "BindingCall", StartedAt, true, Fields: map);

        Assert.Same(map, auditEvent.Fields);
    }

    [Theory]
    [InlineData("module", "policy", true)]
    [InlineData("other", "policy", false)]
    [InlineData("module", "other", false)]
    public void Required_field_check_agrees_for_map_and_dictionary(string moduleHash, string policyHash, bool expected)
    {
        var map = BindingAuditFields.Create("host-service", StartedAt, "module", "policy", deterministic: false);
        var dictionary = new Dictionary<string, string>(map, StringComparer.Ordinal);

        Assert.Equal(expected, BindingAuditFieldMap.HasRequiredFields(map, moduleHash, policyHash));
        Assert.Equal(expected, BindingAuditFieldMap.HasRequiredFields(dictionary, moduleHash, policyHash));
    }
}
