using DotArena.Contracts.Ipc;

namespace DotArena.Server.Plugins.Services;

/// <summary>
/// Sensing reports are numbers a plugin made up, shown on the operator page. They are checked before they are
/// kept: a NaN or infinite time cannot be written as JSON, so one such report would otherwise break the operator's
/// state endpoint for as long as it stayed stored.
/// </summary>
internal static class SensingReports
{
    private const int MaxCount = 100_000_000;
    private const double MaxElapsedMs = 86_400_000;

    /// <summary>The report with every number in a displayable range, or <see langword="null"/> if it is not usable.</summary>
    public static SensingReport? Sane(SensingReport? report)
        => report is { Mode: >= SensingModes.PerEntityRpc and <= SensingModes.Pushdown } &&
           double.IsFinite(report.ElapsedMs) && report.ElapsedMs >= 0
            ? report with
            {
                Bots = Math.Clamp(report.Bots, 0, MaxCount),
                Iterations = Math.Clamp(report.Iterations, 0, MaxCount),
                RoundTrips = Math.Clamp(report.RoundTrips, 0, MaxCount),
                Selections = Math.Clamp(report.Selections, 0, MaxCount),
                ElapsedMs = Math.Min(report.ElapsedMs, MaxElapsedMs)
            }
            : null;
}
