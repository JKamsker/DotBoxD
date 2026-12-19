namespace DotArena.Server.Game;

/// <summary>
/// Lets the operator freeze the simulation for a bounded time, e.g. so every execution mode of a comparison
/// runs against the identical world. A pause always expires on its own; a stuck plugin cannot stall the game.
/// </summary>
public sealed class SimulationGate
{
    private long _pausedUntil;

    public string? Reason { get; private set; }

    public bool IsPaused => Environment.TickCount64 < Volatile.Read(ref _pausedUntil);

    public void Pause(string reason, TimeSpan maxDuration)
    {
        Reason = reason;
        Volatile.Write(ref _pausedUntil, Environment.TickCount64 + (long)maxDuration.TotalMilliseconds);
    }

    public void Resume()
    {
        Volatile.Write(ref _pausedUntil, 0);
        Reason = null;
    }

    /// <summary>Resumes only if the current pause is the one named <paramref name="reason"/>.</summary>
    public bool Resume(string reason)
    {
        if (!IsPaused || !string.Equals(Reason, reason, StringComparison.Ordinal))
        {
            return false;
        }

        Resume();
        return true;
    }
}
