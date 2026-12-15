using DotBoxD.Capabilities;
using DotBoxD.Isolation;

namespace DotBoxD.Kernels.Tests.Isolation;

/// <summary>Host-denied paths are enforced by the supervisor for every backend.</summary>
public sealed class WorkerPathPolicyTests
{
    [Fact]
    public async Task SupervisorRejectsPathsEqualToInsideOrContainingADeniedPath()
    {
        var root = Directory.CreateTempSubdirectory("dotboxd-deny-");
        try
        {
            var denied = root.CreateSubdirectory("broker-private");
            var inside = denied.CreateSubdirectory("plugin");
            var sibling = root.CreateSubdirectory("plugin-data");
            var backend = new RecordingBackend();
            var supervisor = new WorkerSupervisor(backend, new WorkerSupervisorOptions { DeniedPaths = [denied.FullName] });

            foreach (var exposed in new[] { denied.FullName, inside.FullName, root.FullName })
            {
                await Assert.ThrowsAsync<WorkerLaunchException>(
                    () => supervisor.StartAsync(Request(sibling.FullName), Profile(reads: [sibling.FullName, exposed])).AsTask());
                await Assert.ThrowsAsync<WorkerLaunchException>(
                    () => supervisor.StartAsync(Request(sibling.FullName), Profile(reads: [sibling.FullName], writes: [exposed])).AsTask());
            }

            await Assert.ThrowsAsync<WorkerLaunchException>(
                () => supervisor.StartAsync(Request(inside.FullName), Profile(reads: [sibling.FullName])).AsTask());
            Assert.Equal(0, backend.Launches);

            await Assert.ThrowsAsync<InvalidOperationException>(
                () => supervisor.StartAsync(Request(sibling.FullName), Profile(reads: [sibling.FullName])).AsTask());
            Assert.Equal(1, backend.Launches);
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [Fact]
    public void LinkedAliasesOfADeniedPathAreRejected()
    {
        var root = Directory.CreateTempSubdirectory("dotboxd-deny-link-");
        try
        {
            var denied = root.CreateSubdirectory("broker-private");
            var alias = Path.Combine(root.FullName, "alias");
            try
            {
                Directory.CreateSymbolicLink(alias, denied.FullName);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Creating links needs a privilege on some Windows hosts. The direct cases still run above.
                return;
            }

            var profile = Profile(reads: [Path.Combine(alias, "nested")]);
            Assert.Throws<WorkerLaunchException>(
                () => WorkerPathPolicy.EnsureNotDenied(Request(Path.Combine(alias, "nested", "worker")), profile, [denied.FullName]));
            Assert.Throws<WorkerLaunchException>(
                () => WorkerPathPolicy.EnsureNotDenied(Request(denied.FullName), Profile(reads: [denied.FullName]), [alias]));
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [Fact]
    public void DeniedPathsMustBeAbsolute()
        => Assert.Throws<ArgumentException>(() => WorkerPathPolicy.EnsureNotDenied(
            Request(Path.GetTempPath()), Profile(reads: [Path.GetTempPath()]), ["relative"]));

    private static WorkerLaunchRequest Request(string directory) =>
        new(new PluginIdentity("deny.test", "1"), Path.Combine(directory, "worker"));

    private static IsolationProfile Profile(string[] reads, string[]? writes = null) =>
        new("deny", AllowedReadPaths: reads, AllowedWritePaths: writes) { RequireAuthenticatedIpc = false };

    private sealed class RecordingBackend : IWorkerIsolationBackend
    {
        public int Launches { get; private set; }

        public bool IsSupported(IsolationProfile profile) => true;

        public ValueTask<WorkerProcess> LaunchAsync(WorkerLaunchRequest request, IsolationProfile profile, CancellationToken cancellationToken = default)
        {
            Launches++;
            throw new InvalidOperationException("Launch reached the backend.");
        }
    }
}
