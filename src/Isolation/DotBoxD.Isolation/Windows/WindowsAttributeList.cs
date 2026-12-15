using System.ComponentModel;
using System.Runtime.InteropServices;

namespace DotBoxD.Isolation;

internal sealed class WindowsAttributeList : IDisposable
{
    private const int AttributeCount = 3;
    private readonly List<IntPtr> _values = [];
    private IntPtr _list;

    public WindowsAttributeList()
    {
        var size = IntPtr.Zero;
        WindowsNative.InitializeProcThreadAttributeList(IntPtr.Zero, AttributeCount, 0, ref size);
        if (size == IntPtr.Zero)
        {
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Unable to size the worker process attribute list.");
        }

        _list = Marshal.AllocHGlobal(size);
        if (!WindowsNative.InitializeProcThreadAttributeList(_list, AttributeCount, 0, ref size))
        {
            var error = Marshal.GetLastWin32Error();
            Marshal.FreeHGlobal(_list);
            throw new Win32Exception(error, "Unable to initialize the worker process attribute list.");
        }
    }

    public IntPtr Pointer => _list;

    public void AddJob(WindowsJobObject job)
    {
        var value = Marshal.AllocHGlobal(IntPtr.Size);
        Marshal.WriteIntPtr(value, job.Handle);
        Add(WindowsNative.ProcThreadAttributeJobList, value, IntPtr.Size);
    }

    public void AddSecurityCapabilities(IntPtr sid)
    {
        var value = Marshal.AllocHGlobal(Marshal.SizeOf<WindowsNative.SecurityCapabilities>());
        Marshal.StructureToPtr(new WindowsNative.SecurityCapabilities { appContainerSid = sid }, value, false);
        Add(WindowsNative.ProcThreadAttributeSecurityCapabilities, value, Marshal.SizeOf<WindowsNative.SecurityCapabilities>());
    }

    public void AddHandleList(IReadOnlyList<IntPtr> handles)
    {
        var value = Marshal.AllocHGlobal(IntPtr.Size * handles.Count);
        for (var index = 0; index < handles.Count; index++)
        {
            Marshal.WriteIntPtr(value, index * IntPtr.Size, handles[index]);
        }

        Add(WindowsNative.ProcThreadAttributeHandleList, value, IntPtr.Size * handles.Count);
    }

    public void Dispose()
    {
        if (_list == IntPtr.Zero)
        {
            return;
        }

        WindowsNative.DeleteProcThreadAttributeList(_list);
        Marshal.FreeHGlobal(_list);
        _list = IntPtr.Zero;
        foreach (var value in _values)
        {
            Marshal.FreeHGlobal(value);
        }

        _values.Clear();
    }

    private void Add(IntPtr attribute, IntPtr value, int size)
    {
        if (!WindowsNative.UpdateProcThreadAttribute(_list, 0, attribute, value, size, IntPtr.Zero, IntPtr.Zero))
        {
            var error = Marshal.GetLastWin32Error();
            Marshal.FreeHGlobal(value);
            throw new Win32Exception(error, $"Unable to configure the worker process attribute list (Win32 error {error}, value size {size}).");
        }

        _values.Add(value);
    }
}
