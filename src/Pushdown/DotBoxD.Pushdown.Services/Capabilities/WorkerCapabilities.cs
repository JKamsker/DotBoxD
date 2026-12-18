using System.Text;
using DotBoxD.Capabilities;
using DotBoxD.Hosting.Capabilities;
using DotBoxD.Hosting.Execution;
using DotBoxD.Kernels;
using DotBoxD.Kernels.Bindings;
using DotBoxD.Kernels.Model;
using DotBoxD.Kernels.Policies;
using DotBoxD.Kernels.Sandbox;
using DotBoxD.Kernels.Serialization.Json.Hosting;
using DotBoxD.Services.Diagnostics;
using DotBoxD.Services.Peer;

namespace DotBoxD.Pushdown.Services.Capabilities;

/// <summary>One trusted implementation per authenticated session with bounded text and binary operations.</summary>
public sealed class WorkerCapabilities : IWorkerCapabilities
{
    private readonly CapabilityBrokerContext _context;
    private readonly ICapabilityBroker _broker;
    private readonly string _root;

    public WorkerCapabilities(CapabilityBrokerContext context, ICapabilityBroker broker, string storageRoot)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(broker);
        if (!Path.IsPathFullyQualified(storageRoot) || !Directory.Exists(storageRoot))
        {
            throw new ArgumentException("A host-created private storage directory is required.", nameof(storageRoot));
        }
        _root = Path.GetFullPath(storageRoot);
        // Bind the root to this plugin so no other plugin root can equal, contain or lie inside it.
        CapabilityStorageRootRegistry.Shared.Register(context.Session.Identity.Id, _root);
        _context = context;
        _broker = broker;
    }

    /// <summary>
    /// Peer options for serving this broker to its untrusted worker: capability-checked against the session, with
    /// bounded inbound bytes, queue, concurrency, decoded size and streams, a disconnect after a flood of protocol
    /// errors or when the worker stops reading, and a bounded wait for handlers when the worker goes away. Requires a serializer that implements
    /// <see cref="DotBoxD.Services.Serialization.IPayloadElementBudget"/>, such as the MessagePack serializer.
    /// </summary>
    public RpcPeerOptions CreatePeerOptions() => new()
    {
        InboundCapabilitySession = _context.Session,
        InboundCapabilityPolicy = _context.Policy,
        CapabilityAudit = _context.Audit,
        MaxInboundBytes = 4_194_304,
        InboundQueueCapacity = 16,
        MaxConcurrentInboundDispatch = Math.Min(8, _context.Limits.MaxConcurrentOperations),
        // Every operation takes strings or byte arrays, so a request declares only a handful of elements.
        MaxInboundDecodedElements = 1024,
        MaxProtocolErrorsPerSecond = 64,
        InboundDrainTimeout = TimeSpan.FromSeconds(5),
        // No operation takes or returns a stream; these keep the stream limits from being the library's wide defaults
        // should one ever be added, and bound what can wait to be written to a worker that stops reading.
        MaxInboundStreamsPerRequest = 1,
        MaxInboundStreamsPerPeer = 1,
        MaxResponseStreamsPerPeer = 1,
        MaxInboundStreamBufferedBytes = 1024 * 1024,
        MaxPendingOutboundFrames = 256,
        ExceptionTransformer = static _ => new RpcErrorInfo("Worker operation failed.", "WorkerOperationFailed")
    };

    public async Task<string> ReadAsync(string name, CancellationToken ct = default)
    {
        Require("broker.read", "read");
        var data = await _broker.ReadFileAsync(_context, Resolve(name), ct).ConfigureAwait(false);
        return Encoding.UTF8.GetString(data);
    }

    public async Task<byte[]> ReadBytesAsync(string name, CancellationToken ct = default)
    {
        Require("broker.read", "readBytes");
        return await _broker.ReadFileAsync(_context, Resolve(name), ct).ConfigureAwait(false);
    }

    public async Task WriteAsync(string name, string text, CancellationToken ct = default)
    {
        Require("broker.write", "write");
        ArgumentNullException.ThrowIfNull(text);
        if (Encoding.UTF8.GetByteCount(text) > _context.Limits.MaxBytesWritten)
        {
            throw new InvalidDataException("Storage write is too large.");
        }
        await _broker.WriteFileAsync(_context, Resolve(name), Encoding.UTF8.GetBytes(text), ct).ConfigureAwait(false);
    }

    public async Task WriteBytesAsync(string name, byte[] contents, CancellationToken ct = default)
    {
        Require("broker.write", "writeBytes");
        ArgumentNullException.ThrowIfNull(contents);
        if (contents.LongLength > _context.Limits.MaxBytesWritten)
        {
            throw new InvalidDataException("Storage write is too large.");
        }
        await _broker.WriteFileAsync(_context, Resolve(name), contents, ct).ConfigureAwait(false);
    }

    public async Task<string> GetAsync(string url, CancellationToken ct = default)
    {
        Require("broker.get", "get");
        var response = await _broker.GetHttpAsync(_context, new Uri(url, UriKind.Absolute), ct).ConfigureAwait(false);
        return Encoding.UTF8.GetString(response.Body);
    }

    public async Task<string> ExecuteAsync(string moduleJson, CancellationToken ct = default)
    {
        Require("kernel.execute", "execute");
        ArgumentNullException.ThrowIfNull(moduleJson);
        if (Encoding.UTF8.GetByteCount(moduleJson) > 65_536)
        {
            throw new InvalidDataException("IR submission is too large.");
        }

        using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(ct, _context.Session.RevocationToken);
        lifetime.CancelAfter(_context.Limits.EffectiveOperationTimeout);
        using var host = SandboxHost.Create(builder =>
        {
            foreach (var binding in CreateBindings())
            {
                builder.AddBinding(binding);
            }
        });
        var module = await host.ImportJsonAsync(moduleJson, lifetime.Token).ConfigureAwait(false);
        var plan = await host.PrepareAsync(module, CreateSandboxPolicy(), lifetime.Token).ConfigureAwait(false);
        var result = await host.ExecuteAsync(plan, "main", SandboxValue.Unit,
            new SandboxExecutionOptions { Mode = ExecutionMode.Interpreted, CapabilitySession = _context.Session },
            lifetime.Token).ConfigureAwait(false);
        return result.Succeeded && result.Value is StringValue value
            ? value.Value
            : throw new InvalidOperationException("Restricted IR execution failed.");
    }

    public SandboxPolicy CreateSandboxPolicy()
    {
        var builder = SandboxPolicyBuilder.Create().WithCapabilityPolicy(_context.Policy)
            .AllowRuntimeAsync().WithFuel(100_000).WithMaxHostCalls(16)
            .WithWallTime(_context.Limits.EffectiveOperationTimeout);
        foreach (var binding in CreateBindings())
        {
            if (CapabilityAuthorizer.AllowsOperation(_context.Policy, _context.Session, binding.RequiredCapability!))
            {
                builder.Grant(binding.RequiredCapability!, new { }, binding.Effects);
            }
        }
        return builder.Build();
    }

    public IReadOnlyList<BindingDescriptor> CreateBindings() =>
    [
        Create("broker.read", SandboxEffect.HostStateRead, async (args, ct) =>
            SandboxValue.FromString(await ReadAsync(Text(args, 0), ct).ConfigureAwait(false))),
        Create("broker.get", SandboxEffect.HostStateRead, async (args, ct) =>
            SandboxValue.FromString(await GetAsync(Text(args, 0), ct).ConfigureAwait(false))),
        Create("broker.write", SandboxEffect.HostStateWrite, async (args, ct) =>
        {
            await WriteAsync(Text(args, 0), Text(args, 1), ct).ConfigureAwait(false);
            return SandboxValue.Unit;
        })
    ];

    private BindingDescriptor Create(string id, SandboxEffect effect,
        Func<IReadOnlyList<SandboxValue>, CancellationToken, Task<SandboxValue>> invoke)
    {
        var write = effect == SandboxEffect.HostStateWrite;
        return new BindingDescriptor(id, SemVersion.One,
            write ? [SandboxType.String, SandboxType.String] : [SandboxType.String],
            write ? SandboxType.Unit : SandboxType.String,
            SandboxEffect.Cpu | SandboxEffect.Alloc | SandboxEffect.Audit | effect, id,
            BindingCostModel.Fixed(75), AuditLevel.PerResource,
            write ? BindingSafety.SideEffectingExternal : BindingSafety.ReadOnlyExternal,
            async (context, args, ct) =>
            {
                if (context.CapabilitySession != _context.Session ||
                    !ReferenceEquals(context.Policy.CapabilityPolicy, _context.Policy))
                {
                    throw new UnauthorizedAccessException("Binding belongs to a different session.");
                }

                var started = DateTimeOffset.UtcNow;
                var value = await invoke(args, ct).ConfigureAwait(false);
                context.Checkpoint();
                context.Audit.Write(new SandboxAuditEvent(context.RunId, "BindingCall", started, true,
                    BindingId: id, CapabilityId: id, Effect: effect, ResourceId: id,
                    Fields: context.BindingAuditFields("worker", started)));
                return value;
            },
            CompiledBinding.RuntimeStub("DotBoxD.Kernels.Runtime.CompiledRuntime", "CallBinding"),
            GrantValidator: static (_, _) => { })
        { IsAsync = true, AuthorizesCapabilityResource = true }; // Require() checks resource and action.
    }

    private static string Text(IReadOnlyList<SandboxValue> args, int index) => ((StringValue)args[index]).Value;

    private string Resolve(string name)
    {
        if (!SandboxLiteralConstraints.IsPortableRelativePath(name) || name.Contains('/') || name.Contains('\\'))
        {
            Deny("file", "[invalid]");
        }
        return Path.Combine(_root, name);
    }

    private void Require(string id, string action)
    {
        if (!CapabilityAuthorizer.Authorize(_context.Policy, _context.Session, id, "worker", action, DateTimeOffset.UtcNow).Allowed)
        {
            Deny(id, "worker");
        }
    }

    private void Deny(string id, string resource)
    {
        _context.AuditSink.Record(new CapabilityAuditEvent(DateTimeOffset.UtcNow, Guid.NewGuid(), _context.Session.Identity,
            _context.Session.PolicyVersion, id, resource, false, "denied"));
        throw new UnauthorizedAccessException("Capability denied.");
    }
}
