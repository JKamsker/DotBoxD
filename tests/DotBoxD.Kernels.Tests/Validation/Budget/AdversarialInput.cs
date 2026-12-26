using System.Numerics;

namespace DotBoxD.Kernels.Tests.Validation.Budget;

internal static class AdversarialInput
{
    private const uint HashSeed = (5381u << 16) + 5381u;
    private const uint WantedHash = 0x12345678;

    /// <summary>
    /// Names of 8 characters with the same hash in a dictionary, until it has so many collisions that it switches to a
    /// random hash: characters 4 and 5 cancel out what characters 0 and 1 contributed.
    /// </summary>
    public static string[] NamesWithOneDictionaryHash(int count)
        => Names(count, secondStep: 1, static start =>
        {
            var rest = WantedHash ^ Step(Step(HashSeed) ^ start);
            return ((char)rest, (char)(rest >> 16)) is var (low, high) && char.IsLetterOrDigit(low) && char.IsLetterOrDigit(high)
                ? new string([(char)start, (char)(start >> 16), 'a', 'a', low, high, 'a', 'a'])
                : null;
        });

    /// <summary>
    /// Names of 4 characters, most with the same hash in a frozen set, which never switches to a random hash. A frozen
    /// set first looks for a part of the names that tells nearly all of them apart, so some differ in one end only.
    /// </summary>
    public static string[] NamesWithOneFrozenHash(int count)
    {
        const uint factor = 1566083941;
        var inverse = factor;
        for (var i = 0; i < 5; i++)
        {
            inverse *= 2 - (factor * inverse);
        }

        // The hash is first + (second * factor), where each half of the name is mixed into one of the two.
        var same = Names(count * 88 / 100, secondStep: 101, start =>
        {
            var first = Step(HashSeed) ^ start;
            var rest = Step(HashSeed) ^ ((WantedHash - first) * inverse);
            return ((char)rest, (char)(rest >> 16)) is var (low, high) && IsIdeograph(low) && IsIdeograph(high)
                ? new string([(char)start, (char)(start >> 16), low, high])
                : null;
        });
        var lookalikes = count * 6 / 100;
        return
        [
            .. same,
            .. same.Take(lookalikes).Select(static name => name[..3] + (char)(name[3] ^ 1)),
            .. same.TakeLast(lookalikes).Select(static name => (char)(name[0] ^ 1) + name[1..]),
        ];
    }

    /// <summary>Processor time of this process while the action ran, which other processes do not affect.</summary>
    public static TimeSpan ProcessorTime(Action action)
    {
        var before = Environment.CpuUsage.TotalTime;
        action();
        return Environment.CpuUsage.TotalTime - before;
    }

    /// <summary>
    /// Cancels from a thread of its own. The timer of a token source needs a free thread-pool thread, which a machine
    /// with one core does not have while the work to cancel runs.
    /// </summary>
    public static void CancelSoon(CancellationTokenSource cancellation)
        => new Thread(() =>
        {
            Thread.Sleep(20);
            try
            {
                cancellation.Cancel();
            }
            catch (ObjectDisposedException)
            {
                // The test already failed; an exception here would end the test process and hide why.
            }
        })
        { IsBackground = true }.Start();

    private static uint Step(uint hash) => BitOperations.RotateLeft(hash, 5) + hash;

    private static bool IsIdeograph(char character) => character is >= '\u4e00' and < '\u9ff0';

    private static string[] Names(int count, int secondStep, Func<uint, string?> complete)
    {
        var names = new List<string>(count);
        for (uint first = 0x4e00; first < 0x9ff0; first++)
        {
            for (uint second = 0x4e00; second < 0x9ff0; second += (uint)secondStep)
            {
                if (complete(first | (second << 16)) is { } name)
                {
                    names.Add(name);
                    if (names.Count == count)
                    {
                        return [.. names];
                    }
                }
            }
        }

        throw new InvalidOperationException("Not enough names.");
    }
}
