using System.Text.Json;

namespace DotBoxD.Queryable.Serialization;

internal static class QueryEnumJson
{
    internal static T Read<T>(JsonElement element, string property, JsonSerializerOptions options)
        where T : struct, Enum
    {
        if (!element.TryGetProperty(property, out var token))
        {
            throw new JsonException($"Query is missing required property '{property}'.");
        }

        // JsonStringEnumConverter combines comma-separated names as flags, even for
        // ordinary enums. Combining 'gt' and 'neq' would silently produce 'gte'.
        if (token.ValueKind == JsonValueKind.String && token.GetString()!.Contains(','))
        {
            throw new JsonException($"Query property '{property}' must be a single {typeof(T).Name}.");
        }

        var value = token.Deserialize<T>(options);
        return Enum.IsDefined(value)
            ? value
            : throw new JsonException($"Unsupported {typeof(T).Name} value '{value}' in query property '{property}'.");
    }
}
