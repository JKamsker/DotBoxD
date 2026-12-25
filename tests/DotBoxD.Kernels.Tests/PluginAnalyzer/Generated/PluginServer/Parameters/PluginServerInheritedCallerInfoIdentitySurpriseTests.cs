using Microsoft.CodeAnalysis;

namespace DotBoxD.Kernels.Tests.PluginAnalyzer.Generated;

public sealed class PluginServerInheritedCallerInfoIdentitySurpriseTests
{
    [Theory]
    [InlineData("", true)]
    [InlineData("[CallerFilePath]", true)]
    [InlineData("[CallerMemberName]", false)]
    public void Polyfilled_caller_info_attribute_counts_as_the_framework_attribute(string rightAttribute, bool conflicts)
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
            """, rightAttribute);

        var (_, _, generatorDiagnostics) =
            PluginServerGenerationTestDriver.RunWithDiagnostics(source, foreignCallerMemberName);

        // The compiler passes the caller's name for a polyfilled attribute as well.
        Assert.Equal(conflicts, generatorDiagnostics.Any(diagnostic => diagnostic.Id == "DBXK100"));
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
