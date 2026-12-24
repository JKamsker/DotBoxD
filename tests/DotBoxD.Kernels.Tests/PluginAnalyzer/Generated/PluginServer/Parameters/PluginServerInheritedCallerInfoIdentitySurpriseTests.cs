using Microsoft.CodeAnalysis;

namespace DotBoxD.Kernels.Tests.PluginAnalyzer.Generated;

public sealed class PluginServerInheritedCallerInfoIdentitySurpriseTests
{
    [Fact]
    public void Foreign_lookalike_caller_info_attribute_does_not_conflict_in_inherited_methods()
    {
        var foreignCallerMemberName = PluginServerGenerationTestDriver.CompileReference(
            """
            namespace System.Runtime.CompilerServices
            {
                [System.AttributeUsage(System.AttributeTargets.Parameter)]
                public sealed class CallerMemberNameAttribute : System.Attribute;
            }
            """,
            "ForeignCallerInfo").WithProperties(
                MetadataReferenceProperties.Assembly.WithAliases(["ForeignCallerInfo"]));

        var source = ServerSource("""
            [ForeignCallerInfo::System.Runtime.CompilerServices.CallerMemberName]
            """, rightAttribute: "");

        var (generated, outputCompilation, generatorDiagnostics) =
            PluginServerGenerationTestDriver.RunWithDiagnostics(source, foreignCallerMemberName);

        Assert.DoesNotContain(
            generatorDiagnostics,
            diagnostic => diagnostic.Id == "DBXK100");
        Assert.DoesNotContain(
            "[global::System.Runtime.CompilerServices.CallerMemberNameAttribute] string @member = \"\"",
            generated,
            StringComparison.Ordinal);
        PluginServerGenerationTestDriver.AssertNoCompilationErrors(outputCompilation);
    }

    [Theory]
    [InlineData("[CallerMemberName]", "[CallerFilePath]")]
    [InlineData("[CallerMemberName]", "")]
    [InlineData("", "[CallerFilePath]")]
    public void Genuine_caller_info_attributes_still_report_inherited_conflicts(string left, string right)
    {
        var source = ServerSource(left, right);

        var (_, _, generatorDiagnostics) = PluginServerGenerationTestDriver.RunWithDiagnostics(source);

        Assert.Contains(
            generatorDiagnostics,
            diagnostic => diagnostic.Id == "DBXK100" &&
                          diagnostic.GetMessage().Contains("inherited", StringComparison.OrdinalIgnoreCase) &&
                          diagnostic.GetMessage().Contains("caller", StringComparison.OrdinalIgnoreCase));
    }

    private static string ServerSource(string leftAttribute, string rightAttribute)
        => $$"""
            {{(leftAttribute.Contains("Foreign", StringComparison.Ordinal) ? "extern alias ForeignCallerInfo;" : string.Empty)}}

            using System.Runtime.CompilerServices;
            using System.Threading;
            using System.Threading.Tasks;
            using DotBoxD.Abstractions;
            using DotBoxD.Plugins;
            using DotBoxD.Services.Attributes;

            namespace Regression.Game
            {
                [RpcService]
                public interface ILeftWorld
                {
                    ValueTask TraceAsync({{leftAttribute}} string member = "");
                }

                [RpcService]
                public interface IRightWorld
                {
                    ValueTask TraceAsync({{rightAttribute}} string member = "");
                }

                [RpcService]
                public interface IGameWorldAccess : ILeftWorld, IRightWorld;
            }

            namespace Regression.Game.Ipc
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
                    public static Regression.Game.IGameWorldAccess GetGameWorldAccess(
                        DotBoxD.Services.Peer.RpcPeer peer)
                        => throw new System.InvalidOperationException("not used");
                }
            }

            namespace Regression.Plugin
            {
                using DotBoxD.Abstractions;
                using Regression.Game;

                [GeneratePluginServer(Context = typeof(RemotePluginContext))]
                public partial class RemotePluginServer : IGameWorldAccess;

                public sealed partial class RemotePluginContext;
            }
            """;
}
