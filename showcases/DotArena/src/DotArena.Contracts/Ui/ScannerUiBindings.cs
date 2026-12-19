namespace DotArena.Contracts.Ui;

/// <summary>
/// SDK declarations for plugin-contributed UI kernels. The plugin's UI handlers call these like ordinary static
/// methods; DotBoxD lowers each call to its stable binding id, and the host supplies a per-viewer implementation
/// that only ever answers about the viewing player's own scanner hints.
/// </summary>
public static class ScannerUiBindings
{
    public const string WeakerBinding = "arena.ui.scan.weaker";
    public const string SimilarBinding = "arena.ui.scan.similar";
    public const string StrongerBinding = "arena.ui.scan.stronger";

    [HostBinding(WeakerBinding, ArenaCapabilities.UiScanSummary, SandboxEffect.Cpu | SandboxEffect.HostStateRead)]
    public static int Weaker() => throw HostOnly();

    [HostBinding(SimilarBinding, ArenaCapabilities.UiScanSummary, SandboxEffect.Cpu | SandboxEffect.HostStateRead)]
    public static int Similar() => throw HostOnly();

    [HostBinding(StrongerBinding, ArenaCapabilities.UiScanSummary, SandboxEffect.Cpu | SandboxEffect.HostStateRead)]
    public static int Stronger() => throw HostOnly();

    private static InvalidOperationException HostOnly()
        => new("Only callable from lowered UI logic running in the DotArena host.");
}

/// <summary>Host-side contract for registering the per-viewer UI bindings with <c>AddBindingsFrom</c>.</summary>
public interface IScannerUiBindings
{
    [HostBinding(ScannerUiBindings.WeakerBinding, ArenaCapabilities.UiScanSummary, SandboxEffect.Cpu | SandboxEffect.HostStateRead)]
    int Weaker();

    [HostBinding(ScannerUiBindings.SimilarBinding, ArenaCapabilities.UiScanSummary, SandboxEffect.Cpu | SandboxEffect.HostStateRead)]
    int Similar();

    [HostBinding(ScannerUiBindings.StrongerBinding, ArenaCapabilities.UiScanSummary, SandboxEffect.Cpu | SandboxEffect.HostStateRead)]
    int Stronger();
}
