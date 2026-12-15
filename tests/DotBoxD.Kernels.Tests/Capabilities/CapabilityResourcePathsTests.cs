using DotBoxD.Capabilities;
using Grant = DotBoxD.Capabilities.CapabilityGrant;
using Request = DotBoxD.Capabilities.CapabilityRequest;
using SharedPolicy = DotBoxD.Capabilities.CapabilityPolicy;

namespace DotBoxD.Kernels.Tests.Capabilities;

public sealed class CapabilityResourcePathsTests
{
    private static readonly string Root = OperatingSystem.IsWindows() ? @"C:\data\plugin" : "/data/plugin";

    public static TheoryData<string, string, bool> Cases()
    {
        var file = Path.Combine(Root, "a.txt");
        var nested = Path.Combine(Root, "nested", "b.txt");
        return new TheoryData<string, string, bool>
        {
            { "*", file, false },
            { Root + "/*", file, true },
            { Root + "/*", nested, true },
            { Path.Combine(Root, "*"), nested, true },
            { Root.Replace('\\', '/') + "/*", file, true },
            { Root + "/*", Root, false },
            { Root + "/*", Root + Path.DirectorySeparatorChar, false },
            { Root + "*", Root + "-sibling" + Path.DirectorySeparatorChar + "a.txt", false },
            { Root + "/*", Root + "-sibling" + Path.DirectorySeparatorChar + "a.txt", false },
            { file, file, true },
            { file.Replace('\\', '/'), file, true },
            { file, nested, false },
            { file + "/*", file, false },
            { Root + "/*", Path.Combine(Root, "..", "escape.txt"), false },
            { Root + "/../*", Path.Combine(Root, "a.txt"), false },
            { Root.ToUpperInvariant() + "/*", file, OperatingSystem.IsWindows() },
            { file.ToUpperInvariant(), file, OperatingSystem.IsWindows() }
        };
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void MatchesUsesExactFileOrDirectoryGrantsWithPlatformCaseRules(string resource, string path, bool expected)
        => Assert.Equal(expected, CapabilityResourcePaths.Matches(resource, path));

    [Fact]
    public void GrantDirectoryIsTheDirectoryOfADirectoryOrExactGrant()
    {
        Assert.True(CapabilityResourcePaths.TryGetGrantDirectory(Root + "/*", out var directory));
        Assert.Equal(CapabilityResourcePaths.Normalize(Root), directory);
        Assert.True(CapabilityResourcePaths.TryGetGrantDirectory(Path.Combine(Root, "a.txt"), out directory));
        Assert.Equal(CapabilityResourcePaths.Normalize(Root), directory);
        Assert.False(CapabilityResourcePaths.TryGetGrantDirectory("*", out _));
    }

    [Fact]
    public void AuthorizeFileRequiresARequestedActiveGrantWithMatchingAction()
    {
        var identity = new PluginIdentity("matcher", "1");
        var file = Path.Combine(Root, "a.txt");
        var policy = new SharedPolicy(identity, 1, [new Request("file.read")],
        [
            new Grant("file.read", "*", ["read"]),
            new Grant("file.read", Root + "/*", ["write"]),
            new Grant("file.read", Root + "/*", ["read"], DateTimeOffset.UtcNow.AddMinutes(-1))
        ]);
        var session = new CapabilitySession(identity, 1);

        Assert.False(CapabilityResourcePaths.AuthorizeFile(policy, session, "file.read", file, "read", DateTimeOffset.UtcNow).Allowed);
        Assert.True(CapabilityResourcePaths.AuthorizeFile(policy, session, "file.read", file, "write", DateTimeOffset.UtcNow).Allowed);
        Assert.False(CapabilityResourcePaths.AuthorizeFile(policy, session, "file.write", file, "write", DateTimeOffset.UtcNow).Allowed);
    }
}
