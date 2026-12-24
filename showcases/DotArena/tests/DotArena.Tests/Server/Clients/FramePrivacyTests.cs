using System.Text.Json;
using DotArena.Server.Clients;

namespace DotArena.Tests.Server.Clients;

/// <summary>A player sees their own power but nothing in a client frame reveals anyone else's.</summary>
public sealed class FramePrivacyTests
{
    [Fact]
    public async Task Frame_contains_own_power_and_no_other_power()
    {
        var fixture = await ServerFixture.CreateAsync(("me", 100, 100, 111), ("other", 200, 100, 98765), ("third", 300, 300, 55555));
        var snapshot = fixture.Harness.World.Snapshot;

        var frame = FrameWriter.Write(snapshot, "me", viewRadius: 1300, [("other", 1)], [], paused: false);
        using var doc = JsonDocument.Parse(frame);
        var root = doc.RootElement;

        Assert.Equal(111, root.GetProperty("me").GetProperty("p").GetInt32());
        var dots = root.GetProperty("d").EnumerateArray().ToArray();
        Assert.Equal(2, dots.Length);
        foreach (var dot in dots)
        {
            // [id, x, y, flags, kind, name] — no power column exists.
            Assert.Equal(6, dot.GetArrayLength());
        }

        var text = System.Text.Encoding.UTF8.GetString(frame);
        Assert.DoesNotContain("98765", text, StringComparison.Ordinal);
        Assert.DoesNotContain("55555", text, StringComparison.Ordinal);
        Assert.Equal(1, root.GetProperty("h")[0][1].GetInt32());
    }

    [Fact]
    public async Task Dots_outside_the_view_radius_are_not_sent()
    {
        var fixture = await ServerFixture.CreateAsync(("me", 100, 100, 100), ("near", 300, 100, 100), ("far", 2300, 2300, 100));

        var frame = FrameWriter.Write(fixture.Harness.World.Snapshot, "me", viewRadius: 500, [], [], paused: false);
        using var doc = JsonDocument.Parse(frame);

        var ids = doc.RootElement.GetProperty("d").EnumerateArray().Select(d => d[0].GetString()!).ToArray();
        Assert.Equal(["near"], ids);
    }
}
