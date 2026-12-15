using DotBoxD.UI;

namespace DotBoxD.Kernels.Tests.UI;

/// <summary>
/// Regression: every commit re-evaluated every bound kernel, each with a full run budget, even when the
/// kernel's input slot had not changed. Pure binding kernels now re-run only when their input changes.
/// </summary>
public sealed class UiBindingMemoizationTests
{
    [Fact]
    public async Task Pure_binding_kernels_rerun_only_when_their_input_slot_changes()
    {
        var runs = 0;
        using var sandbox = SandboxHost.Create(builder => builder
            .AddDefaultPureBindings()
            .ForwardAuditEventsTo(e =>
            {
                if (e.Kind == "RunSummary")
                {
                    Interlocked.Increment(ref runs);
                }
            }));
        var renderer = new RecordingUiRenderer();
        await using var session = await UiTestFixture.Host(sandbox)
            .InstallAsync(UiTestFixture.Counter(), renderer, TestUiTransport.Echo());
        Assert.Equal(1, Volatile.Read(ref runs));

        // Writes to slots the bound kernel does not read reuse its last result.
        await session.SetInputAsync(4, UiPropertyId.Text, UiValue.FromString("a"));
        await session.SetInputAsync(4, UiPropertyId.Text, UiValue.FromString("ab"));
        await session.SetInputAsync(6, UiPropertyId.Checked, UiValue.FromBoolean(true));
        Assert.Equal(1, Volatile.Read(ref runs));

        // The click runs the event kernel, which changes slot 1, so the bound kernel re-runs once.
        var clicked = await session.DispatchAsync(1);
        Assert.Equal(3, Volatile.Read(ref runs));
        Assert.Equal("1", Assert.Single(renderer.Updates[^1]).Value.Text);
        Assert.Equal(1, UiTestFixture.Slot(clicked, 1).Integer);
    }
}
