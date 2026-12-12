using System.Reflection;
using System.Security.Cryptography;
using System.Text;

namespace DotBoxD.Services.Generated;

/// <summary>A deterministic, serializable snapshot of source-generated RPC wire contracts.</summary>
public sealed record RpcContractManifest(IReadOnlyList<RpcContractService> Services)
{
    public const int CurrentFormatVersion = 1;

    private readonly IReadOnlyList<RpcContractService> _services = ValidateServices(Services);

    public IReadOnlyList<RpcContractService> Services
    {
        get => _services;
        init => _services = ValidateServices(value);
    }

    public int FormatVersion { get; init; } = CurrentFormatVersion;

    public static RpcContractManifest Create(params Assembly[] assemblies)
        => Create((IEnumerable<Assembly>)assemblies);

    public static RpcContractManifest Create(IEnumerable<Assembly> assemblies)
    {
        if (assemblies is null)
        {
            throw new ArgumentNullException(nameof(assemblies));
        }
        var services = GeneratedServiceRegistry.GetServices(assemblies)
            .OrderBy(service => service.ServiceName, StringComparer.Ordinal)
            .ThenBy(service => service.ServiceType.FullName, StringComparer.Ordinal)
            .Select(service => new RpcContractService(
                service.ServiceName,
                TypeName(service.ServiceType),
                service.Methods
                    .OrderBy(method => method.WireName, StringComparer.Ordinal)
                    .ThenBy(method => method.Name, StringComparer.Ordinal)
                    .Select(Method)
                    .ToArray()))
            .ToArray();
        return new RpcContractManifest(services);
    }

    public string Fingerprint
    {
        get
        {
            using var sha256 = SHA256.Create();
            return string.Concat(sha256.ComputeHash(Encoding.UTF8.GetBytes(Serialize()))
                .Select(value => value.ToString("x2", System.Globalization.CultureInfo.InvariantCulture)));
        }
    }

    /// <summary>Writes a deterministic baseline that can be loaded by <see cref="Deserialize"/>.</summary>
    public string Serialize()
        => RpcContractManifestFormat.Serialize(this);

    /// <summary>
    /// Loads a baseline written by <see cref="Serialize"/>. Preserves its format version so
    /// <see cref="Diff"/> can report an unsupported version when the row layout is readable.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is null.</exception>
    /// <exception cref="FormatException">The header, rows, or contract graph are malformed.</exception>
    public static RpcContractManifest Deserialize(string text)
        => RpcContractManifestFormat.Deserialize(text);

    /// <summary>
    /// Compares wire endpoints. Each contract is shown as service/method, with literal percent signs
    /// and slashes in either name escaped as %25 and %2F respectively.
    /// </summary>
    public IReadOnlyList<RpcContractChange> Diff(RpcContractManifest previous)
    {
        if (previous is null)
        {
            throw new ArgumentNullException(nameof(previous));
        }

        if (FormatVersion != CurrentFormatVersion || previous.FormatVersion != CurrentFormatVersion)
        {
            return
            [
                new RpcContractChange(
                    RpcContractChangeKind.UnsupportedVersion,
                    "$manifest",
                    previous.FormatVersion.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    FormatVersion.ToString(System.Globalization.CultureInfo.InvariantCulture))
            ];
        }

        var current = Flatten(this);
        var old = Flatten(previous);
        var changes = new List<RpcContractChange>();
        foreach (var pair in old)
        {
            if (!current.TryGetValue(pair.Key, out var signature))
            {
                changes.Add(new RpcContractChange(RpcContractChangeKind.Removed, pair.Key, pair.Value, null));
            }
            else if (!string.Equals(pair.Value, signature, StringComparison.Ordinal))
            {
                changes.Add(new RpcContractChange(RpcContractChangeKind.SignatureChanged, pair.Key, pair.Value, signature));
            }
        }

        foreach (var pair in current)
        {
            if (!old.ContainsKey(pair.Key))
            {
                changes.Add(new RpcContractChange(RpcContractChangeKind.Added, pair.Key, null, pair.Value));
            }
        }

        return changes.OrderBy(change => change.Contract, StringComparer.Ordinal).ToArray();
    }

    public void EnsureCompatibleWith(RpcContractManifest previous)
    {
        var breakingChanges = Diff(previous).Where(change => change.IsBreaking).ToArray();
        if (breakingChanges.Length == 0)
        {
            return;
        }

        var contracts = string.Join(", ", breakingChanges.Select(change => change.Contract));
        throw new InvalidOperationException($"RPC contract manifest contains breaking changes: {contracts}.");
    }

    private static RpcContractMethod Method(GeneratedMethod method)
    {
        var parameters = string.Join(",", method.Parameters
            .OrderBy(parameter => parameter.Position)
            .Select(parameter => $"{parameter.Position}:{RpcContractTypeShape.Describe(parameter.Type)}:" +
                $"{parameter.IsCancellationToken}:{parameter.HasDefaultValue}:{Default(parameter)}"));
        var signature = $"{RpcContractTypeShape.Describe(method.ReturnType)}|" +
            $"{RpcContractTypeShape.Describe(method.ResultType)}|{method.ReturnKind}|" +
            $"{method.ReturnsNestedService}|{parameters}";
        return new RpcContractMethod(method.WireName, signature);
    }

    private static string ContractName(RpcContractService service, RpcContractMethod method)
        => $"{EscapeName(service.WireName)}/{EscapeName(method.WireName)}";

    private static string EscapeName(string name)
        => name.Replace("%", "%25", StringComparison.Ordinal).Replace("/", "%2F", StringComparison.Ordinal);

    private static Dictionary<string, string> Flatten(RpcContractManifest manifest)
        => manifest.Services.SelectMany(service => service.Methods.Select(method =>
                new KeyValuePair<string, string>(ContractName(service, method), method.Signature)))
            .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);

    private static IReadOnlyList<RpcContractService> ValidateServices(IReadOnlyList<RpcContractService>? services)
    {
        if (services is null)
        {
            throw new ArgumentNullException(nameof(Services));
        }

        var snapshot = services.ToArray();
        var uniqueContracts = new HashSet<string>(StringComparer.Ordinal);
        foreach (var service in snapshot)
        {
            if (service is null)
            {
                throw new ArgumentNullException(nameof(Services));
            }

            foreach (var method in service.Methods)
            {
                var contract = ContractName(service, method);
                if (!uniqueContracts.Add(contract))
                {
                    throw new ArgumentException(
                        $"RPC contract manifest contains duplicate wire contract '{contract}'.",
                        nameof(Services));
                }
            }
        }

        return Array.AsReadOnly(snapshot);
    }

    private static string TypeName(Type? type) => type?.FullName ?? string.Empty;

    private static string Default(GeneratedParameter parameter)
    {
        var value = parameter.DefaultValue;
        return value is not null && parameter.Type == typeof(object)
            ? $"{TypeName(value.GetType())}:{FormatDefault(value)}"
            : FormatDefault(value);
    }

    private static string FormatDefault(object? value) => value switch
    {
        null => "null",
        // Keep ordinary defaults readable. Reserve '~' for encoded text so a literal cannot
        // impersonate null, an encoded value, or a comma-delimited parameter.
        string text when text == "null" || text.StartsWith('~') || text.Contains(',') => "~" + RpcContractManifestFormat.Encode(text),
        DateTime date => FormattableString.Invariant($"{date.Ticks}:{date.Kind}"),
        _ => Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty,
    };
}

public sealed record RpcContractService(
    string WireName,
    string ContractType,
    IReadOnlyList<RpcContractMethod> Methods)
{
    private readonly string _wireName = ValidateString(WireName, nameof(WireName));
    private readonly string _contractType = ValidateString(ContractType, nameof(ContractType));
    private readonly IReadOnlyList<RpcContractMethod> _methods = ValidateList(Methods, nameof(Methods));

    public string WireName
    {
        get => _wireName;
        init => _wireName = ValidateString(value, nameof(WireName));
    }

    public string ContractType
    {
        get => _contractType;
        init => _contractType = ValidateString(value, nameof(ContractType));
    }

    public IReadOnlyList<RpcContractMethod> Methods
    {
        get => _methods;
        init => _methods = ValidateList(value, nameof(Methods));
    }

    private static string ValidateString(string? value, string paramName)
    {
        if (value is null)
        {
            throw new ArgumentNullException(paramName);
        }

        if (string.IsNullOrWhiteSpace(value))
        {
            throw new ArgumentException("Value must not be empty or whitespace.", paramName);
        }

        return value;
    }

    private static IReadOnlyList<T> ValidateList<T>(IReadOnlyList<T>? values, string paramName)
    {
        if (values is null)
        {
            throw new ArgumentNullException(paramName);
        }

        var snapshot = values.ToArray();
        if (Array.Exists(snapshot, static item => item is null))
        {
            throw new ArgumentNullException(paramName);
        }

        return Array.AsReadOnly(snapshot);
    }
}

public sealed record RpcContractMethod(string WireName, string Signature)
{
    private readonly string _wireName = ValidateString(WireName, nameof(WireName));
    private readonly string _signature = ValidateString(Signature, nameof(Signature));

    public string WireName
    {
        get => _wireName;
        init => _wireName = ValidateString(value, nameof(WireName));
    }

    public string Signature
    {
        get => _signature;
        init => _signature = ValidateString(value, nameof(Signature));
    }

    private static string ValidateString(string? value, string paramName)
    {
        if (value is null)
        {
            throw new ArgumentNullException(paramName);
        }

        if (string.IsNullOrWhiteSpace(value))
        {
            throw new ArgumentException("Value must not be empty or whitespace.", paramName);
        }

        return value;
    }
}
