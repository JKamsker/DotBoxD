using DotBoxD.Capabilities;
using DotBoxD.Kernels.Policies;
using DotBoxD.Kernels.Sandbox;
using DotBoxD.Kernels.Serialization.Json.Hosting;
using DotBoxD.Kernels.Tests._TestSupport;
using DotBoxD.Kernels.Tests.Interpreter;
using DotBoxD.Pushdown.Services.Capabilities;
using Grant = DotBoxD.Capabilities.CapabilityGrant;
using Request = DotBoxD.Capabilities.CapabilityRequest;
using SharedPolicy = DotBoxD.Capabilities.CapabilityPolicy;

namespace DotBoxD.Kernels.Tests.Capabilities;

/// <summary>
/// The same file grants must produce the same decisions through worker RPC (broker) and through the
/// IR file bindings, because both use the shared file-resource matcher.
/// </summary>
public sealed class StorageAuthorizationParityTests : IDisposable
{
    private readonly DirectoryInfo _container = Directory.CreateTempSubdirectory("broker-parity-");
    private readonly string _root;

    public StorageAuthorizationParityTests()
    {
        _root = _container.CreateSubdirectory("root").FullName;
        File.WriteAllText(Path.Combine(_root, "a.txt"), "hello");
    }

    public static TheoryData<string> GrantKinds => new()
    {
        "exact", "directory", "native-separator", "container", "wildcard", "other-file",
        "file-as-directory", "case-variant", "expired", "write-action"
    };

    [Theory]
    [MemberData(nameof(GrantKinds))]
    public async Task RpcAndIrFileBindingsReachTheSameDecision(string kind)
    {
        var (grant, expected) = kind switch
        {
            "exact" => (new Grant("file.read", Path.Combine(_root, "a.txt"), ["read"]), true),
            "directory" => (new Grant("file.read", _root + "/*", ["read"]), true),
            "native-separator" => (new Grant("file.read", Path.Combine(_root, "*"), ["read"]), true),
            "container" => (new Grant("file.read", _container.FullName + "/*", ["read"]), true),
            "wildcard" => (new Grant("file.read", "*", ["read"]), false),
            "other-file" => (new Grant("file.read", Path.Combine(_root, "b.txt"), ["read"]), false),
            "file-as-directory" => (new Grant("file.read", Path.Combine(_root, "a.txt") + "/*", ["read"]), false),
            "case-variant" => (new Grant("file.read", _root.ToUpperInvariant() + "/*", ["read"]), OperatingSystem.IsWindows()),
            "expired" => (new Grant("file.read", _root + "/*", ["read"], DateTimeOffset.UtcNow.AddMinutes(-1)), false),
            "write-action" => (new Grant("file.read", _root + "/*", ["write"]), false),
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };
        var identity = new PluginIdentity("parity." + kind + "." + Guid.NewGuid().ToString("N"), "1");
        Grant[] grants = [grant, new("broker.read", "worker", ["read"]), new("dotboxd.runtime.async")];
        var policy = new SharedPolicy(identity, 1, grants.Select(g => new Request(g.Id)), grants);
        var session = new CapabilitySession(identity, 1);

        var rpc = await RpcAllowsAsync(new CapabilityBrokerContext(session, policy, new CapabilityResourceLimits()));
        var ir = await IrAllowsAsync(policy, session);

        Assert.Equal(expected, rpc);
        Assert.Equal(rpc, ir);
    }

    private async Task<bool> RpcAllowsAsync(CapabilityBrokerContext context)
    {
        using var broker = new CapabilityBroker();
        var service = new WorkerCapabilities(context, broker, _root);
        try
        {
            return await service.ReadAsync("a.txt") == "hello";
        }
        catch (Exception)
        {
            return false;
        }
        finally
        {
            DotBoxD.Hosting.Capabilities.CapabilityStorageRootRegistry.Shared.Unregister(context.Session.Identity.Id, _root);
            DotBoxD.Hosting.Capabilities.CapabilityStorageRootRegistry.Shared.Unregister(context.Session.Identity.Id, _container.FullName);
        }
    }

    private async Task<bool> IrAllowsAsync(SharedPolicy shared, CapabilitySession session)
    {
        var host = SandboxTestHost.Create();
        var module = await host.ImportJsonAsync(InterpreterAndPolicyTests.FileReadJson("a.txt"));
        var policy = SandboxPolicyBuilder.Create()
            .AllowRuntimeAsync()
            .GrantFileRead(_root, 1024)
            .WithCapabilityPolicy(shared)
            .WithFuel(5_000)
            .WithWallTime(TimeSpan.FromSeconds(5))
            .Build();
        var plan = await host.PrepareAsync(module, policy);
        var result = await host.ExecuteAsync(plan, "main", SandboxValue.Unit,
            new SandboxExecutionOptions { Mode = ExecutionMode.Interpreted, CapabilitySession = session });
        return result.Succeeded && result.Value is StringValue { Value: "hello" };
    }

    public void Dispose() => _container.Delete(recursive: true);
}
