using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace StayDocked;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        using var single = new Mutex(true, @"Local\StayDocked", out var first);
        if (!first) return;
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        using var tray = new TrayApp(app);
        app.Run();
    }
}

internal static class StartupEntry
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    internal static bool Enabled
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue("StayDocked") is not null;
        }
        set
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey);
            if (value) key.SetValue("StayDocked", $"\"{Forms.Application.ExecutablePath}\"");
            else key.DeleteValue("StayDocked", false);
        }
    }
}

internal sealed class TrayApp : IDisposable
{
    private static readonly (string Name, uint Modifiers)[] Shortcuts = [("Ctrl+Alt+D", 0x3), ("Ctrl+Shift+Alt+D", 0x7)];

    private readonly Application app;
    private readonly Settings settings = Settings.Load(Settings.DefaultPath);
    private readonly DockController dock;
    private readonly Forms.NotifyIcon tray = new();
    private readonly string? shortcut;
    private PanelWindow? panel;
    private nint iconHandle, highlighted;

    internal TrayApp(Application app)
    {
        this.app = app;
        dock = new DockController(settings, message => Panel.Open(message, false));
        dock.HotKeyPressed += _ => dock.Toggle(Native.GetForegroundWindow());
        dock.Changed += OnDockChanged;
        foreach (var (name, modifiers) in Shortcuts)
        {
            if (!Native.RegisterHotKey(dock.Handle, 1, modifiers | 0x4000, 0x44)) continue;
            shortcut = name;
            break;
        }

        tray.MouseUp += OnTrayClick;
        SystemEvents.UserPreferenceChanged += OnPreferenceChanged;
        UpdateIcon();
        tray.Visible = true;
        if (settings.IsFirstRun)
        {
            settings.Save();
            app.Dispatcher.BeginInvoke(() => Panel.Open(null, false));
        }
    }

    private PanelWindow Panel
    {
        get
        {
            // The backdrop can come and go, for example when a Remote Desktop session starts.
            if (panel is not null && !panel.IsVisible && panel.UsesBackdrop != Theme.HasBackdrop)
            {
                panel.Close();
                panel = null;
            }
            return panel ??= new PanelWindow(dock, settings, shortcut, OpenWindow.List);
        }
    }

    public void Dispose()
    {
        SystemEvents.UserPreferenceChanged -= OnPreferenceChanged;
        Native.UnregisterHotKey(dock.Handle, 1);
        dock.Changed -= OnDockChanged;
        dock.Dispose();
        tray.Visible = false;
        tray.Dispose();
        if (iconHandle != 0) Native.DestroyIcon(iconHandle);
    }

    private void OnTrayClick(object? sender, Forms.MouseEventArgs e)
    {
        if (e.Button == Forms.MouseButtons.Right) ShowMenu();
        if (e.Button != Forms.MouseButtons.Left) return;
        // Clicking the icon first takes focus from the panel, which has just closed it.
        if (panel is not null && (panel.IsVisible || DateTime.UtcNow - panel.HiddenAt < TimeSpan.FromMilliseconds(400))) panel.HidePanel();
        else Panel.Open();
    }

    private void ShowMenu()
    {
        var menu = TrayMenu.Create(Theme.AppsDark, dock.Target != 0, () => Panel.Open(), () => dock.Undock(), app.Shutdown);
        menu.Placement = PlacementMode.MousePoint;
        menu.IsOpen = true;
        // Without focus the menu would stay open when the user clicks elsewhere.
        if (PresentationSource.FromVisual(menu) is HwndSource source) Native.SetForegroundWindow(source.Handle);
    }

    private void OnPreferenceChanged(object sender, UserPreferenceChangedEventArgs e) => app.Dispatcher.BeginInvoke(UpdateIcon);

    private void OnDockChanged()
    {
        UpdateIcon();
        if (dock.Target != 0 && dock.Target != highlighted) DockHighlight.Show(dock.Strip);
        highlighted = dock.Target;
    }

    private void UpdateIcon()
    {
        var size = Forms.SystemInformation.SmallIconSize.Width;
        using var bitmap = TrayIcon.Draw(size, Theme.TaskbarDark, dock.Target != 0, settings.Side == DockSide.Left);
        var old = iconHandle;
        iconHandle = bitmap.GetHicon();
        tray.Icon = Icon.FromHandle(iconHandle);
        tray.Text = dock.Target != 0 ? "StayDocked: a window is docked" : "StayDocked";
        if (old != 0) Native.DestroyIcon(old);
    }
}

internal static class TrayMenu
{
    internal static ContextMenu Create(bool dark, bool canPutBack, Action open, Action putBack, Action quit)
    {
        var resources = new ResourceDictionary { Source = new Uri("/StayDocked;component/Styles.xaml", UriKind.Relative) };
        Theme.Apply(resources, dark, false);
        var menu = new ContextMenu { Resources = resources, Style = (Style)resources["TrayMenu"] };
        Add("Open StayDocked", "M4,3 H12 A2,2 0 0 1 14,5 V11 A2,2 0 0 1 12,13 H4 A2,2 0 0 1 2,11 V5 A2,2 0 0 1 4,3 Z M10,3 V13", true, open);
        Add("Put window back", "M6,2 L2.5,5.5 L6,9 M3,5.5 H9.5 A4,4 0 0 1 9.5,13.5 H7", canPutBack, putBack);
        Add("Quit", "M8,2 V7 M4.6,4.2 A5,5 0 1 0 11.4,4.2", true, quit);
        return menu;

        void Add(string text, string icon, bool enabled, Action action)
        {
            var item = new MenuItem { Header = text, Tag = System.Windows.Media.Geometry.Parse(icon), IsEnabled = enabled, Style = (Style)resources["TrayItem"] };
            item.Click += (_, _) => action();
            menu.Items.Add(item);
        }
    }
}

internal static class TrayIcon
{
    internal static Bitmap Draw(int size, bool dark, bool docked, bool left)
    {
        var bitmap = new Bitmap(size, size);
        using var g = Graphics.FromImage(bitmap);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.ScaleTransform(size / 16f, size / 16f);
        using var pen = new Pen(dark ? Color.White : Color.FromArgb(27, 27, 27), 1.25f);
        using var frame = Rounded(1.5f, 2.5f, 13, 11, 2.2f);
        g.DrawPath(pen, frame);
        if (docked)
        {
            var accent = Theme.Accent(dark);
            using var fill = new SolidBrush(Color.FromArgb(accent.R, accent.G, accent.B));
            using var strip = Rounded(left ? 3.5f : 9.5f, 4.5f, 3, 7, 0.8f);
            g.FillPath(fill, strip);
        }
        else g.DrawLine(pen, left ? 6 : 10, 2.5f, left ? 6 : 10, 13.5f);
        return bitmap;
    }

    private static GraphicsPath Rounded(float x, float y, float width, float height, float radius)
    {
        var path = new GraphicsPath();
        var d = radius * 2;
        path.AddArc(x, y, d, d, 180, 90);
        path.AddArc(x + width - d, y, d, d, 270, 90);
        path.AddArc(x + width - d, y + height - d, d, d, 0, 90);
        path.AddArc(x, y + height - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
}
