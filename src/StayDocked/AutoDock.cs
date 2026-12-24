using static StayDocked.Native;

namespace StayDocked;

/// <summary>Docks the chosen app whenever it opens, unless the user has put that window back.</summary>
internal sealed class AutoDock : IDisposable
{
    private const int Attempts = 6;
    private readonly DockController dock;
    private readonly Settings settings;
    private readonly WinEventProc eventProc;
    private readonly List<nint> hooks = [];
    private readonly Dictionary<nint, int> waiting = [];
    private readonly HashSet<nint> putBack = [];
    // Apps often show a window before it has its title and size, so give it a moment.
    private readonly System.Windows.Forms.Timer timer = new() { Interval = 500 };
    private nint last;

    internal AutoDock(DockController dock, Settings settings)
    {
        this.dock = dock;
        this.settings = settings;
        eventProc = OnWinEvent;
        timer.Tick += (_, _) => DockWaiting();
        dock.Changed += OnDockChanged;
        Refresh();
    }

    /// <summary>Call after the chosen app changes.</summary>
    internal void Refresh()
    {
        Stop();
        if (settings.AlwaysDock is null) return;
        foreach (var (min, max) in new[] { (0x0017u, 0x0017u), (0x8002u, 0x8002u), (0x8018u, 0x8018u) })
            hooks.Add(SetWinEventHook(min, max, 0, eventProc, 0, 0, 0));
        foreach (var window in OpenWindow.Handles()) Wait(window);
    }

    public void Dispose()
    {
        dock.Changed -= OnDockChanged;
        Stop();
        timer.Dispose();
    }

    private void Stop()
    {
        foreach (var hook in hooks) UnhookWinEvent(hook);
        hooks.Clear();
        waiting.Clear();
        timer.Stop();
    }

    private void OnDockChanged()
    {
        putBack.RemoveWhere(w => !IsWindow(w));
        if (dock.Target != 0) putBack.Remove(dock.Target);
        if (last != 0 && last != dock.Target && IsWindow(last)) putBack.Add(last);
        last = dock.Target;
    }

    private void OnWinEvent(nint hook, uint ev, nint window, int obj, int child, uint thread, uint time)
    {
        if (obj == 0 && child == 0 && dock.Target == 0) Wait(window);
    }

    private void Wait(nint window)
    {
        if (putBack.Contains(window) || ((long)GetWindowLongPtr(window, -16) & WS_THICKFRAME) == 0 || GetAncestor(window, 2) != window) return;
        waiting[window] = Attempts;
        timer.Start();
    }

    private void DockWaiting()
    {
        foreach (var window in waiting.Keys.ToList())
        {
            if (dock.Target != 0) { waiting.Clear(); break; }
            var ready = OpenWindow.CanOffer(window) && !IsIconic(window);
            if (ready && string.Equals(AppIdentity.KeyOf(window), settings.AlwaysDock, StringComparison.OrdinalIgnoreCase))
            {
                waiting.Remove(window);
                dock.Dock(window, settings.App(settings.AlwaysDock!).Display, true);
            }
            else if (--waiting[window] <= 0) waiting.Remove(window);
        }
        if (waiting.Count == 0) timer.Stop();
    }
}
