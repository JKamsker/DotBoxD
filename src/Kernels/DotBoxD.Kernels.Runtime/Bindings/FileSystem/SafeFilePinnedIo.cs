using DotBoxD.Kernels.Model;
using DotBoxD.Kernels.Runtime.PinnedFiles;
using DotBoxD.Kernels.Sandbox;
using Microsoft.Win32.SafeHandles;

namespace DotBoxD.Kernels.Runtime.Bindings.FileSystem;

/// <summary>
/// IR file I/O on the pinned-directory primitives shared with the capability storage broker. The
/// granted root is opened without following its final component, every directory below it is opened
/// relative to its pinned parent, and the leaf is opened, created and renamed relative to the pinned
/// directory. A component replaced by a link or converted into a junction after the path check cannot
/// redirect the operation outside the root, and files with several hard links are rejected.
/// </summary>
internal static class SafeFilePinnedIo
{
    private static readonly AsyncLocal<(Action<string> Before, Action<string> After)?> LeafAccessForTests = new();

    /// <summary>Test hooks invoked with the leaf directory right before and after the leaf is opened or created.</summary>
    internal static IDisposable UseLeafAccessForTests(Action<string> before, Action<string> after)
    {
        var previous = LeafAccessForTests.Value;
        LeafAccessForTests.Value = (before, after);
        return new LeafAccessScope(previous);
    }

    internal static void BeforeLeafAccess(string fullPath) => LeafAccessForTests.Value?.Before(Path.GetDirectoryName(fullPath)!);

    internal static void AfterLeafAccess(string fullPath) => LeafAccessForTests.Value?.After(Path.GetDirectoryName(fullPath)!);

    /// <summary>Opens the directory that contains <paramref name="fullPath"/> below the granted root.</summary>
    public static PinnedDirectory OpenParent(string rootFull, string fullPath, string bindingId)
        => Translate(bindingId, () =>
        {
            var root = PinnedDirectory.PinRoot(Path.TrimEndingDirectorySeparator(rootFull));
            var relative = Path.GetRelativePath(Path.TrimEndingDirectorySeparator(rootFull), Path.GetDirectoryName(fullPath)!);
            if (relative is "." or "")
            {
                return root;
            }

            using (root)
            {
                return root.OpenDescendant(relative.Split(
                    [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries));
            }
        });

    /// <summary>Opens a regular, singly linked file for reading.</summary>
    public static SafeFileHandle OpenRead(string rootFull, string fullPath, string bindingId)
    {
        using var directory = OpenParent(rootFull, fullPath, bindingId);
        SafeFileNoFollow.InvokeBeforeUnixReadOpenForTests();
        BeforeLeafAccess(fullPath);
        var handle = Translate(bindingId, () => directory.OpenRead(Path.GetFileName(fullPath)));
        AfterLeafAccess(fullPath);
        return handle;
    }

    /// <summary>Runs a pinned operation and maps its failures to sandbox errors.</summary>
    public static T Translate<T>(string bindingId, Func<T> operation)
    {
        try
        {
            return operation();
        }
        catch (PinnedPathException ex)
        {
            throw Map(ex, bindingId);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            throw Error(SandboxErrorCode.NotFound, $"{bindingId} denied: file was not found");
        }
    }

    public static void Translate(string bindingId, Action operation)
        => Translate(bindingId, () =>
        {
            operation();
            return true;
        });

    public static SandboxRuntimeException Map(PinnedPathException exception, string bindingId)
        => exception.Failure switch
        {
            PinnedPathFailure.HardLink => Error(SandboxErrorCode.PermissionDenied, "file access denied: hard links are not allowed"),
            PinnedPathFailure.Exists => Error(SandboxErrorCode.PermissionDenied, $"{bindingId} denied: path already exists"),
            _ => Error(SandboxErrorCode.PermissionDenied, "file access denied: reparse points are not allowed")
        };

    private static SandboxRuntimeException Error(SandboxErrorCode code, string message) => new(new SandboxError(code, message));

    private sealed class LeafAccessScope((Action<string> Before, Action<string> After)? previous) : IDisposable
    {
        public void Dispose() => LeafAccessForTests.Value = previous;
    }
}
