using System.Reflection;
using System.Runtime.Loader;
using CurrentPeer = DotBoxD.Services.Tests.GeneratedFixtures.Compatibility.WirePeer;

namespace DotBoxD.Services.Tests.Protocol.Compatibility;

/// <summary>Runs the shared wire peer against the last published packages, isolated from current code.</summary>
internal static class PreviousReleasePeer
{
    private static readonly Assembly s_assembly = Load();

    /// <summary>The version the project file pins.</summary>
    internal static string PinnedVersion { get; } =
        s_assembly.GetCustomAttributes<AssemblyMetadataAttribute>().Single(data => data.Key == "PreviousDotBoxDVersion").Value!;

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
            if (File.Exists(path))
            {
                return LoadFromAssemblyPath(path);
            }

            // Falling back to the default context would quietly test current code against itself.
            return assemblyName.Name!.StartsWith("DotBoxD", StringComparison.Ordinal) ||
                assemblyName.Name.StartsWith("MessagePack", StringComparison.Ordinal)
                ? throw new FileNotFoundException("The previous release peer is incomplete.", path)
                : null;
        }
    }
}
