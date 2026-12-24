using DotBoxD.Services.Attributes;

namespace DotArena.Reactions;

/// <summary>
/// Raised when a player asks for advice. Like any generic event it says what happened, not what a particular plugin
/// would like to know about it.
/// </summary>
/// <param name="PlayerId">The player who asked.</param>
/// <param name="RequestId">Identifies the request, so the answer can be matched to it.</param>
/// <param name="Candidates">How many nearby dots to consider. Sets the amount of data the plugin needs.</param>
public sealed record AdviceRequestedEvent(string PlayerId, int RequestId, int Candidates);

/// <summary>What the plugin works out from the world: the nearby dot with the fewest others around it.</summary>
public sealed record Advice(int RequestId, string TargetId, int Crowd, int Considered);

/// <summary>The simple API's write side: shows a message to the player who asked.</summary>
[RpcService]
public interface IPlayerMessages
{
    ValueTask SendAsync(int requestId, string text, CancellationToken ct = default);
}

/// <summary>The ways a plugin can react to <see cref="AdviceRequestedEvent"/>. All of them send the same message.</summary>
public enum Reaction
{
    /// <summary>No plugin: the server answers the player itself. What the player's own connection costs.</summary>
    None,

    /// <summary>The plugin reads the world with one call after another.</summary>
    CallsInTurn,

    /// <summary>The plugin makes every call it can at the same time.</summary>
    CallsAtOnce,

    /// <summary>The event arrives as it is; one server extension call reads the world on the server.</summary>
    PushdownCall,

    /// <summary>The subscription's <c>Select</c> reads the world on the server; the event brings the result along.</summary>
    EnrichedEvent,

    /// <summary>Like <see cref="EnrichedEvent"/>, and the plugin makes one more call before it reacts.</summary>
    EnrichedEventAndCall
}
