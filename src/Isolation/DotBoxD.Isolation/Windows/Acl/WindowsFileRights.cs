namespace DotBoxD.Isolation;

/// <summary>File access masks and generic-right mapping. Plain arithmetic, so it is testable on any OS.</summary>
internal static class WindowsFileRights
{
    internal const int ReadAndExecute = 0x001200A9;
    internal const int Modify = 0x001301BF;
    private const int GenericRead = unchecked((int)0x80000000);
    private const int GenericWrite = 0x40000000;
    private const int GenericExecute = 0x20000000;
    private const int GenericAll = 0x10000000;

    /// <summary>Replaces generic rights with the file rights they stand for (FILE_GENERIC_*).</summary>
    public static int MapGeneric(int mask)
    {
        if ((mask & GenericAll) != 0)
            mask |= 0x001F01FF;
        if ((mask & GenericRead) != 0)
            mask |= 0x00120089;
        if ((mask & GenericWrite) != 0)
            mask |= 0x00120116;
        if ((mask & GenericExecute) != 0)
            mask |= 0x001200A0;
        return mask & ~(GenericAll | GenericRead | GenericWrite | GenericExecute);
    }
}
