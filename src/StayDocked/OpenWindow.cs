using System.Diagnostics;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using static StayDocked.Native;

namespace StayDocked;

internal sealed class OpenWindow(nint handle, string app, string title, ImageSource? icon)
{
    public nint Handle { get; } = handle;
    public string App { get; } = app;
    public string Title { get; } = title;
    public ImageSource? Icon { get; } = icon;
    public string Label => $"Dock {App}, {Title}";

    internal static OpenWindow From(nint window)
    {
        var path = ProcessPath(window);
        var title = WindowTitle(window);
        var name = title;
        // Store apps share one host process, so its description would be the same for all of them.
        if (path is not null && !path.EndsWith("ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase))
        {
            try { name = FileVersionInfo.GetVersionInfo(path).FileDescription?.Trim(); }
            catch (FileNotFoundException) { }
            if (string.IsNullOrEmpty(name)) name = Path.GetFileNameWithoutExtension(path);
        }
        return new OpenWindow(window, name!, title, FindIcon(window, path));
    }

    internal static IReadOnlyList<OpenWindow> List() => Handles().Select(From).ToList();

    internal static List<nint> Handles()
    {
        var found = new List<nint>();
        EnumWindows((window, _) => { if (CanOffer(window)) found.Add(window); return true; }, 0);
        return found;
    }

    internal static bool CanOffer(nint window)
    {
        if (!IsWindowVisible(window) || IsCloaked(window) || GetWindow(window, 4) != 0) return false;
        if (((long)GetWindowLongPtr(window, -20) & 0x80) != 0 || ((long)GetWindowLongPtr(window, -16) & WS_THICKFRAME) == 0) return false;
        GetWindowThreadProcessId(window, out var process);
        return process != GetCurrentProcessId() && WindowTitle(window).Length > 0;
    }

    private static ImageSource? FindIcon(nint window, string? path)
    {
        foreach (var size in new[] { 1, 2, 0 })
            if (SendMessageTimeout(window, 0x7F, size, 0, 2, 50, out var icon) != 0 && icon != 0) return ToImage(icon);
        var shared = GetClassLongPtr(window, -14);
        if (shared != 0) return ToImage(shared);
        if (path is null) return null;
        try
        {
            using var icon = System.Drawing.Icon.ExtractAssociatedIcon(path);
            return icon is null ? null : ToImage(icon.Handle);
        }
        catch (Exception e) when (e is IOException or ArgumentException) { return null; }
    }

    private static ImageSource? ToImage(nint icon)
    {
        try
        {
            var image = Imaging.CreateBitmapSourceFromHIcon(icon, System.Windows.Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            image.Freeze();
            return image;
        }
        catch (System.Runtime.InteropServices.COMException) { return null; }
    }
}
