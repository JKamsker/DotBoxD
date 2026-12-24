using DotBoxD.Isolation;

namespace DotBoxD.Kernels.Tests.Isolation;

/// <summary>The platform-neutral decisions and accounting behind <see cref="IsolationProfile.MaxScratchBytes"/>.</summary>
public sealed class ScratchLimitTests
{
    private const string PackageSid = "S-1-15-2-1111-2222-3333-4444-5555-6666-7777";
    private const int FullControl = 0x001F01FF;
    private const int GenericAll = 0x10000000;

    [Fact]
    public void CapSelectsTheMode()
    {
        Assert.Equal(ScratchMode.Default, ScratchLimit.Mode(null));
        Assert.Equal(ScratchMode.ReadOnly, ScratchLimit.Mode(0));
        Assert.Equal(ScratchMode.Capped, ScratchLimit.Mode(1));
        Assert.Throws<ArgumentOutOfRangeException>(() => ScratchLimit.Mode(-1));
    }

    [Theory]
    [InlineData(null, 4096, 16L * 1024 * 1024)]
    [InlineData(65536L, 4096, 65536L)]
    [InlineData(65537L, 4096, 65536L)]
    [InlineData(65535L, 4096, 61440L)]
    [InlineData(20000L, 16384, 16384L)]
    public void LinuxTmpfsIsRoundedDownToWholePages(long? cap, int pageSize, long expected)
        => Assert.Equal(expected, ScratchLimit.LinuxTmpfsBytes(cap, pageSize));

    [Theory]
    [InlineData(0L)]
    [InlineData(1L)]
    [InlineData(4095L)]
    public void LinuxTmpfsIsReadOnlyWhenNoWholePageFits(long cap)
        => Assert.Null(ScratchLimit.LinuxTmpfsBytes(cap, 4096));

    [Fact]
    public void LinuxTmpfsArgumentsNeverPassZeroWhichTmpfsReadsAsUnbounded()
    {
        Assert.Equal(["--size", "16777216", "--tmpfs", "/tmp"], LinuxWorkerCommand.ScratchArguments(null, 4096));
        Assert.Equal(["--size", "1048576", "--tmpfs", "/tmp"], LinuxWorkerCommand.ScratchArguments(1024 * 1024, 4096));
        Assert.Equal(["--tmpfs", "/tmp", "--remount-ro", "/tmp"], LinuxWorkerCommand.ScratchArguments(0, 4096));
        Assert.Equal(["--tmpfs", "/tmp", "--remount-ro", "/tmp"], LinuxWorkerCommand.ScratchArguments(100, 4096));
        Assert.Throws<ArgumentOutOfRangeException>(() => LinuxWorkerCommand.ScratchArguments(-1, 4096));
    }

    [Fact]
    public void ZeroCapCutsPackageAndCapabilityGrantsToReadAndExecute()
    {
        const int readAndExecute = 0x001200A9;
        Assert.Equal(readAndExecute, WindowsScratchAccess.Allowed);
        foreach (var sid in new[] { PackageSid, "S-1-15-2-1", "S-1-15-2-2", "S-1-15-3-1024-1" })
        {
            Assert.True(WindowsScratchAccess.IsWorkerSid(sid));
            Assert.Equal(readAndExecute, WindowsScratchAccess.RestrictAllow(sid, FullControl));
            Assert.Equal(readAndExecute, WindowsScratchAccess.RestrictAllow(sid, GenericAll));
            Assert.Equal(0, WindowsScratchAccess.RestrictAllow(sid, 0x00000002 | 0x00010000)); // write data, delete
            Assert.False(WindowsScratchAccess.IsWithin(sid, FullControl));
            Assert.False(WindowsScratchAccess.IsWithin(sid, GenericAll));
            Assert.True(WindowsScratchAccess.IsWithin(sid, readAndExecute));
        }

        // The host's own user, SYSTEM and Administrators keep what they had, so the host can still delete the profile.
        foreach (var sid in new[] { "S-1-5-21-1-2-3-1001", "S-1-5-18", "S-1-5-32-544", "S-1-3-0" })
        {
            Assert.False(WindowsScratchAccess.IsWorkerSid(sid));
            Assert.Equal(FullControl, WindowsScratchAccess.RestrictAllow(sid, FullControl));
            Assert.True(WindowsScratchAccess.IsWithin(sid, FullControl));
        }
    }
}
