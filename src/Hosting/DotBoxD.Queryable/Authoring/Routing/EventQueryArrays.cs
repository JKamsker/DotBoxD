namespace DotBoxD.Queryable.Authoring;

/// <summary>Copying edits for arrays that published snapshots may still be reading.</summary>
internal static class EventQueryArrays
{
    public static T[] Replace<T>(T[] source, int index, T value)
    {
        var result = source.AsSpan().ToArray();
        result[index] = value;
        return result;
    }

    public static T[] InsertAt<T>(T[] source, int index, T value)
    {
        var result = new T[source.Length + 1];
        Array.Copy(source, result, index);
        result[index] = value;
        Array.Copy(source, index, result, index + 1, source.Length - index);
        return result;
    }

    public static T[] RemoveAt<T>(T[] source, int index)
    {
        if (source.Length == 1)
        {
            return [];
        }

        var result = new T[source.Length - 1];
        Array.Copy(source, result, index);
        Array.Copy(source, index + 1, result, index, result.Length - index);
        return result;
    }
}
