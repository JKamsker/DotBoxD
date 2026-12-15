namespace DotBoxD.Services.Attributes;

/// <summary>
/// Marks a method as an RPC endpoint. This attribute is optional: all methods in an
/// <see cref="RpcServiceAttribute"/> interface are included by default.
/// </summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false, Inherited = false)]
public class RpcMethodAttribute : Attribute
{
    private string? _name;

    /// <summary>
    /// Optional custom method name. If not specified, the method name is used.
    /// </summary>
    public string? Name
    {
        get => _name;
        set
        {
            if (value is not null && string.IsNullOrWhiteSpace(value))
            {
                throw new ArgumentException("RPC method name must not be empty or whitespace.", nameof(Name));
            }

            _name = value;
        }
    }

    private string? _capabilityId;

    /// <summary>
    /// Optional capability identifier required before the generated dispatcher invokes this method.
    /// </summary>
    public string? CapabilityId
    {
        get => _capabilityId;
        set
        {
            if (value is not null && string.IsNullOrWhiteSpace(value))
            {
                throw new ArgumentException("Capability identifier must not be empty or whitespace.", nameof(CapabilityId));
            }

            _capabilityId = value?.Trim();
        }
    }
}
