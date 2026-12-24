using System.Runtime.InteropServices;

namespace StayDocked;

internal sealed class Display(string id, Rect bounds, double scale, bool isMain)
{
    public string Id { get; } = id;
    public Rect Bounds { get; } = bounds;
    public double Scale { get; } = scale;
    public bool IsMain { get; } = isMain;
}

internal static class Displays
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MonitorInfoEx
    {
        public int Size;
        public Rect Monitor, Work;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Device;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DisplayDevice
    {
        public int Size;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Description;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Id;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Key;
    }

    private delegate bool MonitorProc(nint monitor, nint dc, ref Rect bounds, nint param);

    [DllImport("user32.dll")] private static extern bool EnumDisplayMonitors(nint dc, nint clip, MonitorProc proc, nint param);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetMonitorInfoW")] private static extern bool GetMonitorInfoEx(nint monitor, ref MonitorInfoEx info);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool EnumDisplayDevices(string device, uint index, ref DisplayDevice result, uint flags);
    [DllImport("shcore.dll")] private static extern int GetDpiForMonitor(nint monitor, int type, out uint x, out uint y);

    /// <summary>Connected screens, ordered from left to right.</summary>
    internal static IReadOnlyList<Display> List()
    {
        var found = new List<Display>();
        EnumDisplayMonitors(0, 0, (nint monitor, nint _, ref Rect _, nint _) =>
        {
            var info = new MonitorInfoEx { Size = Marshal.SizeOf<MonitorInfoEx>() };
            if (!GetMonitorInfoEx(monitor, ref info)) return true;
            // Names like \\.\DISPLAY2 can move to another screen, so prefer the ID of the screen itself.
            var device = new DisplayDevice { Size = Marshal.SizeOf<DisplayDevice>() };
            var id = EnumDisplayDevices(info.Device, 0, ref device, 1) && !string.IsNullOrEmpty(device.Id) ? device.Id : info.Device;
            var scale = GetDpiForMonitor(monitor, 0, out var dpi, out _) == 0 ? dpi / 96.0 : 1;
            found.Add(new Display(id, info.Monitor, scale, (info.Flags & 1) != 0));
            return true;
        }, 0);
        return found.OrderBy(d => d.Bounds.Left).ThenBy(d => d.Bounds.Top).ToList();
    }

    /// <summary>The wanted screen if it is connected, otherwise the one showing most of the window.</summary>
    internal static Display? Choose(IReadOnlyList<Display> displays, string wanted, Rect window) =>
        displays.FirstOrDefault(d => d.Id == wanted) ??
        displays.OrderByDescending(d => Overlap(d.Bounds, window)).ThenByDescending(d => d.IsMain).FirstOrDefault();

    internal static Rect Strip(Rect screen, DockSide side, int width) =>
        side == DockSide.Right ? screen with { Left = screen.Right - width } : screen with { Right = screen.Left + width };

    private static long Overlap(Rect a, Rect b) =>
        (long)Math.Max(0, Math.Min(a.Right, b.Right) - Math.Max(a.Left, b.Left)) * Math.Max(0, Math.Min(a.Bottom, b.Bottom) - Math.Max(a.Top, b.Top));
}
