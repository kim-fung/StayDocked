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
    private readonly Application app;
    private readonly Settings settings = Settings.Load(Settings.DefaultPath);
    private readonly DockController dock;
    private readonly Forms.NotifyIcon tray = new();
    private readonly Shortcuts shortcuts;
    private readonly AutoDock autoDock;
    private PanelWindow? panel;
    private nint iconHandle, highlighted;

    internal TrayApp(Application app)
    {
        this.app = app;
        dock = new DockController(settings, message => Panel.Open(message, false));
        dock.HotKeyPressed += OnShortcut;
        dock.Changed += OnDockChanged;
        shortcuts = new Shortcuts(dock.Handle, settings);
        autoDock = new AutoDock(dock, settings);

        tray.MouseUp += OnTrayClick;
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
            if (panel is null)
            {
                panel = new PanelWindow(dock, settings, shortcuts, OpenWindow.List);
                panel.AlwaysDockChanged += autoDock.Refresh;
            }
            return panel;
        }
    }

    public void Dispose()
    {
        autoDock.Dispose();
        shortcuts.Dispose();
        dock.Changed -= OnDockChanged;
        dock.Dispose();
        tray.Visible = false;
        tray.Dispose();
        if (iconHandle != 0) Native.DestroyIcon(iconHandle);
    }

    private void OnShortcut(int id)
    {
        if (id == (int)ShortcutAction.Swap) dock.Swap();
        else dock.Toggle(Native.GetForegroundWindow());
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

    private void OnDockChanged()
    {
        UpdateIcon();
        if (dock.Target != 0 && dock.Target != highlighted) DockHighlight.Show(dock.Strip);
        highlighted = dock.Target;
    }

    private void UpdateIcon()
    {
        var size = Forms.SystemInformation.SmallIconSize.Width;
        using var bitmap = TrayIcon.Draw(size, dock.Target != 0);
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
    // The logo from design/logo.svg. Its strip lights up while a window is docked.
    internal static Bitmap Draw(int size, bool docked)
    {
        var bitmap = new Bitmap(size, size);
        using var g = Graphics.FromImage(bitmap);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        g.ScaleTransform(size / 64f, size / 64f);
        using var background = new LinearGradientBrush(new PointF(0, 0), new PointF(64, 64), Color.FromArgb(0x66, 0x55, 0xDF), Color.FromArgb(0x38, 0x24, 0x8F)) { WrapMode = WrapMode.TileFlipXY };
        using var tile = Rounded(0, 0, 64, 64, 14);
        g.FillPath(background, tile);
        using var strip = new SolidBrush(docked ? Color.FromArgb(0x8F, 0xE0, 0xFF) : Color.FromArgb(0x70, 0xFF, 0xFF, 0xFF));
        g.FillRectangle(strip, 12, 12, 8, 40);
        using var letter = new GraphicsPath();
        letter.AddLine(24, 52, 24, 12);
        letter.AddArc(12, 12, 40, 40, 270, 180);
        letter.CloseFigure();
        g.FillPath(Brushes.White, letter);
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
