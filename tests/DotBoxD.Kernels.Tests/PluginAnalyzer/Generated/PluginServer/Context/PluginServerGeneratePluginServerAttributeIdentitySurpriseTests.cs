using System.Collections.Immutable;

namespace DotBoxD.Kernels.Tests.PluginAnalyzer.Generated;

public sealed class PluginServerGeneratePluginServerAttributeIdentitySurpriseTests
{
    [Fact]
    public void Foreign_lookalike_marker_does_not_hijack_real_marker_context()
    {
        var foreignMarker = PluginServerGenerationTestDriver.CompileReference(
                """
                using System;

                namespace DotBoxD.Abstractions
                {
                    [AttributeUsage(AttributeTargets.Class, AllowMultiple = true)]
                    public sealed class GeneratePluginServerAttribute : Attribute
                    {
                        public Type Context { get; set; } = null!;
                    }

                    public sealed class ForeignContext;
                }
                """,
                "ForeignGeneratePluginServer")
            .WithAliases(ImmutableArray.Create("ForeignMarker"));

        var (generated, outputCompilation, generatorDiagnostics) =
            PluginServerGenerationTestDriver.RunWithDiagnostics(
                """
                extern alias ForeignMarker;

                using System.Threading;
                using System.Threading.Tasks;
                using DotBoxD.Abstractions;
                using DotBoxD.Plugins;
                using DotBoxD.Services.Attributes;

                namespace Sample.Game
                {
                    [RpcService]
                    public interface IGameWorld;
                }

                namespace Sample.Game.Ipc
                {
                    public readonly record struct LiveSettingUpdate(string Name, string Value);

                    public interface IGamePluginControlService : DotBoxD.Plugins.IServerExtensionWireClient
                    {
                        ValueTask<string> InstallPluginAsync(string packageJson, CancellationToken ct = default);
                        ValueTask<string> InstallSubscriptionAsync(string packageJson, CancellationToken ct = default);
                        ValueTask<string> InstallServerExtensionAsync(string packageJson, CancellationToken ct = default);
                        ValueTask UpdateSettingsAsync(
                            string pluginId,
                            LiveSettingUpdate[] updates,
                            bool atomic = false,
                            CancellationToken ct = default);
                        ValueTask HoldUntilShutdownAsync(CancellationToken ct = default);
                    }
                }

                namespace DotBoxD.Services.Generated
                {
                    public static class DotBoxDGeneratedExtensions
                    {
                        public static Sample.Game.IGameWorld GetGameWorld(DotBoxD.Services.Peer.RpcPeer peer)
                            => throw new System.InvalidOperationException("not used");
                    }
                }

                namespace Sample.Plugin
                {
                    [ForeignMarker::DotBoxD.Abstractions.GeneratePluginServer(
                        Context = typeof(ForeignMarker::DotBoxD.Abstractions.ForeignContext))]
                    [global::DotBoxD.Abstractions.GeneratePluginServer(Context = typeof(RealContext))]
                    public partial class RemotePluginServer : Sample.Game.IGameWorld;

                    public sealed partial class RealContext;
                }
                """,
                foreignMarker);

        Assert.DoesNotContain(generatorDiagnostics, diagnostic => diagnostic.Id == "DBXK100");
        Assert.DoesNotContain(outputCompilation.GetDiagnostics(), diagnostic => diagnostic.Id.StartsWith("CS", StringComparison.Ordinal));
        Assert.Contains("RealContext", generated, StringComparison.Ordinal);
        Assert.DoesNotContain("ForeignContext", generated, StringComparison.Ordinal);
    }
}
