using Xunit;
using Xunit.Abstractions;

namespace DotBoxD.Services.Tests.Generated;

public sealed class RpcManifestCompatibilityTests(ITestOutputHelper output)
{
    [Fact]
    public void Replacing_services_can_regroup_wire_methods_and_only_reports_actual_changes()
    {
        var previous = new RpcContractManifest([
            Service("keep"),
            Service("z", "a/b", "a%2Fb"),
            Service("old")]);
        var current = previous with
        {
            Services = [
                Service("keep") with { ContractType = "IRenamed" },
                Service("a%2Fb", "added"),
                new RpcContractService("s/%", "ICompatible", [new RpcContractMethod("a/b", "v2")]),
                Service("z")],
        };

        Assert.Equal(
            [
                new RpcContractChange(RpcContractChangeKind.SignatureChanged, "s%2F%25/a%2Fb", "v1", "v2"),
                new RpcContractChange(RpcContractChangeKind.Added, "s%2F%25/added", null, "v1"),
                new RpcContractChange(RpcContractChangeKind.Removed, "s%2F%25/old", "v1", null),
            ],
            current.Diff(previous));
        var error = Assert.Throws<InvalidOperationException>(() => current.EnsureCompatibleWith(previous));
        Assert.Equal("RPC contract manifest contains breaking changes: s%2F%25/a%2Fb, s%2F%25/old.", error.Message);
    }

    [Fact]
    public void Duplicate_endpoints_across_service_groups_report_the_escaped_wire_name()
    {
        var exception = Assert.Throws<ArgumentException>(() =>
            new RpcContractManifest([Service("a/b"), Service("a%2Fb"), Service("a/b")]));

        Assert.Equal("Services", exception.ParamName);
        Assert.Contains("'s%2F%25/a%2Fb'", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Category", "AllocationMeasurement")]
    public void Matching_services_do_not_require_building_endpoint_indexes()
    {
        var names = Enumerable.Range(0, 64).Select(i => $"get/%{i}").ToArray();
        var previous = new RpcContractManifest([Service(names)]);
        var current = new RpcContractManifest([Service(names)]);
        var extended = new RpcContractManifest([Service(names), Service("new")]);

        const int iterations = 256;
        for (var i = 0; i < iterations; i++)
        {
            _ = current.Diff(previous);
            extended.EnsureCompatibleWith(previous);
        }

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < iterations; i++)
        {
            _ = current.Diff(previous);
            extended.EnsureCompatibleWith(previous);
        }

        var allocated = (GC.GetAllocatedBytesForCurrentThread() - before) / iterations;
        output.WriteLine($"Allocated {allocated} bytes per matching diff and additive compatibility check.");
        Assert.True(allocated < 512, $"Allocated {allocated} bytes per pair of checks.");
    }

    private static RpcContractService Service(params string[] methods)
        => new("s/%", "IService", methods.Select(name => new RpcContractMethod(name, "v1")).ToArray());
}
