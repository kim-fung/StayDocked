using System.Diagnostics;
using System.Runtime.InteropServices;
using StayDocked;
using static StayDocked.Native;

internal static class Checks
{
    [DllImport("user32.dll")] private static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] private static extern nint WindowFromPoint(Point p);
    [DllImport("user32.dll")] private static extern void mouse_event(uint flags, int x, int y, uint data, nuint extra);
    [DllImport("user32.dll")] private static extern void keybd_event(byte key, byte scan, uint flags, nuint extra);
    [DllImport("user32.dll")] private static extern bool PostMessage(nint window, uint message, nint w, nint l);
    [DllImport("user32.dll")] private static extern bool SystemParametersInfo(uint action, uint p, ref Rect rect, uint flags);

    private static int failures;
    private static readonly List<Process> children = [];

    [STAThread]
    private static int Main(string[] args)
    {
        AppContext.SetSwitch("Switch.System.Windows.Media.ShouldRenderEvenWhenNoDisplayDevicesAreAvailable", true);
        Application.EnableVisualStyles();
        
        if (args.Length == 2 && args[0] == "window")
        {
            var f = new CheckWindow { Text = "StayDocked check", StartPosition = FormStartPosition.Manual, Bounds = new Rectangle(200, 150, 900, 600) };
            if (args[1] == "wide") f.MinimumSize = new Size(950, 300);
            if (args[1] == "fixed") f.FormBorderStyle = FormBorderStyle.FixedDialog;
            Application.Run(f);
            return 0;
        }




        var pictures = args.FirstOrDefault(a => a.StartsWith("--ui="))?.Substring(5);
        args = args.Where(a => !a.StartsWith("--ui=")).ToArray();
        noInput = args.Contains("--no-input");
        args = args.Where(a => a != "--no-input").ToArray();
        if (noInput && !WaitForIdle()) { Console.WriteLine("SKIPPED: the PC is in use"); return 2; }

        FeatureChecks.Logic(Check);
        var start = Work();
        var path = Path.Combine(Path.GetTempPath(), $"staydocked-{Guid.NewGuid():N}.txt");
        var notices = new List<string>();
        using var dock = new DockController(Settings.Load(path), notices.Add);
        using var other = new Form { Text = "Other app", StartPosition = FormStartPosition.Manual, Bounds = new Rectangle(100, 100, 500, 400) };
        other.Show();
        try
        {
            var w = Open("plain");
            GetWindowRect(w, out var home);
            Check("docks", dock.Dock(w)); Wait(500);
            Check("fills the strip", VisibleBounds(w).IsNear(dock.Strip));
            other.WindowState = FormWindowState.Maximized; Wait(300);
            Check("maximized app stops at the strip", VisibleBounds(other.Handle).Right <= dock.Strip.Left + 2);
            other.WindowState = FormWindowState.Normal;
            ShowWindow(w, SW_MAXIMIZE); Wait(900);
            Check("accidental maximize is undone", !IsZoomed(w) && VisibleBounds(w).IsNear(dock.Strip));
            ShowWindow(w, 6); Wait(600);
            Check("minimizing frees the space", Work() == start);
            ShowWindow(w, SW_RESTORE); Wait(900);
            Check("restoring docks it again", Work() != start && VisibleBounds(w).IsNear(dock.Strip));

            var before = dock.Strip;
            if (!noInput)
            {
                Drag(w, new Point(before.Left - 3, before.Top + 400), -150, 0);
                Check("dragging the edge resizes the strip", dock.Strip.Width > before.Width + 100 && VisibleBounds(w).IsNear(dock.Strip));
                Check("new width is remembered", Settings.Load(path).App(AppIdentity.KeyOf(w)!).Width > 420);
            }

            PostMessage(w, FullScreenMessage, 0, 0); Wait(1200);
            Check("full-screen video in the docked app is left alone", VisibleBounds(w).IsNear(MonitorOf(w).Monitor));
            dock.SetSide(DockSide.Right); Wait(400);
            Check("full screen survives a settings change", VisibleBounds(w).IsNear(MonitorOf(w).Monitor));
            PostMessage(w, FullScreenMessage, 0, 0); Wait(900);
            Check("leaving full screen docks it again", VisibleBounds(w).IsNear(dock.Strip));

            var bar = new AppBarData { Size = Marshal.SizeOf<AppBarData>(), Window = dock.Handle };
            SHAppBarMessage(ABM_REMOVE, ref bar); Wait(300);
            var lost = Work() == start;
            SendMessage(dock.Handle, RegisterWindowMessage("TaskbarCreated"), 0, 0); Wait(1500);
            Check("space is reserved again after Explorer restarts (simulated)", lost && Work() != start && VisibleBounds(w).IsNear(dock.Strip));
            SetWindowPos(w, 0, 300, 200, 700, 500, SWP_NOZORDER | SWP_NOACTIVATE);
            SendMessage(dock.Handle, 0x007E, 0, 0); Wait(1500);
            Check("window returns to the strip after a display change (simulated)", VisibleBounds(w).IsNear(dock.Strip));
            var gone = DockController.Reachable(new Rect(-9000, 0, -8000, 700), start);
            Check("a spot on an unplugged monitor moves back on screen", gone.Left >= start.Left && gone.Right <= start.Right && gone.Width == 1000);
            dock.SetSide(DockSide.Left); Wait(700);
            Check("moves to the left", dock.Strip.Left == 0 && VisibleBounds(w).IsNear(dock.Strip));
            dock.SetSide(DockSide.Right); Wait(700);
            dock.Undock(); Wait(500);
            GetWindowRect(w, out var after);
            Check("undock restores the exact position", after == home && Work() == start);

            ShowWindow(w, SW_MAXIMIZE); Wait(400);
            dock.Dock(w); Wait(600); dock.Undock(); Wait(600);
            Check("a maximized window goes back to maximized", IsZoomed(w));
            ShowWindow(w, SW_RESTORE); Wait(400);

            if (!noInput)
            {
                dock.Dock(w); Wait(600);
                var s = dock.Strip;
                Drag(w, new Point(s.Left + s.Width / 2, s.Top + 20), -500, 200);
                Check("dragging the title bar away undocks", dock.Target == 0 && Work() == start);
            }

            var second = Open("plain");
            GetWindowRect(w, out home);
            dock.Dock(w); Wait(500); dock.Dock(second); Wait(1800);
            GetWindowRect(w, out after);
            Check("the swapped-out window goes back to its place", after == home);
            Check("docking another window swaps them", dock.Target == second && VisibleBounds(second).IsNear(dock.Strip));
            PostMessage(second, 0x10, 0, 0); Wait(900);
            Check("closing the docked app frees the space", dock.Target == 0 && Work() == start);

            var wide = Open("wide");
            dock.Dock(wide); Wait(700);
            Check("strip widens for an app with a minimum width", VisibleBounds(wide).IsNear(dock.Strip) && VisibleBounds(wide).Right <= start.Right + 2);
            dock.Undock(); Wait(400);

            notices.Clear();
            Check("fixed-size window is refused with a reason", !dock.Dock(Open("fixed")) && notices.Count == 1 && Work() == start);

            if (pictures is not null) PanelChecks.Run(pictures, w, Settings.Load(path), Wait, Check);

            if (!noInput && args.Length > 0) RealApp(args[0], w, start);

            foreach (var p in children) if (!p.HasExited) { p.Kill(); p.WaitForExit(); }
            Wait(500);
            FeatureChecks.Live(path, Open, Wait, Check);
        }
        catch (Exception e) { failures++; Console.WriteLine("ERROR " + e); }
        finally
        {
            if (dock.Target != 0) dock.Undock();
            foreach (var p in children) if (!p.HasExited) p.Kill();
            File.Delete(path);
            Wait(800);
            Check("work area is back to normal", Work() == start);
        }
        Console.WriteLine(failures == 0 ? "ALL PASSED" : $"{failures} FAILED");
        return failures;
    }

    private static bool noInput;
    private static uint lastInput;
    private const uint FullScreenMessage = 0x8064;

    private sealed class CheckWindow : Form
    {
        private Rectangle normal;
        private bool full;

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == FullScreenMessage)
            {
                full = !full;
                if (full) normal = Bounds;
                FormBorderStyle = full ? FormBorderStyle.None : FormBorderStyle.Sizable;
                Bounds = full ? Screen.FromControl(this).Bounds : normal;
            }
            base.WndProc(ref m);
        }
    }

    [StructLayout(LayoutKind.Sequential)] private struct LastInput { public int Size; public uint Time; }
    [DllImport("user32.dll")] private static extern bool GetLastInputInfo(ref LastInput info);
    [DllImport("user32.dll")] private static extern nint SendMessage(nint window, uint message, nint w, nint l);

    private static uint InputTime() { var i = new LastInput { Size = 8 }; GetLastInputInfo(ref i); return i.Time; }

    private static bool WaitForIdle()
    {
        for (var i = 0; i < 480; i++)
        {
            lastInput = InputTime();
            if (unchecked((uint)Environment.TickCount - lastInput) > 90_000) return true;
            Thread.Sleep(1000);
        }
        return false;
    }

    private static void RealApp(string exe, nint plain, Rect start)
    {
        var app = Process.Start(exe); children.Add(app); Wait(2500);
        for (var i = 1; i <= 5; i++) RealWindow($"plain window (round {i})", plain, start);
        var temp = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "staydocked" + Guid.NewGuid().ToString("N"))).FullName;
        var edge = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), @"Microsoft\Edge\Application\msedge.exe");
        if (File.Exists(edge)) RealWindow("Edge", Launch(edge, $"--user-data-dir=\"{temp}\" --no-first-run --new-window about:blank", "Chrome_WidgetWin_1"), start, true);
        RealWindow("File Explorer", Launch("explorer.exe", $"\"{temp}\"", "CabinetWClass"), start, true);
        app.Kill(); app.WaitForExit();
    }

    private static void RealWindow(string name, nint w, Rect start, bool close = false)
    {
        if (w == 0) { Check($"real app: {name} opened", false); return; }
        ShowWindow(w, SW_RESTORE);
        SetWindowPos(w, -1, 200, 150, 1000, 700, 0); Wait(500);
        GetWindowRect(w, out var home);
        SetCursorPos(700, 600); Wait(100);
        if (GetAncestor(WindowFromPoint(new Point(700, 600)), 2) != w) { Check($"real app: {name} is clickable", false); return; }
        Click(); Wait(400);
        if (GetForegroundWindow() != w) { Check($"real app: {name} is in front", false); return; }
        string? used = null;
        var fits = false;
        var docked = "";
        foreach (var (shortcut, keys) in new[] { ("Ctrl+Alt+D", new byte[] { 0x11, 0x12 }), ("Ctrl+Shift+Alt+D", [0x11, 0x10, 0x12]) })
        {
            if (GetForegroundWindow() != w) break;
            Press(keys); Wait(1500);
            if (Work() == start) continue;
            used = shortcut;
            var seen = VisibleBounds(w);
            docked = $"{seen} work={Work()} foreground={ClassName(GetForegroundWindow())} isTarget={GetForegroundWindow() == w}";
            fits = Math.Abs(seen.Left - Work().Right) <= 2 && Math.Abs(seen.Right - start.Right) <= 2;
            Press(keys); Wait(1200);
            break;
        }
        GetWindowRect(w, out var after);
        if (!fits || after != home || Work() != start) Console.WriteLine($"  detail: fits={fits} docked={docked} home={home} after={after} work={Work()} foreground={ClassName(GetForegroundWindow())}");
        Check($"real app: {name} docks with {used ?? "no shortcut"}, fits, and goes back", used is not null && fits && after == home && Work() == start);
        SetWindowPos(w, -2, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE);
        if (close) { PostMessage(w, 0x10, 0, 0); Wait(1000); }
    }

    private static nint Launch(string exe, string arguments, string className)
    {
        var old = Windows(className);
        Process.Start(new ProcessStartInfo(exe, arguments) { UseShellExecute = true });
        for (var i = 0; i < 100; i++)
        {
            Wait(100);
            if (i < 30) continue;
            foreach (var h in Windows(className))
                if (!old.Contains(h) && VisibleBounds(h) is { Width: > 200, Height: > 200 }) return h;
        }
        return 0;
    }

    private delegate bool EnumProc(nint window, nint p);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumProc proc, nint p);

    private static HashSet<nint> Windows(string className)
    {
        var found = new HashSet<nint>();
        EnumWindows((h, _) => { if (IsWindowVisible(h) && ClassName(h) == className) found.Add(h); return true; }, 0);
        return found;
    }

    private static void Press(byte[] modifiers)
    {
        foreach (var k in modifiers) keybd_event(k, 0, 0, 0);
        keybd_event(0x44, 0, 0, 0); keybd_event(0x44, 0, 2, 0);
        foreach (var k in modifiers.Reverse()) keybd_event(k, 0, 2, 0);
    }

    private static void Click() { mouse_event(2, 0, 0, 0, 0); Wait(40); mouse_event(4, 0, 0, 0, 0); }

    private static void Drag(nint window, Point from, int dx, int dy)
    {
        SetWindowPos(window, 0, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE);
        SetCursorPos(from.X, from.Y); Wait(200);
        if (GetAncestor(WindowFromPoint(from), 2) != window) { Console.WriteLine("  (drag start was not on the window)"); return; }
        mouse_event(2, 0, 0, 0, 0); Wait(100);
        for (var i = 1; i <= 10; i++) { SetCursorPos(from.X + dx * i / 10, from.Y + dy * i / 10); Wait(30); }
        mouse_event(4, 0, 0, 0, 0); Wait(900);
    }

    private static nint Open(string kind)
    {
        var p = Process.Start(new ProcessStartInfo(Application.ExecutablePath, $"window {kind}"))!;
        children.Add(p);
        for (var i = 0; i < 100 && p.MainWindowHandle == IntPtr.Zero; i++) { Wait(100); p.Refresh(); }
        Wait(500);
        return p.MainWindowHandle;
    }

    private static Rect Work() { var r = new Rect(); SystemParametersInfo(0x30, 0, ref r, 0); return r; }

    private static void Wait(int ms)
    {
        var s = Stopwatch.StartNew();
        while (s.ElapsedMilliseconds < ms) {
            if (noInput && lastInput != 0 && InputTime() != lastInput) { lastInput = 0; throw new OperationCanceledException("Stopped because someone is using the PC."); }
            Application.DoEvents(); Thread.Sleep(5);
        }
    }

    private static void Check(string name, bool ok)
    {
        if (!ok) failures++;
        Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {name}");
    }
}









