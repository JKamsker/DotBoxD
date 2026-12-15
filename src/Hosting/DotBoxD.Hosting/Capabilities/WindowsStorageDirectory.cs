using DotBoxD.Kernels.Runtime;
using Microsoft.Win32.SafeHandles;

namespace DotBoxD.Hosting.Capabilities;

internal sealed class WindowsStorageDirectory : IDisposable
{
    private readonly Stack<SafeFileHandle> _handles = new();

    private WindowsStorageDirectory() { }

    public static WindowsStorageDirectory Pin(string directory)
    {
        var root = Path.GetPathRoot(directory);
        if (string.IsNullOrEmpty(root) || root.Length == directory.Length || !Path.IsPathFullyQualified(directory) ||
            root.StartsWith(@"\\", StringComparison.Ordinal))
        {
            throw new CapabilityStorageException("Storage requires a private local directory.");
        }

        var lease = new WindowsStorageDirectory();
        try
        {
            var current = root;
            foreach (var component in directory[root.Length..].Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
            {
                current = Path.Combine(current, component);
                lease._handles.Push(SafeFileNoFollow.PinWindowsDirectory(current));
            }

            return lease;
        }
        catch
        {
            lease.Dispose();
            throw;
        }
    }

    public void Dispose()
    {
        while (_handles.TryPop(out var handle))
            handle.Dispose();
    }
}
