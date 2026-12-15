using System.Globalization;
using DotArena.Contracts.Ui;
using DotBoxD.UI;
using DotBoxD.UI.Authoring;

namespace DotArena.Plugins.Perks.Scanner;

/// <summary>
/// The Scanner's HUD panel, contributed as a data-only <see cref="UiPackage"/>. The host renders it with its own
/// trusted Blazor renderer; the handlers below are lowered to restricted IR and run host-side. They can read the
/// viewing player's own scanner summary through <see cref="ScannerUiBindings"/> — and nothing else in the game.
/// </summary>
internal sealed partial class ScannerPanel : IUiComponent
{
    public static UiPackage Package()
    {
        var builder = new UiBuilder();
        return builder.Build(new ScannerPanel().Render(builder));
    }

    public UiElement Render(UiBuilder builder)
    {
        var scans = builder.State(0);
        var summary = builder.Kernel(SummaryUiKernel(), scans);
        var refresh = builder.Kernel(RefreshUiKernel(), scans);
        return builder.Border(
            builder.Stack(
                builder.Text("Scanner (plugin UI)"),
                builder.Text(summary),
                builder.Button("Refresh", refresh, scans)),
            padding: 6);
    }

    [UiLocalHandler]
    private static int Refresh(int scans) => scans + 1;

    [UiLocalHandler]
    private static string Summary(int scans)
        => "weaker " + ScannerUiBindings.Weaker().ToString(CultureInfo.InvariantCulture)
            + " | similar " + ScannerUiBindings.Similar().ToString(CultureInfo.InvariantCulture)
            + " | stronger " + ScannerUiBindings.Stronger().ToString(CultureInfo.InvariantCulture);
}
