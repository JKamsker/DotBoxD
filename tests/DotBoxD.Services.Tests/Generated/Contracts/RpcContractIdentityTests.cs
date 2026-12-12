using System.Reflection;
using System.Reflection.Emit;
using DotBoxD.Services.Server;
using Xunit;

namespace DotBoxD.Services.Tests.Generated;

public sealed class RpcContractIdentityTests
{
    [Fact]
    public void Moving_a_path_segment_between_service_and_method_removes_the_old_endpoint()
    {
        var previous = new RpcContractManifest([Endpoint("game/v1", "get")]);
        var current = new RpcContractManifest([Endpoint("game", "v1/get")]);

        var changes = current.Diff(previous);

        Assert.Contains(changes, c => c.Kind == RpcContractChangeKind.Removed && c.Contract == "game%2Fv1/get");
        Assert.Contains(changes, c => c.Kind == RpcContractChangeKind.Added && c.Contract == "game/v1%2Fget");
        Assert.Throws<InvalidOperationException>(() => current.EnsureCompatibleWith(previous));
    }

    [Fact]
    public void Separate_wire_names_can_coexist_even_when_their_joined_paths_match()
    {
        var current = new RpcContractManifest([
            Endpoint("game/v1", "get"), Endpoint("game", "v1/get"), Endpoint("game%2Fv1", "get")]);

        var changes = current.Diff(new RpcContractManifest([]));

        Assert.Equal(["game%252Fv1/get", "game%2Fv1/get", "game/v1%2Fget"], changes.Select(c => c.Contract));
        Assert.Empty(current.Diff(current));
    }

    [Fact]
    public void Null_and_the_string_null_are_distinct_defaults()
        => AssertBreakingChange(WithDefaults<string?>(null), WithDefaults("null"));

    [Fact]
    public void A_literal_matching_an_encoded_default_stays_distinct()
        => AssertBreakingChange(WithDefaults("null"), WithDefaults("~bnVsbA=="));

    [Fact]
    public void Boxed_defaults_preserve_their_runtime_type()
        => AssertBreakingChange(WithDefaults<object>(1), WithDefaults<object>("1"));

    [Fact]
    public void A_string_default_cannot_impersonate_a_second_parameter()
        => AssertBreakingChange(WithDefaults("a", "b"), WithDefaults("a,1:System.String:False:True:b"));

    [Fact]
    public void Date_time_defaults_preserve_subsecond_precision()
    {
        var instant = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Unspecified);
        AssertBreakingChange(WithDefaults(instant), WithDefaults(instant.AddTicks(1)));
    }

    private static RpcContractService Endpoint(string service, string method)
        => new(service, "IGame", [new RpcContractMethod(method, "signature")]);

    private static RpcContractManifest WithDefaults<T>(T first, params T[] rest)
    {
        var assembly = AssemblyBuilder.DefineDynamicAssembly(
            new AssemblyName(nameof(RpcContractIdentityTests)), AssemblyBuilderAccess.RunAndCollect);
        var parameters = rest.Prepend(first).Select((value, i) =>
            new GeneratedParameter($"p{i}", typeof(T), i, false, true, value)).ToArray();
        var method = new GeneratedMethod("Get", "get", typeof(void), null, GeneratedReturnKind.Void, false, parameters);
        GeneratedServiceRegistry.RegisterServices(assembly, [
            new GeneratedService(typeof(IGame), typeof(IGame), typeof(IServiceDispatcher), "game", [method])]);
        return RpcContractManifest.Create(assembly);
    }

    private static void AssertBreakingChange(RpcContractManifest previous, RpcContractManifest current)
    {
        Assert.NotEqual(previous.Fingerprint, current.Fingerprint);
        var change = Assert.Single(current.Diff(previous));
        Assert.Equal(RpcContractChangeKind.SignatureChanged, change.Kind);
        Assert.Throws<InvalidOperationException>(() => current.EnsureCompatibleWith(previous));
    }

    private interface IGame;
}
