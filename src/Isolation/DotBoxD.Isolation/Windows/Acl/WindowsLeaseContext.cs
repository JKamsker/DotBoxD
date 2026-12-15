using System.Runtime.Versioning;

namespace DotBoxD.Isolation;

/// <summary>Per-launch state shared by the ACL lease and its crash journal.</summary>
[SupportedOSPlatform("windows")]
internal sealed record WindowsLeaseContext(
    WindowsAppContainerOptions Options,
    string StateDirectory,
    string ProfileName,
    WindowsProtectedPaths ProtectedPaths,
    WindowsLeaseJournal Journal);
