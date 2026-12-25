using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace DotBoxD.Codecs.MessagePack;

/// <summary>
/// Copies and compares the values used by the compiled direct check. Copies have the runtime type that
/// MessagePack would hand to the constructor. Equality is at least as strict as comparing wire bytes.
/// </summary>
internal static class ConstructorReplayValues
{
    public static T CopyScalar<T>(T value) => value;

    public static T? CopyNullable<T>(T? value)
        where T : struct => value;

    public static T[]? CopyArray<T>(T[]? value) => value is null ? null : value.AsSpan().ToArray();

    public static List<T>? CopyList<T>(List<T>? value) => value is null ? null : new List<T>(value);

    public static IReadOnlyList<T>? CopyReadOnlyList<T>(IReadOnlyList<T>? value) =>
        value?.ToArray();

    public static bool EqualScalar<T>(T left, T right)
    {
        if (typeof(T) == typeof(string))
        {
            return string.Equals(Unsafe.As<T, string?>(ref left), Unsafe.As<T, string?>(ref right), StringComparison.Ordinal);
        }

        // DateTimeOffset has padding, so its bits are not comparable.
        if (typeof(T) == typeof(DateTimeOffset))
        {
            return Unsafe.As<T, DateTimeOffset>(ref left).EqualsExact(Unsafe.As<T, DateTimeOffset>(ref right));
        }

        // Bits also separate what Equals merges but the wire keeps: DateTime.Kind, decimal scale and -0.0.
        return AsBytes(ref left, 1).SequenceEqual(AsBytes(ref right, 1));
    }

    public static bool EqualNullable<T>(T? left, T? right)
        where T : struct =>
        left.HasValue == right.HasValue &&
        (!left.HasValue || EqualScalar(left.GetValueOrDefault(), right.GetValueOrDefault()));

    public static bool EqualArray<T>(T[]? left, T[]? right) => EqualReadOnlyList(left, right);

    public static bool EqualList<T>(List<T>? left, List<T>? right) => EqualReadOnlyList(left, right);

    // MessagePack enumerates, so an indexer that is slow or disagrees with the enumerator must not decide.
    public static bool EqualReadOnlyList<T>(IReadOnlyList<T>? left, IReadOnlyList<T>? right)
    {
        if (left is null || right is null)
        {
            return ReferenceEquals(left, right);
        }

        return left is T[] leftArray && right is T[] rightArray
            ? EqualSpans<T>(leftArray, rightArray)
            : left.Count == right.Count && EqualSequences(left, right);
    }

    private static bool EqualSequences<T>(IEnumerable<T> left, IEnumerable<T> right)
    {
        using var other = right.GetEnumerator();
        foreach (var item in left)
        {
            if (!other.MoveNext() || !EqualScalar(item, other.Current))
            {
                return false;
            }
        }

        return !other.MoveNext();
    }

    private static bool EqualSpans<T>(ReadOnlySpan<T> left, ReadOnlySpan<T> right)
    {
        if (left.Length != right.Length)
        {
            return false;
        }

        if (typeof(T) != typeof(string) && typeof(T) != typeof(DateTimeOffset))
        {
            return AsBytes(ref MemoryMarshal.GetReference(left), left.Length)
                .SequenceEqual(AsBytes(ref MemoryMarshal.GetReference(right), right.Length));
        }

        for (var i = 0; i < left.Length; i++)
        {
            if (!EqualScalar(left[i], right[i]))
            {
                return false;
            }
        }

        return true;
    }

    private static ReadOnlySpan<byte> AsBytes<T>(ref T first, int count) =>
        MemoryMarshal.CreateReadOnlySpan(ref Unsafe.As<T, byte>(ref first), checked(count * Unsafe.SizeOf<T>()));
}
