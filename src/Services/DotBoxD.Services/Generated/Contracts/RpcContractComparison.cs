namespace DotBoxD.Services.Generated;

internal static class RpcContractComparison
{
    internal static IReadOnlyList<RpcContractChange> Compare(
        IReadOnlyList<RpcContractService> previous,
        IReadOnlyList<RpcContractService> current,
        bool includeAdditions)
    {
        // Each endpoint is unique across the whole manifest, even when service names repeat.
        // Matching groups therefore cannot contain an endpoint needed by the remaining groups.
        var start = CommonPrefixLength(previous, current);
        if (start == previous.Count && (!includeAdditions || start == current.Count))
        {
            return [];
        }

        var unmatched = Index(previous, start);
        var changes = new List<RpcContractChange>();
        for (var i = start; i < current.Count; i++)
        {
            var service = current[i];
            foreach (var method in service.Methods)
            {
                var key = (service.WireName, method.WireName);
                if (!unmatched.Remove(key, out var signature))
                {
                    if (includeAdditions)
                    {
                        changes.Add(new RpcContractChange(RpcContractChangeKind.Added, ContractName(key), null, method.Signature));
                    }
                }
                else if (signature != method.Signature)
                {
                    changes.Add(new RpcContractChange(RpcContractChangeKind.SignatureChanged, ContractName(key), signature, method.Signature));
                }
            }
        }

        foreach (var pair in unmatched)
        {
            changes.Add(new RpcContractChange(RpcContractChangeKind.Removed, ContractName(pair.Key), pair.Value, null));
        }

        return changes.OrderBy(change => change.Contract, StringComparer.Ordinal).ToArray();
    }

    internal static string ContractName((string Service, string Method) key)
        => $"{EscapeName(key.Service)}/{EscapeName(key.Method)}";

    private static string EscapeName(string name)
        => name.Replace("%", "%25", StringComparison.Ordinal).Replace("/", "%2F", StringComparison.Ordinal);

    private static int CommonPrefixLength(
        IReadOnlyList<RpcContractService> previous,
        IReadOnlyList<RpcContractService> current)
    {
        var count = Math.Min(previous.Count, current.Count);
        for (var i = 0; i < count; i++)
        {
            var old = previous[i];
            var service = current[i];
            if (old.WireName != service.WireName || !old.Methods.SequenceEqual(service.Methods))
            {
                return i;
            }
        }

        return count;
    }

    private static Dictionary<(string Service, string Method), string> Index(
        IReadOnlyList<RpcContractService> services, int start)
    {
        var count = 0;
        for (var i = start; i < services.Count; i++)
        {
            count += services[i].Methods.Count;
        }

        var index = new Dictionary<(string Service, string Method), string>(count);
        for (var i = start; i < services.Count; i++)
        {
            var service = services[i];
            foreach (var method in service.Methods)
            {
                index.Add((service.WireName, method.WireName), method.Signature);
            }
        }

        return index;
    }
}
