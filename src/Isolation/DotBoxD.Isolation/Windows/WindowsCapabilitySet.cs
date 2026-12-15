using System.ComponentModel;
using System.Runtime.InteropServices;

namespace DotBoxD.Isolation;

/// <summary>Native SID_AND_ATTRIBUTES array for the capabilities granted to a worker token.</summary>
internal sealed class WindowsCapabilitySet : IDisposable
{
    private readonly List<IntPtr> _sids = [];
    private IntPtr _array;

    private WindowsCapabilitySet()
    {
    }

    public IntPtr Pointer => _array;

    public int Count => _sids.Count;

    public static WindowsCapabilitySet Create(IReadOnlyList<string> capabilityNames)
    {
        var set = new WindowsCapabilitySet();
        try
        {
            foreach (var name in capabilityNames)
            {
                set.AddNamed(name);
            }

            set.BuildArray();
            return set;
        }
        catch
        {
            set.Dispose();
            throw;
        }
    }

    public void Dispose()
    {
        if (_array != IntPtr.Zero)
        {
            Marshal.FreeHGlobal(_array);
            _array = IntPtr.Zero;
        }

        foreach (var sid in _sids)
        {
            WindowsNative.LocalFree(sid);
        }

        _sids.Clear();
    }

    private void AddNamed(string name)
    {
        if (!WindowsNative.DeriveCapabilitySidsFromName(
                name, out var groupSids, out var groupCount, out var sids, out var sidCount))
        {
            var error = Marshal.GetLastWin32Error();
            throw new Win32Exception(error, $"Unable to derive the '{name}' capability SID (Win32 error {error}).");
        }

        try
        {
            for (var index = 0; index < groupCount; index++)
            {
                WindowsNative.LocalFree(Marshal.ReadIntPtr(groupSids, index * IntPtr.Size));
            }

            for (var index = 0; index < sidCount; index++)
            {
                var sid = Marshal.ReadIntPtr(sids, index * IntPtr.Size);
                if (index == 0)
                {
                    _sids.Add(sid);
                }
                else
                {
                    WindowsNative.LocalFree(sid);
                }
            }

            if (sidCount == 0)
            {
                throw new Win32Exception($"The '{name}' capability has no SID.");
            }
        }
        finally
        {
            WindowsNative.LocalFree(groupSids);
            WindowsNative.LocalFree(sids);
        }
    }

    private void BuildArray()
    {
        if (_sids.Count == 0)
        {
            return;
        }

        var entrySize = Marshal.SizeOf<WindowsNative.SidAndAttributes>();
        _array = Marshal.AllocHGlobal(entrySize * _sids.Count);
        for (var index = 0; index < _sids.Count; index++)
        {
            Marshal.StructureToPtr(
                new WindowsNative.SidAndAttributes { sid = _sids[index], attributes = WindowsNative.SeGroupEnabled },
                _array + (index * entrySize),
                false);
        }
    }
}
