using DotBoxD.Capabilities;
using DotBoxD.Kernels.Sandbox;

namespace DotBoxD.Hosting.Capabilities;

/// <summary>A storage path authorized by one grant.</summary>
/// <param name="FullPath">Canonical absolute file path.</param>
/// <param name="Directory">Directory that contains the file.</param>
/// <param name="Leaf">Portable file name.</param>
/// <param name="GrantDirectory">Directory of the matching grant; a private root for directory grants.</param>
/// <param name="IsDirectoryGrant">True for a <c>/*</c> grant, false for an exact-file grant.</param>
internal sealed record CapabilityStoragePath(
    string FullPath, string Directory, string Leaf, string GrantDirectory, bool IsDirectoryGrant);

internal static class CapabilityStoragePathResolver
{
    /// <summary>Prefix of in-flight temporary files. Plugins cannot name files with it.</summary>
    internal const string TemporaryPrefix = "~dotboxd-tmp-";

    /// <summary>
    /// Authorizes a host path with the shared file matcher, then applies the portable-segment rules
    /// used for worker names to every segment beneath the grant directory. That rejects alternate data
    /// streams, reserved device names, trailing dots or spaces, control characters and traversal on
    /// every platform. The path must already be canonical: inputs that normalization would change
    /// (dot segments, duplicate separators, stripped trailing characters) are rejected, as are UNC
    /// and device paths.
    /// </summary>
    public static CapabilityStoragePath Resolve(CapabilityBrokerContext context, string path, string capability, string action)
    {
        if (!TryCanonicalize(path, out var fullPath))
        {
            throw Denied();
        }

        var decision = CapabilityResourcePaths.AuthorizeFile(
            context.Policy, context.Session, capability, fullPath, action, DateTimeOffset.UtcNow, out var grant);
        if (!decision.Allowed || grant is null ||
            !CapabilityResourcePaths.TryGetGrantDirectory(grant.Resource, out var grantDirectory))
        {
            throw Denied();
        }

        if (!IsPortableBeneath(fullPath, grantDirectory))
        {
            throw Denied();
        }

        return new CapabilityStoragePath(
            fullPath,
            Path.GetDirectoryName(fullPath)!,
            Path.GetFileName(fullPath),
            Path.GetFullPath(grantDirectory.EndsWith(':') ? grantDirectory + "/" : grantDirectory),
            CapabilityResourcePaths.Normalize(grant.Resource).EndsWith("/*", StringComparison.Ordinal));
    }

    /// <summary>
    /// Authorizes the path again during an admitted operation. A revocation cancels the operation, so it
    /// is not reported as a denial of the path.
    /// </summary>
    public static CapabilityStoragePath Reauthorize(
        CapabilityBrokerContext context, string path, string capability, string action, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            return Resolve(context, path, capability, action);
        }
        catch (CapabilityStorageException denial) when (!CapabilityAuthorizer.IsCurrent(context.Policy, context.Session))
        {
            throw new OperationCanceledException("Storage authority was revoked during the operation.", denial);
        }
    }

    private static bool IsPortableBeneath(string fullPath, string grantDirectory)
    {
        var normalizedPath = CapabilityResourcePaths.Normalize(fullPath);
        var normalizedRoot = CapabilityResourcePaths.Normalize(grantDirectory).TrimEnd('/');
        if (normalizedPath.Length <= normalizedRoot.Length + 1 ||
            !normalizedPath.StartsWith(normalizedRoot + "/", CapabilityResourcePaths.PathComparison))
        {
            return false;
        }

        var relative = normalizedPath[(normalizedRoot.Length + 1)..];
        return SandboxLiteralConstraints.IsPortableRelativePath(relative) &&
               !relative.Split('/').Any(segment => segment.StartsWith(TemporaryPrefix, StringComparison.OrdinalIgnoreCase));
    }

    internal static bool TryCanonicalize(string path, out string fullPath)
    {
        fullPath = string.Empty;
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path) ||
            path.StartsWith(@"\\", StringComparison.Ordinal) || path.StartsWith("//", StringComparison.Ordinal))
        {
            return false;
        }

        string candidate;
        try
        {
            candidate = Path.GetFullPath(path);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }

        if (!string.Equals(
                CapabilityResourcePaths.Normalize(candidate),
                CapabilityResourcePaths.Normalize(path),
                StringComparison.Ordinal) ||
            Path.EndsInDirectorySeparator(candidate))
        {
            return false;
        }

        fullPath = candidate;
        return true;
    }

    private static CapabilityStorageException Denied() => new("Storage path is not authorized.");
}
