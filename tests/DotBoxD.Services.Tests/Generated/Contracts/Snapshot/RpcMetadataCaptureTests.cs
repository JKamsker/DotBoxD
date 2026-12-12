using System.Collections;
using System.Reflection;
using System.Reflection.Emit;
using DotBoxD.Services.Server;
using Xunit;

namespace DotBoxD.Services.Tests.Generated;

public sealed class RpcMetadataCaptureTests
{
    [Fact]
    public void Manifest_validates_and_stores_the_same_service()
    {
        var item = new RpcContractService("catalog", "ICatalog", []);
        var services = new ChangingList<RpcContractService>(item, null!);

        var captured = new RpcContractManifest(services);

        Assert.Same(item, Assert.Single(captured.Services));
        Assert.Equal(1, services.Reads);
    }

    [Fact]
    public void Service_validates_and_stores_the_same_method()
    {
        var item = new RpcContractMethod("get", "signature");
        var methods = new ChangingList<RpcContractMethod>(item, null!);

        var captured = new RpcContractService("catalog", "ICatalog", methods);

        Assert.Same(item, Assert.Single(captured.Methods));
        Assert.Equal(1, methods.Reads);
    }

    [Fact]
    public void Assembly_catalog_reads_each_level_once()
    {
        var assembly = AssemblyBuilder.DefineDynamicAssembly(
            new AssemblyName(nameof(RpcMetadataCaptureTests)), AssemblyBuilderAccess.RunAndCollect);
        var (service, methods, parameters) = Metadata();
        var services = new ChangingList<GeneratedService>(service, default);

        GeneratedServiceRegistry.RegisterServices(assembly, services);

        var published = Assert.Single(GeneratedServiceRegistry.GetServices(assembly));
        Assert.Equal("catalog", published.ServiceName);
        Assert.Equal(1, services.Reads);
        AssertNestedMetadata(published, methods, parameters);
    }

    [Fact]
    public void Individual_registration_does_not_read_caller_metadata_again_when_publishing()
    {
        var (service, methods, parameters) = Metadata();
        try
        {
            GeneratedServiceRegistry.Register<ICatalog>(_ => throw new NotSupportedException(),
                _ => throw new NotSupportedException(), service);

            AssertNestedMetadata(GeneratedServiceRegistry.GetService<ICatalog>(), methods, parameters);
        }
        finally
        {
            GeneratedServiceRegistry.Unregister(typeof(ICatalog));
        }
    }

    [Fact]
    public void Catalog_cannot_publish_parameters_different_from_those_validated()
    {
        var assembly = AssemblyBuilder.DefineDynamicAssembly(
            new AssemblyName(nameof(RpcMetadataCaptureTests)), AssemblyBuilderAccess.RunAndCollect);
        var (service, methods, parameters) = Metadata();
        var method = methods[0];

        GeneratedServiceRegistry.RegisterServices(assembly, [service with { Methods = [method] }]);

        var published = Assert.Single(GeneratedServiceRegistry.GetServices(assembly));
        AssertNestedMetadata(published, methods, parameters);
    }

    private static void AssertNestedMetadata(GeneratedService service, ChangingList<GeneratedMethod> methods,
        ChangingList<GeneratedParameter> parameters)
    {
        var method = Assert.Single(service.Methods);
        Assert.Equal("get", method.WireName);
        Assert.Equal("id", Assert.Single(method.Parameters).Name);
        Assert.Equal(1, methods.Reads);
        Assert.Equal(1, parameters.Reads);
    }

    private static (GeneratedService Service, ChangingList<GeneratedMethod> Methods, ChangingList<GeneratedParameter> Parameters) Metadata()
    {
        var parameters = new ChangingList<GeneratedParameter>(
            new GeneratedParameter("id", typeof(int), 0, false, false, null), default);
        var methods = new ChangingList<GeneratedMethod>(
            new GeneratedMethod("Get", "get", typeof(void), null, GeneratedReturnKind.Void, false, parameters), default);
        return (new GeneratedService(typeof(ICatalog), typeof(ICatalog), typeof(IServiceDispatcher), "catalog", methods),
            methods, parameters);
    }

    private sealed class ChangingList<T>(T first, T later) : IReadOnlyList<T>
    {
        public int Reads { get; private set; }
        public int Count => 1;
        public T this[int index] => index != 0 ? throw new ArgumentOutOfRangeException(nameof(index))
            : ++Reads == 1 ? first : later;

        public IEnumerator<T> GetEnumerator()
        {
            yield return this[0];
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    private interface ICatalog;
}
