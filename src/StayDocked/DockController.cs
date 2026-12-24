using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using static StayDocked.Native;

namespace StayDocked;

/// <summary>Reserves a strip of the screen and keeps one window from another app inside it.</summary>
internal sealed class DockController : NativeWindow, IDisposable
{
    private const uint AppBarCallback = 0x8001;
    private const double MaxShare = 0.7;
    private static readonly HashSet<string> ShellClasses =
        ["Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd", "XamlExplorerHostIslandWindow", "Windows.UI.Core.CoreWindow"];

    private readonly Settings settings;
    private readonly Action<string> notify;
    private readonly Func<IReadOnlyList<Display>> displays;
    // The last two windows docked, newest first. A window from an earlier session is 0 until it is found.
    private readonly List<(nint Window, string? Key)> recent = [];
    private readonly WinEventProc eventProc;
    private readonly System.Windows.Forms.Timer settle = new() { Interval = 150 };
    private readonly List<nint> hooks = [];
    private readonly Queue<long> corrections = new();
    private readonly uint taskbarCreated = RegisterWindowMessage("TaskbarCreated");

    private WindowPlacement original;
    private Rect originalBounds;
    private Rect strip;
    private int minimumWidth;
    private double lastScale;
    private string? appKey;
    private string display = "", reservedOn = "";
    private int rechecks;
    private bool registered, parked, moving;
    private readonly List<Return> returns = [];
    private readonly System.Windows.Forms.Timer returnCheck = new() { Interval = 150 };
    private readonly Stopwatch clock = Stopwatch.StartNew();

    private sealed class Return(nint window, Rect docked, Rect home)
    {
        public readonly nint Window = window;
        public readonly Rect Docked = docked, Home = home;
        public int Checks = 10;
    }

    internal DockController(Settings settings, Action<string> notify, Func<IReadOnlyList<Display>>? displays = null)
    {
        this.settings = settings;
        this.notify = notify;
        this.displays = displays ?? Displays.List;
        recent.AddRange(settings.Recent.Select(key => ((nint)0, (string?)key)));
        eventProc = OnWinEvent;
        settle.Tick += (_, _) => { settle.Stop(); Correct(); if (rechecks > 0) { rechecks--; Settle(1000); } };
        returnCheck.Tick += (_, _) => CheckReturned();
        CreateHandle(new CreateParams { Caption = "StayDocked", Style = unchecked((int)0x80000000), ExStyle = 0x80 });
    }

    internal event Action? Changed;
    internal event Action<int>? HotKeyPressed;

    internal nint Target { get; private set; }
    internal bool IsParked => parked;
    internal Rect Strip => registered ? strip : default;
    internal string? AppKey => Target != 0 ? appKey : null;
    internal IReadOnlyList<Display> AllDisplays => displays();
    /// <summary>The screen in use, which differs from the chosen one while that is unplugged.</summary>
    internal string DisplayId => reservedOn;

    internal void Toggle(nint window)
    {
        window = GetAncestor(window, 2);
        if (window != 0 && window == Target) Undock();
        else Dock(window);
    }

    /// <summary>Docks the last docked window, or the one before it if that is already docked.</summary>
    internal void Swap()
    {
        var other = recent.FirstOrDefault(r => Target == 0 || r.Window != Target);
        if (other.Window == 0 && other.Key is null) { notify("Dock two different windows first, then you can swap between them."); return; }
        var window = IsWindow(other.Window) && OpenWindow.CanOffer(other.Window) ? other.Window
            : OpenWindow.Handles().FirstOrDefault(w => w != Target && other.Key is not null && string.Equals(AppIdentity.KeyOf(w), other.Key, StringComparison.OrdinalIgnoreCase));
        if (window == 0) { notify("The other app isn't open. Open it, then swap again."); return; }
        if (IsIconic(window)) ShowWindow(window, SW_RESTORE);
        if (Dock(window, Target != 0 ? display : null)) SetForegroundWindow(window);
    }

    /// <param name="wanted">The screen to use. By default, the one the window is on.</param>
    /// <param name="quiet">True when the user did not ask for this, so problems are not worth a message.</param>
    internal bool Dock(nint window, string? wanted = null, bool quiet = false)
    {
        window = GetAncestor(window, 2);
        if (Refusal(window) is { } reason) { if (!quiet) notify(reason); return false; }
        if (Target != 0) Undock();
        returns.RemoveAll(r => r.Window == window);

        original = new WindowPlacement { Length = Marshal.SizeOf<WindowPlacement>() };
        GetWindowPlacement(window, ref original);
        GetWindowRect(window, out originalBounds);
        Target = window;
        appKey = AppIdentity.KeyOf(window);
        display = !string.IsNullOrEmpty(wanted) ? wanted! : Displays.Choose(displays(), "", VisibleBounds(window))?.Id ?? "";
        Remember(window);
        parked = moving = false;
        minimumWidth = rechecks = 0;
        corrections.Clear();
        GetWindowThreadProcessId(window, out var process);
        foreach (var (min, max) in new[] { (0x000Au, 0x0017u), (0x8001u, 0x8018u) })
            hooks.Add(SetWinEventHook(min, max, 0, eventProc, process, 0, 0));

        Apply();
        Changed?.Invoke();
        Settle();
        return Target != 0;
    }

    internal void Undock(bool restore = true)
    {
        var window = Target;
        GetWindowRect(window, out var docked);
        Forget();
        if (restore && IsWindow(window) && !IsHungAppWindow(window))
        {
            // Move the window out before freeing the strip: Windows rearranges windows when
            // the work area changes and can otherwise put it straight back.
            if (original.ShowCmd == SW_MAXIMIZE || IsIconic(window))
            {
                if (IsIconic(window)) original.ShowCmd = 2;
                SetWindowPlacement(window, ref original);
            }
            else
            {
                var home = Reachable(originalBounds, MonitorOf(window).Work);
                MoveTo(window, home);
                returns.Add(new Return(window, docked, home));
            }
        }
        Release();
        if (returns.Count > 0) returnCheck.Start();
        Changed?.Invoke();
    }

    private static void MoveTo(nint window, Rect bounds)
    {
        if (IsZoomed(window)) ShowWindow(window, SW_RESTORE);
        SetWindowPos(window, 0, bounds.Left, bounds.Top, bounds.Width, bounds.Height, SWP_NOZORDER | SWP_NOACTIVATE);
    }

    // The original spot may have been on a monitor that has since been unplugged.
    internal static Rect Reachable(Rect bounds, Rect work)
    {
        if (MonitorFromRect(ref bounds, 0) != 0) return bounds;
        var width = Math.Min(bounds.Width, work.Width);
        var height = Math.Min(bounds.Height, work.Height);
        var left = work.Left + (work.Width - width) / 2;
        var top = work.Top + (work.Height - height) / 2;
        return new Rect(left, top, left + width, top + height);
    }

    private void CheckReturned()
    {
        foreach (var r in returns)
        {
            r.Checks--;
            // Only act if it is exactly where it was docked, so a window the user has moved is left alone.
            if (IsWindow(r.Window) && !IsHungAppWindow(r.Window) && !IsIconic(r.Window) && !IsZoomed(r.Window) &&
                GetWindowRect(r.Window, out var now) && now == r.Docked && now != r.Home)
                MoveTo(r.Window, r.Home);
        }
        returns.RemoveAll(r => r.Checks <= 0);
        if (returns.Count == 0) returnCheck.Stop();
    }

    internal void SetDisplay(string id)
    {
        if (Target == 0) return;
        display = id;
        if (appKey is not null) settings.App(appKey).Display = id;
        settings.Save();
        minimumWidth = 0;
        if (parked) reservedOn = id;
        Apply();
        Changed?.Invoke();
        // Moving to a screen with different scaling makes some apps resize themselves again.
        Settle(500);
    }

    private void Remember(nint window)
    {
        recent.RemoveAll(r => r.Window == window || (appKey is not null && !IsWindow(r.Window) && string.Equals(r.Key, appKey, StringComparison.OrdinalIgnoreCase)));
        recent.Insert(0, (window, appKey));
        if (recent.Count > 2) recent.RemoveRange(2, recent.Count - 2);
        settings.Recent.Clear();
        settings.Recent.AddRange(recent.Where(r => r.Key is not null).Select(r => r.Key!));
        if (appKey is not null) settings.App(appKey).Display = display;
        settings.Save();
    }

    internal void SetSide(DockSide side)
    {
        settings.Side = side;
        settings.Save();
        Apply();
        Changed?.Invoke();
    }

    public void Dispose()
    {
        if (Target != 0) Undock();
        settle.Dispose();
        returnCheck.Dispose();
        DestroyHandle();
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x0312) HotKeyPressed?.Invoke((int)m.WParam);
        else if (m.Msg == AppBarCallback && (long)m.WParam == 1) Settle();
        else if (m.Msg == 0x007E) Relayout();
        else if (m.Msg == taskbarCreated && Target != 0)
        {
            // Explorer forgets every reservation when it restarts.
            registered = false;
            Relayout();
        }
        else if (m.Msg == 0x0016 && (long)m.WParam != 0) Release();
        base.WndProc(ref m);
    }

    private string? Refusal(nint window)
    {
        if (window == 0 || !IsWindowVisible(window) || ShellClasses.Contains(ClassName(window)))
            return "Click the window you want to dock first, then try again.";
        GetWindowThreadProcessId(window, out var process);
        if (process == GetCurrentProcessId()) return "Click the window you want to dock first, then try again.";
        if (IsHungAppWindow(window)) return "That app isn't responding right now.";
        if (IsFullScreen(window)) return "Leave full screen first, then dock the window.";
        if ((GetWindowLongPtr(window, -16) & WS_THICKFRAME) == 0) return "That window can't be resized, so it can't be docked.";
        if (!SetWindowPos(window, 0, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE))
            return "Windows won't allow that window to be moved. It may be running as administrator.";
        return null;
    }

    private void Apply()
    {
        if (Target == 0 || parked || moving) return;
        if (!IsWindow(Target)) { Undock(false); return; }
        if (IsHungAppWindow(Target)) { Settle(1000); return; }
        // Leave full-screen video alone; it comes back to the strip when it ends.
        if (IsFullScreen(Target)) return;

        if (Displays.Choose(displays(), display, VisibleBounds(Target)) is not { } screen) { Settle(1000); return; }
        var scale = screen.Scale;
        if (scale != lastScale) minimumWidth = 0;
        lastScale = scale;
        if (reservedOn != screen.Id) Release();
        reservedOn = screen.Id;
        var monitor = screen.Bounds;
        var wanted = (appKey is not null ? settings.App(appKey).Width : null) ?? settings.Width;
        var limit = (int)(monitor.Width * MaxShare);
        if (IsZoomed(Target)) ShowWindow(Target, SW_RESTORE);

        if (!Reserve(monitor, Math.Min(limit, Math.Max(minimumWidth, (int)(wanted * scale))))) { Settle(1000); return; }
        if (!Place()) { Fail("Windows won't allow that window to be moved."); return; }

        var actual = VisibleBounds(Target).Width;
        if (actual <= strip.Width + 2) return;
        if (actual > limit) { Fail("That window is too wide to dock on this screen."); return; }
        minimumWidth = actual;
        Reserve(monitor, actual);
        Place();
    }

    private void Fail(string reason)
    {
        Undock();
        notify(reason);
    }

    private bool Place()
    {
        // The invisible border size can change after the first move, so correct once more.
        for (var i = 0; i < 2; i++)
        {
            GetWindowRect(Target, out var outer);
            var seen = VisibleBounds(Target);
            var left = strip.Left - (seen.Left - outer.Left);
            var top = strip.Top - (seen.Top - outer.Top);
            var right = strip.Right + (outer.Right - seen.Right);
            var bottom = strip.Bottom + (outer.Bottom - seen.Bottom);
            if (!SetWindowPos(Target, 0, left, top, right - left, bottom - top, SWP_NOZORDER | SWP_NOACTIVATE)) return false;
        }
        return true;
    }

    private bool Reserve(Rect monitor, int width)
    {
        var data = NewData();
        if (!registered)
        {
            if (SHAppBarMessage(ABM_NEW, ref data) == 0)
            {
                // Either Explorer is not ready yet or it still remembers us from before.
                SHAppBarMessage(ABM_REMOVE, ref data);
                if (SHAppBarMessage(ABM_NEW, ref data) == 0) return false;
            }
            registered = true;
            strip = default;
        }
        var right = settings.Side == DockSide.Right;
        data.Edge = right ? 2u : 0u;
        data.Bounds = Displays.Strip(monitor, settings.Side, width);
        SHAppBarMessage(ABM_QUERYPOS, ref data);
        if (right) data.Bounds.Left = data.Bounds.Right - width;
        else data.Bounds.Right = data.Bounds.Left + width;
        if (data.Bounds == strip) return true;
        SHAppBarMessage(ABM_SETPOS, ref data);
        strip = data.Bounds;
        return true;
    }

    private void Release()
    {
        if (!registered) return;
        var data = NewData();
        SHAppBarMessage(ABM_REMOVE, ref data);
        registered = false;
        strip = default;
    }

    private AppBarData NewData() => new() { Size = Marshal.SizeOf<AppBarData>(), Window = Handle, Callback = AppBarCallback };

    private void Forget()
    {
        settle.Stop();
        foreach (var hook in hooks) UnhookWinEvent(hook);
        hooks.Clear();
        Target = 0;
        parked = moving = false;
    }

    private static bool IsFullScreen(nint window) =>
        !IsZoomed(window) && VisibleBounds(window).IsNear(MonitorOf(window).Monitor);

    // Screens and Explorer can take a few seconds to settle, so look again afterwards.
    private void Relayout()
    {
        minimumWidth = 0;
        corrections.Clear();
        rechecks = 3;
        Settle();
    }

    private void Settle(int delay = 150)
    {
        if (Target == 0) return;
        settle.Stop();
        settle.Interval = delay;
        settle.Start();
    }

    private void Correct()
    {
        if (Target == 0 || parked || moving) return;
        if (!IsWindow(Target)) { Undock(false); return; }
        var seen = VisibleBounds(Target);
        if (IsFullScreen(Target)) return;

        var before = strip;
        var drifted = !registered || IsZoomed(Target) || !seen.IsNear(strip);
        Apply();
        if (Target == 0 || !drifted || before != strip) return;

        var now = clock.ElapsedMilliseconds;
        corrections.Enqueue(now);
        while (corrections.Peek() < now - 3000) corrections.Dequeue();
        if (corrections.Count > 6) Fail("That app keeps moving its own window, so it was undocked.");
    }

    private void OnWinEvent(nint hook, uint ev, nint window, int obj, int child, uint thread, uint time)
    {
        if (window != Target || Target == 0 || obj != 0 || child != 0) return;
        switch (ev)
        {
            case 0x000A: moving = true; break;
            case 0x000B: moving = false; FinishMove(); break;
            case 0x8001: Undock(false); break;
            case 0x0016 or 0x8003 or 0x8017: parked = true; Release(); Changed?.Invoke(); break;
            case 0x0017 or 0x8002 or 0x8018:
                if (IsWindowVisible(Target) && !IsIconic(Target)) { parked = false; Settle(); Changed?.Invoke(); }
                break;
            case 0x800B: if (!moving && !parked) Settle(); break;
        }
    }

    private void FinishMove()
    {
        if (IsZoomed(Target)) { Undock(false); return; }
        var seen = VisibleBounds(Target);
        var right = settings.Side == DockSide.Right;
        var anchored = Math.Abs(right ? seen.Right - strip.Right : seen.Left - strip.Left) <= 2;
        var innerMoved = Math.Abs(right ? seen.Left - strip.Left : seen.Right - strip.Right) > 2;
        // Older apps always report 100%, so use the scale the strip was made with.
        var scale = lastScale;

        if (anchored && innerMoved)
        {
            var width = Settings.ClampWidth((int)Math.Round(seen.Width / scale));
            if (appKey is not null) settings.App(appKey).Width = width;
            else settings.Width = width;
            settings.Save();
            minimumWidth = 0;
            Apply();
        }
        else if (!anchored && innerMoved && Math.Abs(seen.Left - strip.Left) > 80 * scale)
        {
            var window = Target;
            var sameSize = Math.Abs(seen.Width - strip.Width) <= 2;
            Undock(false);
            if (sameSize && original.ShowCmd != SW_MAXIMIZE)
                SetWindowPos(window, 0, 0, 0, originalBounds.Width, originalBounds.Height, SWP_NOMOVE | SWP_NOZORDER | SWP_NOACTIVATE);
        }
        else Apply();
    }
}




