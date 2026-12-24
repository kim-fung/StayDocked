using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using StayDocked;
using Button = System.Windows.Controls.Button;

/// <summary>Drives the real panel with a test window and saves pictures of each state.</summary>
internal static class PanelChecks
{
    internal static void Run(string folder, nint window, Settings settings, Action<int> wait, Action<string, bool> check)
    {
        Directory.CreateDirectory(folder);
        string? notice = null;
        var connected = Displays.List();
        using var dock = new DockController(settings, m => notice = m, () => connected);
        using var shortcuts = new Shortcuts(dock.Handle, settings);
        var choices = new List<OpenWindow>
        {
            OpenWindow.From(window),
            new(0, "A very long application name that cannot possibly fit", "An even longer window title that has to be shortened with dots", null)
        };
        var panel = new PanelWindow(dock, settings, shortcuts, () => choices);
        try
        {
            check("window list includes the test window", OpenWindow.List().Any(w => w.Handle == window));
            panel.Open(null, false); wait(500);
            check("panel opens with the window list", Shown(panel, "Picker") && !Shown(panel, "Docked"));
            Save(panel, folder, "empty");
            Capture(panel, Path.Combine(folder, "real-empty.png"));

            Click(Find<Button>(panel).First(b => b.DataContext is OpenWindow w && w.Handle == window)); wait(900);
            check("clicking a window docks it", dock.Target == window && Shown(panel, "Docked"));
            check("panel stays open after docking", panel.IsVisible);
            Save(panel, folder, "docked");
            Capture(panel, Path.Combine(folder, "real-docked.png"));

            var always = (System.Windows.Controls.CheckBox)panel.FindName("AlwaysSwitch");
            always.IsChecked = true; always.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            check("Always dock remembers the app", settings.AlwaysDock == AppIdentity.KeyOf(window));
            always.IsChecked = false; always.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            check("and can be turned off", settings.AlwaysDock is null);

            check("the screen row is hidden with one screen", connected.Count > 1 || !Shown(panel, "ScreenRow"));
            var one = connected;
            var main = one.First(d => d.IsMain);
            connected = [main, new Display("second", new StayDocked.Rect(main.Bounds.Right, 0, main.Bounds.Right + 1920, 1080), 1, false)];
            panel.Open(null, false); wait(300);
            check("the screen row appears with two screens", Shown(panel, "ScreenRow") && ((System.Windows.Controls.Panel)panel.FindName("Screens")).Children.Count == 2);
            Save(panel, folder, "two-screens");
            connected = one;

            Click((Button)panel.FindName("SwapKeys")); wait(200);
            check("choosing a shortcut lets go of the old ones", shortcuts[ShortcutAction.Dock] is null && shortcuts[ShortcutAction.Swap] is null);
            var other = (System.Windows.Controls.Panel)((Button)panel.FindName("DockKeys")).Content;
            check("the other shortcut stays visible meanwhile", other.Children.Count > 1);
            Save(panel, folder, "choose-keys");
            Click((Button)panel.FindName("SwapKeys")); wait(200);
            check("cancelling brings them back", shortcuts[ShortcutAction.Dock] is not null || shortcuts[ShortcutAction.Swap] is not null);

            Click((Button)panel.FindName("LeftSide")); wait(900);
            check("clicking the left side moves it", settings.Side == DockSide.Left && dock.Strip.Left == 0);
            Click((Button)panel.FindName("RightSide")); wait(900);
            check("clicking the right side moves it back", settings.Side == DockSide.Right && dock.Strip.Left > 0);
            Click((Button)panel.FindName("PutBack")); wait(900);
            check("Put back undocks and shows the list", dock.Target == 0 && Shown(panel, "Picker"));

            panel.Open("That window can't be resized, so it can't be docked.", false); wait(300);
            check("problems are shown in the panel", Shown(panel, "Message"));
            Save(panel, folder, "message");
            choices = []; panel.Open(null, false); wait(300);
            Save(panel, folder, "nothing-open");

            foreach (var dark in new[] { false, true })
            {
                var menu = TrayMenu.Create(dark, true, () => { }, () => { }, () => { });
                menu.Placement = PlacementMode.Center;
                menu.PlacementTarget = panel;
                menu.IsOpen = true; wait(300);
                check($"{(dark ? "dark" : "light")} menu has three items", menu.Items.Count == 3);
                Render(menu, Path.Combine(folder, $"menu-{(dark ? "dark" : "light")}.png"));
                menu.IsOpen = false; wait(100);
            }
            foreach (var on in new[] { false, true })
                using (var icon = TrayIcon.Draw(64, on))
                    icon.Save(Path.Combine(folder, $"icon-{(on ? "docked" : "empty")}.png"));
            check("no unexpected problems were reported", notice is null);
        }
        finally
        {
            if (dock.Target != 0) dock.Undock();
            panel.Close();
        }
    }

    private static bool Shown(PanelWindow panel, string name) => ((UIElement)panel.FindName(name)).Visibility == Visibility.Visible;

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private static IEnumerable<T> Find<T>(DependencyObject root) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T match) yield return match;
            foreach (var inner in Find<T>(child)) yield return inner;
        }
    }

    private static void Save(PanelWindow panel, string folder, string name)
    {
        foreach (var dark in new[] { false, true })
        {
            panel.ApplyTheme(dark);
            panel.Resources["Bg"] = panel.Resources["Solid"];
            panel.UpdateLayout();
            Render(panel, Path.Combine(folder, $"{name}-{(dark ? "dark" : "light")}.png"));
        }
        panel.ApplyTheme(Theme.AppsDark);
    }

    private static void Render(FrameworkElement element, string path)
    {
        var image = new RenderTargetBitmap((int)(element.ActualWidth * 2), (int)(element.ActualHeight * 2), 192, 192, PixelFormats.Pbgra32);
        image.Render(element);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image));
        using var file = File.Create(path);
        encoder.Save(file);
    }

    private static void Capture(PanelWindow panel, string path)
    {
        Native.GetWindowRect(new System.Windows.Interop.WindowInteropHelper(panel).Handle, out var r);
        using var bitmap = new System.Drawing.Bitmap(r.Width, r.Height);
        try
        {
            using (var g = System.Drawing.Graphics.FromImage(bitmap)) g.CopyFromScreen(r.Left, r.Top, 0, 0, bitmap.Size);
            bitmap.Save(path);
        }
        catch (System.ComponentModel.Win32Exception) { Console.WriteLine("  (no screenshot: the screen is locked or disconnected)"); }
    }
}
