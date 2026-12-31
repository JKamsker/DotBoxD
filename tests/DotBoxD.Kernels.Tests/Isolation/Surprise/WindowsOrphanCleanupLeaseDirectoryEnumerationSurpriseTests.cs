using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using DotBoxD.Isolation;

namespace DotBoxD.Kernels.Tests.Isolation;

public sealed class WindowsOrphanCleanupLeaseDirectoryEnumerationSurpriseTests
{
    [WindowsFact]
    [SupportedOSPlatform("windows10.0.16299")]
    public void Missing_lease_directory_is_an_empty_cleanup()
    {
        var stateDirectory = Path.Combine(Path.GetTempPath(), "dotboxd-missing-" + Guid.NewGuid().ToString("N"));

        var result = new WindowsAppContainerBackend(new WindowsAppContainerOptions { StateDirectory = stateDirectory })
            .RemoveOrphanedResources();

        Assert.Equal(0, result.RemovedLeases);
        Assert.Equal(0, result.RemovedProfiles);
        Assert.Empty(result.Errors);
    }

    [Fact]
    [SupportedOSPlatform("windows10.0.16299")]
    public void Unlistable_lease_directory_returns_an_error_without_cleanup_side_effects()
    {
        var root = Directory.CreateTempSubdirectory("dotboxd-unlistable-journals-");
        var stateDirectory = root.CreateSubdirectory("state");
        var sentinel = Path.Combine(stateDirectory.FullName, "retain.lease");
        File.WriteAllText(sentinel, "journal must remain untouched");

        try
        {
            using (DenyListing(stateDirectory))
            {
                var result = new WindowsAppContainerBackend(
                    new WindowsAppContainerOptions { StateDirectory = stateDirectory.FullName })
                    .RemoveOrphanedResources();

                Assert.Equal(0, result.RemovedLeases);
                Assert.Equal(0, result.RemovedProfiles);
                Assert.NotEmpty(result.Errors);
            }

            Assert.True(File.Exists(sentinel));
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    private static IDisposable DenyListing(DirectoryInfo directory)
        => OperatingSystem.IsWindows() ? new WindowsListingDeny(directory) : new UnixListingDeny(directory);

    [UnsupportedOSPlatform("windows")]
    private sealed class UnixListingDeny : IDisposable
    {
        private readonly string _path;
        private readonly UnixFileMode _mode;

        public UnixListingDeny(DirectoryInfo directory)
        {
            _path = directory.FullName;
            _mode = File.GetUnixFileMode(_path);
            File.SetUnixFileMode(_path, UnixFileMode.None);
        }

        public void Dispose() => File.SetUnixFileMode(_path, _mode);
    }

    [SupportedOSPlatform("windows")]
    private sealed class WindowsListingDeny : IDisposable
    {
        private readonly DirectoryInfo _directory;
        private readonly DirectorySecurity _security;

        public WindowsListingDeny(DirectoryInfo directory)
        {
            _directory = directory;
            _security = directory.GetAccessControl();
            var denied = directory.GetAccessControl();
            denied.AddAccessRule(new FileSystemAccessRule(
                new SecurityIdentifier(WellKnownSidType.WorldSid, null),
                FileSystemRights.ListDirectory,
                AccessControlType.Deny));
            directory.SetAccessControl(denied);
        }

        public void Dispose() => _directory.SetAccessControl(_security);
    }
}
