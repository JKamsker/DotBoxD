namespace DotBoxD.Services.Generated;

internal static class GeneratedServiceCatalogSnapshot
{
    public static IReadOnlyList<GeneratedService> Snapshot(IReadOnlyList<GeneratedService> services)
        => Snapshot(services, validateImplementationTypes: true);

    public static IReadOnlyList<GeneratedService> Snapshot(
        IReadOnlyList<GeneratedService> services,
        bool validateImplementationTypes)
    {
        var snapshot = new GeneratedService[services.Count];
        var serviceNames = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < snapshot.Length; i++)
        {
            var service = SnapshotCore(services[i]);
            GeneratedServiceMetadataValidator.Validate(service, nameof(services), validateImplementationTypes);
            if (!serviceNames.Add(service.ServiceName))
            {
                throw new ArgumentException(
                    $"Generated service catalog contains duplicate service name '{service.ServiceName}'.",
                    nameof(services));
            }
            snapshot[i] = service;
        }

        return Array.AsReadOnly(snapshot);
    }

    public static GeneratedService ForRegistration<TService>(GeneratedService service)
        where TService : class
    {
        var snapshot = SnapshotCore(service);
        GeneratedServiceMetadataValidator.ValidateForRegistration<TService>(snapshot, nameof(service));
        return snapshot;
    }

    // Validate the captured values, never a second read of caller-owned collections.
    // Preserve malformed null collections for the validator's existing diagnostics.
    private static GeneratedService SnapshotCore(GeneratedService service)
    {
        if (service.Methods is null)
        {
            return service;
        }

        var methods = service.Methods.ToArray();
        for (var i = 0; i < methods.Length; i++)
        {
            var parameters = methods[i].Parameters;
            if (parameters is not null)
            {
                methods[i] = methods[i] with { Parameters = Array.AsReadOnly(parameters.ToArray()) };
            }
        }

        return service with { Methods = Array.AsReadOnly(methods) };
    }
}
