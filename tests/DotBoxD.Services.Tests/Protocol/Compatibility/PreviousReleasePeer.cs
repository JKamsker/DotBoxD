using System.Reflection;
using System.Runtime.Loader;
using CurrentPeer = DotBoxD.Services.Tests.GeneratedFixtures.Compatibility.WirePeer;

namespace DotBoxD.Services.Tests.Protocol.Compatibility;

/// <summary>Runs the shared wire peer against the last published packages, isolated from current code.</summary>
internal static class PreviousReleasePeer
{
    private static readonly Assembly s_assembly = Load();

    internal static Assembly ServicesAssembly { get; } =
        AssemblyLoadContext.GetLoadContext(s_assembly)!.LoadFromAssemblyName(new AssemblyName("DotBoxD.Services"));

    internal static Func<Stream, CancellationToken, Task> ServeAsync { get; } =
        Entry<Func<Stream, CancellationToken, Task>>(nameof(CurrentPeer.ServeAsync));

    internal static Func<Stream, CancellationToken, Task<string[]>> CallAsync { get; } =
        Entry<Func<Stream, CancellationToken, Task<string[]>>>(nameof(CurrentPeer.CallAsync));

    private static TDelegate Entry<TDelegate>(string name)
        where TDelegate : Delegate
        => s_assembly.GetType(typeof(CurrentPeer).FullName!, throwOnError: true)!
            .GetMethod(name)!
            .CreateDelegate<TDelegate>();

    private static Assembly Load()
    {
        var context = new PeerLoadContext(Path.Combine(AppContext.BaseDirectory, "previous-release"));
        return context.LoadFromAssemblyName(new AssemblyName("DotBoxD.Services.Tests.PreviousRelease"));
    }

    private sealed class PeerLoadContext(string directory) : AssemblyLoadContext("previous-release")
    {
        protected override Assembly? Load(AssemblyName assemblyName)
        {
            var path = Path.Combine(directory, assemblyName.Name + ".dll");
            return File.Exists(path) ? LoadFromAssemblyPath(path) : null;
        }
    }
}
