using DotBoxD.Kernels.Model;
using DotBoxD.Plugins;
using DotBoxD.Plugins.Runtime;
using DotBoxD.Plugins.Runtime.Hooks;

namespace DotBoxD.Kernels.Tests.Plugins.Hooks;

public sealed class RemotePipelineNullInstallResultSurpriseTests
{
    [Theory]
    [InlineData("hooks")]
    [InlineData("subscriptions")]
    public async Task Generated_local_terminals_reject_null_install_results_and_roll_back_callbacks(string registryKind)
    {
        var handlers = new RemoteLocalHandlerRegistry();
        string? callbackSubscriptionId = null;
        var failure = Record.Exception(() => RegisterLocalTerminal(
            registryKind,
            package =>
            {
                callbackSubscriptionId = CallbackSubscriptionId(package);
                return ValueTask.FromResult<string>(null!);
            },
            handlers,
            static (_, _) => ValueTask.CompletedTask));

        var exception = Assert.IsType<InvalidOperationException>(failure);
        Assert.Contains("remote", exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("null", exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.NotNull(callbackSubscriptionId);

        var dispatchFailure = await Assert.ThrowsAsync<InvalidOperationException>(
            async () => await handlers.DispatchAsync(callbackSubscriptionId!, ReadOnlyMemory<byte>.Empty, Context()));

        Assert.Contains("No remote local handler", dispatchFailure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Generated_local_result_terminal_rejects_null_install_results_and_rolls_back_callback()
    {
        var handlers = new RemoteLocalHandlerRegistry();
        string? callbackSubscriptionId = null;
        var failure = Record.Exception(() => new RemoteHookRegistry(
                package =>
                {
                    callbackSubscriptionId = CallbackSubscriptionId(package);
                    return ValueTask.FromResult<string>(null!);
                },
                handlers)
            .On<RemoteResultEvent>()
            .UseGeneratedLocalResultChain<RemoteResult>(
                ResultPackage(),
                static (_, _) => new RemoteResult(true, null)));

        var exception = Assert.IsType<InvalidOperationException>(failure);
        Assert.Contains("remote", exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("null", exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.NotNull(callbackSubscriptionId);

        var dispatchFailure = await Assert.ThrowsAsync<InvalidOperationException>(
            async () => await handlers.DispatchResultAsync(callbackSubscriptionId!, ReadOnlyMemory<byte>.Empty, Context()));

        Assert.Contains("No remote local result handler", dispatchFailure.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("hooks")]
    [InlineData("subscriptions")]
    public async Task Generated_local_terminals_keep_callbacks_dispatchable_after_non_null_install_results(string registryKind)
    {
        var handlers = new RemoteLocalHandlerRegistry();
        string? callbackSubscriptionId = null;
        var invoked = false;

        RegisterLocalTerminal(
            registryKind,
            package =>
            {
                callbackSubscriptionId = CallbackSubscriptionId(package);
                return ValueTask.FromResult("installed");
            },
            handlers,
            (_, _) =>
            {
                invoked = true;
                return ValueTask.CompletedTask;
            });

        Assert.NotNull(callbackSubscriptionId);
        await handlers.DispatchAsync(callbackSubscriptionId!, ReadOnlyMemory<byte>.Empty, Context());

        Assert.True(invoked);
    }

    private static void RegisterLocalTerminal(
        string registryKind,
        Func<PluginPackage, ValueTask<string>> install,
        RemoteLocalHandlerRegistry handlers,
        Func<RemoteEvent, HookContext, ValueTask> handler)
    {
        var package = LocalPackage();
        var decoder = (Func<ReadOnlyMemory<byte>, RemoteEvent>)(static _ => new RemoteEvent("event"));

        if (registryKind == "hooks")
        {
            new RemoteHookRegistry(install, handlers)
                .On<RemoteEvent>()
                .UseGeneratedLocalChain(package, handler, decoder);
            return;
        }

        new RemoteSubscriptionRegistry(install, handlers)
            .On<RemoteEvent>()
            .UseGeneratedLocalChain(package, handler, decoder);
    }

    private static string CallbackSubscriptionId(PluginPackage package)
        => package.Module.Metadata["callbackSubscriptionId"];

    private static HookContext Context() => new(new InMemoryPluginMessageSink(), CancellationToken.None);

    private static PluginPackage LocalPackage()
    {
        var package = FireDamagePluginPackage.Create();
        return package with
        {
            Manifest = package.Manifest with
            {
                Subscriptions =
                [
                    new HookSubscriptionManifest(typeof(RemoteEvent).FullName!, "FireDamageKernel")
                    {
                        LocalTerminal = true,
                        ProjectedType = typeof(RemoteEvent).FullName
                    }
                ]
            }
        };
    }

    private static PluginPackage ResultPackage()
        => PluginPackage.Create(
            new PluginManifest(
                "remote-result-null-install",
                $"IEventKernel<{typeof(RemoteResultEvent).FullName}>",
                ExecutionMode.Auto,
                [],
                [],
                [
                    new HookSubscriptionManifest(typeof(RemoteResultEvent).FullName!, "ResultKernel")
                    {
                        ResultLocalTerminal = true,
                        ResultType = typeof(RemoteResult).FullName
                    }
                ]),
            new SandboxModule(
                "remote-result-null-install",
                SemVersion.One,
                SemVersion.One,
                [],
                [],
                new Dictionary<string, string>(StringComparer.Ordinal)),
            new KernelEntrypoints("ShouldHandle", "Handle"));

    private sealed record RemoteEvent(string Id);

    [Hook("remote.result", typeof(RemoteResult))]
    private sealed record RemoteResultEvent(string Id);

    private readonly record struct RemoteResult(bool Success, string? Reason) : IHookResult;
}
