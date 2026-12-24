using DotBoxD.Services.Attributes;

namespace DotArena.Contracts;

/// <summary>
/// THE DotArena world surface, declared once and consumed three ways:
/// <list type="bullet">
///   <item>the <b>host</b> implements it over the authoritative simulation (per plugin connection, so every
///   RPC call is checked against that plugin's grants);</item>
///   <item>a <b>plugin worker</b> gets a generated RPC proxy of it (typed <i>Call</i>);</item>
///   <item>a sandboxed <b>kernel</b> gets it injected; the same calls then run host-side as capability-gated
///   host bindings (<i>Extend</i> / pushdown).</item>
/// </list>
/// <para>The surface is deliberately narrow. It exposes only what a human player could observe (positions,
/// cooldown rings, recent combat) plus a few explicitly capability-gated operations. Exact opponent power is
/// reachable only through <see cref="IDot.GetExactPowerAsync"/>, whose capability the host never grants to
/// plugin sessions — it exists so the showcase can demonstrate a visible denial.</para>
/// </summary>
[RpcService]
public interface IArenaWorld
{
    /// <summary>
    /// Reads over every dot in the arena (players, drifters and plugin bots alike). These reads are deliberately
    /// arena-wide, like a spectator's view: any id may be the observer or the target, so a plugin granted the
    /// nearby and public-read capabilities can map every dot's position and public combat cues, beyond what one
    /// player's own view radius shows. The capability grant is the privacy boundary; hidden power never leaves.
    /// </summary>
    IDotControl Dots { get; }

    /// <summary>Operations on the bots the calling plugin session controls.</summary>
    IBotControl Bots { get; }
}

[RpcService]
public interface IDotControl
{
    /// <summary>
    /// A scoped handle for one dot; calls on the handle omit the id. Inside a sandboxed kernel this is free. Over
    /// RPC it registers a host-side instance for this connection; dispose the handle (<c>await using</c>) to release
    /// it. Each handle costs a round trip to create and one to release, so hot loops use the id-taking methods.
    /// </summary>
    [HostBinding(ArenaCapabilities.DotHandle, SandboxEffect.Cpu | SandboxEffect.HostStateRead)]
    IDot Get(string dotId);

    /// <summary>
    /// Ids of living dots within <paramref name="radius"/> of <paramref name="observerId"/>, nearest first (ties
    /// by id), excluding the observer. The host clamps the radius and caps the result count, so the call is
    /// bounded no matter what a plugin asks for.
    /// </summary>
    [HostBinding(ArenaCapabilities.DotNearby, SandboxEffect.Cpu | SandboxEffect.Alloc | SandboxEffect.HostStateRead)]
    ValueTask<List<string>> NearbyAsync(string observerId, int radius);

    /// <summary>What any observer can see of one dot: position, liveness, cooldown ring, recent combat, fresh spawn.</summary>
    [HostBinding(ArenaCapabilities.DotPublic, SandboxEffect.Cpu | SandboxEffect.Alloc | SandboxEffect.HostStateRead)]
    ValueTask<DotPublicState> GetPublicAsync(string dotId);

    /// <summary>
    /// Asks the host to show <paramref name="observerId"/> a coarse strength band for <paramref name="targetId"/>.
    /// The HOST computes the band from hidden power and delivers it to that player's client; the caller only
    /// learns whether a hint was published. Requires the scanner capability, an observer with the Scanner perk
    /// equipped, and range.
    /// </summary>
    [HostBinding(ArenaCapabilities.ScanReveal, SandboxEffect.Cpu | SandboxEffect.HostStateWrite)]
    ValueTask<bool> RevealBandAsync(string targetId, string observerId);
}

/// <summary>
/// A handle for one dot: its public state, plus one deliberately privileged operation. Disposing an RPC handle
/// releases its host-side instance; the host also drops every handle when the connection closes.
/// </summary>
[RpcService]
public interface IDot : IAsyncDisposable
{
    /// <summary>The id this handle is scoped to.</summary>
    string Id { get; }

    /// <summary>What any observer can see: position, liveness, cooldown ring, recent combat and spawn flash.</summary>
    [HostBinding(ArenaCapabilities.DotPublic, SandboxEffect.Cpu | SandboxEffect.Alloc | SandboxEffect.HostStateRead)]
    ValueTask<DotPublicState> GetPublicAsync();

    /// <summary>Exact hidden power. A privileged diagnostic capability that plugin sessions are never granted.</summary>
    [HostBinding(ArenaCapabilities.ExactPower, SandboxEffect.Cpu | SandboxEffect.HostStateRead)]
    ValueTask<int> GetExactPowerAsync();
}

[RpcService]
public interface IBotControl
{
    /// <summary>The state of one bot owned by the calling plugin session (dead/empty for anything else).</summary>
    [HostBinding(ArenaCapabilities.BotSelf, SandboxEffect.Cpu | SandboxEffect.Alloc | SandboxEffect.HostStateRead)]
    ValueTask<BotSelf> GetSelfAsync(string botId);

    /// <summary>
    /// Batched sensing, an endpoint made for exactly the bots plugin (a reference point in the comparison): for each owned bot, its own state plus the public
    /// state of every nearby dot. Unowned ids are skipped.
    /// </summary>
    [HostBinding(ArenaCapabilities.BotSense, SandboxEffect.Cpu | SandboxEffect.Alloc | SandboxEffect.HostStateRead)]
    ValueTask<List<BotSense>> SenseBatchAsync(List<string> botIds, int radius);

    /// <summary>Queues movement/attack intents for owned bots. Returns how many were accepted.</summary>
    [HostBinding(ArenaCapabilities.BotIntent, SandboxEffect.Cpu | SandboxEffect.HostStateWrite)]
    ValueTask<int> SubmitIntentsAsync(List<BotIntent> intents);
}
