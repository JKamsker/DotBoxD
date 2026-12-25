using System.Buffers;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using DotBoxD.Codecs.MessagePack;
using DotBoxD.Services.Tests.GeneratedFixtures.ConstructorReplay;
using DotBoxD.Services.Tests.Protocol.MessagePack.ConstructorReplay;
using MessagePack;
using MessagePack.Internal;
using Xunit;

namespace DotBoxD.Services.Tests.Protocol;

public sealed class MessagePackCollectiblePluginTests
{
    [Fact]
    public void Hot_plugin_payload_does_not_keep_its_load_context_alive()
    {
        var context = SendFromPlugin();

        for (var i = 0; context.IsAlive && i < 50; i++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }

        Assert.False(context.IsAlive, "A frequently sent payload must not keep an unloaded plugin in memory.");
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference SendFromPlugin()
    {
        var context = new AssemblyLoadContext("plugin", isCollectible: true);
        var assembly = context.LoadFromAssemblyPath(typeof(GeneratedPluginDto).Assembly.Location);
        var payload = assembly.GetType(typeof(GeneratedPluginDto).FullName!, throwOnError: true)!;
        var status = assembly.GetType(typeof(GeneratedPluginStatus).FullName!, throwOnError: true)!;
        var resolver = assembly.GetCustomAttribute<GeneratedAssemblyMessagePackResolverAttribute>()!.ResolverType;
        var serializer = new MessagePackRpcSerializer(MessagePackRpcSerializer.CreateCollectibleOptions(
            (IFormatterResolver)resolver.GetField("Instance")!.GetValue(null)!));
        var value = Activator.CreateInstance(payload, Enum.ToObject(status, 1), new[] { 1, 2 })!;

        typeof(MessagePackCollectiblePluginTests).GetMethod(nameof(Send), BindingFlags.NonPublic | BindingFlags.Static)!
            .MakeGenericMethod(payload).Invoke(null, [serializer, value]);

        // .NET 10 no longer has the cache that retained these methods, but .NET 8 and 9 do.
        Type[] members =
        [
            status,
            status.MakeArrayType(),
            typeof(Nullable<>).MakeGenericType(status),
            typeof(List<>).MakeGenericType(status),
            typeof(IReadOnlyList<>).MakeGenericType(status),
        ];
        Assert.All(members, static member =>
        {
            Assert.True(ConstructorReplayDirectCheckCompiler.Bind("Copy", member).DeclaringType!.IsCollectible);
            Assert.True(ConstructorReplayDirectCheckCompiler.Bind("Equal", member).DeclaringType!.IsCollectible);
        });

        context.Unload();
        return new WeakReference(context);
    }

    private static void Send<T>(MessagePackRpcSerializer serializer, object value)
    {
        var writer = new ArrayBufferWriter<byte>();
        for (var i = 0; i < SerializedConstructorReplay.CompilationThreshold + 10; i++)
        {
            writer.Clear();
            serializer.Serialize(writer, (T)value);
        }

        Assert.NotEqual(0, writer.WrittenCount);
        Assert.True(ConstructorReplayTestSupport.HasDirectCheck<T>());
    }
}
