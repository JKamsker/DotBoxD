namespace DotBoxD.Capabilities;

/// <summary>Stable host-owned identity for an installed plugin.</summary>
public sealed record PluginIdentity
{
    public PluginIdentity(string id, string version)
    {
        Id = Validate(id, nameof(id));
        Version = Validate(version, nameof(version));
    }

    public string Id { get; }

    public string Version { get; }

    private static string Validate(string value, string parameterName)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > 256 || value.Any(char.IsControl))
        {
            throw new ArgumentException("Plugin identity values cannot be empty.", parameterName);
        }

        return value.Trim();
    }
}
