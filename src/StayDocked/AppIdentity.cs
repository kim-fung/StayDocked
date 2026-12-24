using System.Runtime.InteropServices;

namespace StayDocked;

/// <summary>Gives each app a name that stays the same after it restarts or updates.</summary>
internal static class AppIdentity
{
    [StructLayout(LayoutKind.Sequential)]
    private struct PropertyKey
    {
        public Guid Format;
        public uint Id;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PropVariant
    {
        public ushort Type, Reserved1, Reserved2, Reserved3;
        public nint Value, Extra;
    }

    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPropertyStore
    {
        void GetCount(out uint count);
        void GetAt(uint index, out PropertyKey key);
        [PreserveSig] int GetValue(ref PropertyKey key, out PropVariant value);
    }

    [DllImport("shell32.dll")] private static extern int SHGetPropertyStoreForWindow(nint window, ref Guid id, out IPropertyStore? store);
    [DllImport("ole32.dll")] private static extern int PropVariantClear(ref PropVariant value);

    internal static string? KeyOf(nint window)
    {
        // Store apps and web apps share an exe but have their own ID.
        if (WindowId(window) is { Length: > 0 } id) return id;
        var path = Native.ProcessPath(window);
        if (path is null || path.EndsWith("ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase)) return null;
        // The folder often includes a version number, so only the file name is safe to remember.
        return Path.GetFileName(path).ToLowerInvariant();
    }

    private static string? WindowId(nint window)
    {
        var interfaceId = typeof(IPropertyStore).GUID;
        if (SHGetPropertyStoreForWindow(window, ref interfaceId, out var store) != 0 || store is null) return null;
        try
        {
            var key = new PropertyKey { Format = new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), Id = 5 };
            if (store.GetValue(ref key, out var value) != 0) return null;
            var id = value.Type == 31 ? Marshal.PtrToStringUni(value.Value) : null;
            PropVariantClear(ref value);
            return id;
        }
        finally { Marshal.ReleaseComObject(store); }
    }
}
