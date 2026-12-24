using System.Diagnostics;
using System.Windows.Input;
using StayDocked;
using Shortcut = StayDocked.Shortcut;
using static StayDocked.Native;

/// <summary>Remembering apps and widths, swapping, shortcuts and choosing between screens.</summary>
internal static class FeatureChecks
{
    internal static void Logic(Action<string, bool> check)
    {
        var left = new Display("left", new Rect(-1920, 0, 0, 1080), 1, false);
        var main = new Display("main", new Rect(0, 0, 2560, 1440), 1.5, true);
        Display[] both = [left, main];
        check("a window uses the screen it is mostly on", Displays.Choose(both, "", new Rect(-900, 100, 300, 800)) == left);
        check("a chosen screen wins", Displays.Choose(both, "main", new Rect(-900, 100, -100, 800)) == main);
        check("an unplugged screen falls back to a connected one", Displays.Choose([main], "left", new Rect(-900, 100, -100, 800)) == main);
        check("no screens is handled", Displays.Choose([], "left", default) is null);
        check("the strip sits on the outer edge of a second screen",
            Displays.Strip(left.Bounds, DockSide.Left, 400) == new Rect(-1920, 0, -1520, 1080) && Displays.Strip(left.Bounds, DockSide.Right, 400) == new Rect(-400, 0, 0, 1080));

        const ModifierKeys two = ModifierKeys.Control | ModifierKeys.Alt;
        check("everyday shortcuts can't be taken over", !new Shortcut(ModifierKeys.Control, Key.C).IsAllowed && !new Shortcut(ModifierKeys.Alt, Key.F4).IsAllowed && !new Shortcut(ModifierKeys.None, Key.D).IsAllowed);
        check("sensible shortcuts are allowed", new Shortcut(two, Key.K).IsAllowed && new Shortcut(two, Key.D7).IsAllowed && new Shortcut(ModifierKeys.Control, Key.F8).IsAllowed);
        check("shortcut keys read clearly", string.Join("+", new Shortcut(two | ModifierKeys.Shift, Key.D7).Keys) == "Ctrl+Shift+Alt+7");

        var path = Path.Combine(Path.GetTempPath(), $"staydocked-{Guid.NewGuid():N}.txt");
        try
        {
            File.WriteAllLines(path, ["Side=Left", "Width=667"]);
            var old = Settings.Load(path);
            check("settings from the last version still work", old.Side == DockSide.Left && old.Width == 667 && old.AlwaysDock is null);
            old.AlwaysDock = "chat.exe";
            old.SwapShortcut = new Shortcut(two, Key.K);
            old.Recent.Add("chat.exe");
            old.Recent.Add("A.Store!App=1");
            old.App("chat.exe").Width = 350;
            old.App("chat.exe").Display = @"\\?\DISPLAY#ABC&1=2";
            old.Save();
            var now = Settings.Load(path);
            check("everything new is remembered", now.AlwaysDock == "chat.exe" && now.SwapShortcut == old.SwapShortcut && now.DockShortcut is null && now.Recent.SequenceEqual(old.Recent)
                && now.App("CHAT.EXE").Width == 350 && now.App("chat.exe").Display == @"\\?\DISPLAY#ABC&1=2" && now.App("new.exe").Width is null);
        }
        finally { File.Delete(path); }
    }

    /// <summary>Needs no other test windows open, because they all count as the same app.</summary>
    internal static void Live(string path, Func<string, nint> open, Action<int> wait, Action<string, bool> check)
    {
        File.Delete(path);
        var settings = Settings.Load(path);
        var notices = new List<string>();
        var real = Displays.List().First(d => d.IsMain);
        check("the main screen is found", real.Id.Length > 0 && real.Bounds.Width > 0 && real.Scale >= 1);
        IReadOnlyList<Display> connected = [real];
        using var dock = new DockController(settings, notices.Add, () => connected);
        void Close(nint w) { PostMessage(w, 0x10, 0, 0); wait(900); }

        dock.Swap();
        check("swapping too early explains itself", notices.Count == 1 && dock.Target == 0);

        var a = open("plain");
        var b = open("plain");
        var key = AppIdentity.KeyOf(a);
        check("the app is recognised", key == "staydocked.checks.exe");
        settings.App(key!).Width = 500;
        dock.Dock(a); wait(600);
        check("the app's own width is used", Math.Abs(dock.Strip.Width - (int)(500 * real.Scale)) <= 2 && VisibleBounds(a).IsNear(dock.Strip));
        dock.Dock(b); wait(900);
        dock.Swap(); wait(900);
        check("swap brings back the last window", dock.Target == a && VisibleBounds(a).IsNear(dock.Strip));
        dock.Swap(); wait(900);
        check("swapping again returns to the other", dock.Target == b && VisibleBounds(b).IsNear(dock.Strip));
        dock.Undock(); wait(500);
        dock.Swap(); wait(900);
        check("with nothing docked, swap docks the last window", dock.Target == b);

        // The same real screen under another name stands in for unplugging and reconnecting one.
        dock.SetDisplay("second"); wait(800);
        check("a missing screen falls back to a connected one", dock.DisplayId == real.Id && VisibleBounds(b).IsNear(dock.Strip));
        connected = [new Display("second", real.Bounds, real.Scale, true)];
        SendMessage(dock.Handle, 0x007E, 0, 0); wait(1500);
        check("the window returns to its screen when it is back (simulated)", dock.DisplayId == "second" && VisibleBounds(b).IsNear(dock.Strip));
        ShowWindow(b, 6); wait(400);
        dock.SetDisplay("other");
        check("a screen can be chosen while minimized", dock.DisplayId == "other");
        connected = [real];
        ShowWindow(b, SW_RESTORE); wait(1000);
        dock.Undock(); wait(500);
        Close(a); Close(b);
        notices.Clear();
        dock.Swap();
        check("swapping to a closed app explains itself", notices.Count == 1 && dock.Target == 0);

        settings.AlwaysDock = key;
        using (var auto = new AutoDock(dock, settings))
        {
            var c = open("plain"); wait(1500);
            check("the chosen app docks when it opens", dock.Target == c && VisibleBounds(c).IsNear(dock.Strip));
            dock.Undock(); wait(500);
            ShowWindow(c, 6); wait(400); ShowWindow(c, SW_RESTORE); wait(1500);
            check("a window the user put back is left alone", dock.Target == 0);
            Close(c);
            var d = open("plain"); wait(1500);
            check("it docks again the next time it opens", dock.Target == d);
            settings.AlwaysDock = null;
            auto.Refresh();
            Close(d);
            var e = open("plain"); wait(1500);
            check("turning it off stops that", dock.Target == 0);
            settings.AlwaysDock = key;
            auto.Refresh(); wait(1200);
            check("an app that is already open is docked at start", dock.Target == e);
            Close(e);
        }

        using var shortcuts = new Shortcuts(dock.Handle, settings);
        shortcuts.Pause();
        var fresh = new Shortcut(ModifierKeys.Control | ModifierKeys.Shift | ModifierKeys.Alt, Key.F11);
        check("a new shortcut is accepted", shortcuts.Change(ShortcutAction.Swap, fresh) is null);
        shortcuts.Resume();
        check("and stays registered", shortcuts[ShortcutAction.Swap] == fresh && Settings.Load(path).SwapShortcut == fresh);
        shortcuts.Pause();
        check("the same shortcut can't be used twice", shortcuts.Change(ShortcutAction.Dock, fresh) is not null);
        shortcuts.Resume();
        using (var other = new System.Windows.Forms.Form())
        {
            check("a shortcut another app has is refused", !RegisterHotKey(other.Handle, 9, (uint)fresh.Modifiers, (uint)KeyInterop.VirtualKeyFromKey(fresh.Key)));
        }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool PostMessage(nint window, uint message, nint w, nint l);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern nint SendMessage(nint window, uint message, nint w, nint l);
}
