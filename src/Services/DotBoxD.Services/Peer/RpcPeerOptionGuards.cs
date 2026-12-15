namespace DotBoxD.Services.Peer;

/// <summary>Argument validation shared by the <see cref="RpcPeerOptions"/> init accessors.</summary>
internal static class RpcPeerOptionGuards
{
    public static int RequirePositive(int value, string paramName, string message)
        => value > 0 ? value : throw new ArgumentOutOfRangeException(paramName, value, message);

    public static int? RequirePositiveOrNull(int? value, string paramName, string message)
        => value is <= 0 ? throw new ArgumentOutOfRangeException(paramName, value, message) : value;

    public static long? RequirePositiveOrNull(long? value, string paramName, string message)
        => value is <= 0 ? throw new ArgumentOutOfRangeException(paramName, value, message) : value;

    /// <summary>Accepts a positive span of at most <see cref="int.MaxValue"/> ms, or <see cref="Timeout.InfiniteTimeSpan"/>.</summary>
    public static TimeSpan RequireTimeout(TimeSpan value, string paramName, string label)
        => value == Timeout.InfiniteTimeSpan || (value > TimeSpan.Zero && value.TotalMilliseconds <= int.MaxValue)
            ? value
            : throw new ArgumentOutOfRangeException(
                paramName,
                value,
                $"{label} must be positive (at most int.MaxValue ms) or Timeout.InfiniteTimeSpan.");
}
