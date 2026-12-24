using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using static StayDocked.Native;

namespace StayDocked;

internal partial class PanelWindow : Window
{
    private const int Gap = 12;
    private readonly DockController dock;
    private readonly Settings settings;
    private readonly Func<IReadOnlyList<OpenWindow>> list;
    private readonly DispatcherTimer autoClose = new() { Interval = TimeSpan.FromSeconds(7) };
    private OpenWindow? docked;
    private bool working;

    internal PanelWindow(DockController dock, Settings settings, string? shortcut, Func<IReadOnlyList<OpenWindow>> list)
    {
        this.dock = dock;
        this.settings = settings;
        this.list = list;
        InitializeComponent();
        if (!UsesBackdrop) DrawOwnCard();
        foreach (var key in (shortcut ?? "").Split(['+'], StringSplitOptions.RemoveEmptyEntries))
            ShortcutKeys.Children.Add(new Border { Style = (Style)FindResource("KeyCap"), Child = new TextBlock { Text = key, FontSize = 12 } });
        dock.Changed += OnDockChanged;
        SizeChanged += (_, _) => Place();
        autoClose.Tick += (_, _) => { if (!IsMouseOver) HidePanel(); };
    }

    internal DateTime HiddenAt { get; private set; }
    internal bool UsesBackdrop { get; } = Theme.HasBackdrop;

    /// <summary>Opens the panel. A notice never takes focus and closes by itself.</summary>
    internal void Open(string? message = null, bool takeFocus = true)
    {
        MessageText.Text = message ?? "";
        Message.Visibility = message is null ? Visibility.Collapsed : Visibility.Visible;
        ApplyTheme(Theme.AppsDark);
        Refresh(false);
        var wasVisible = IsVisible;
        ShowActivated = takeFocus;
        Show();
        UpdateLayout();
        Place();
        if (!wasVisible && SystemParameters.ClientAreaAnimation)
            Slide.BeginAnimation(TranslateTransform.YProperty, Ease(Gap, 0, 200));
        autoClose.Stop();
        if (takeFocus)
        {
            Activate();
            SetForegroundWindow(new WindowInteropHelper(this).Handle);
        }
        else if (!IsActive) autoClose.Start();
    }

    internal void HidePanel()
    {
        autoClose.Stop();
        if (!IsVisible) return;
        HiddenAt = DateTime.UtcNow;
        Hide();
    }

    internal void ApplyTheme(bool dark)
    {
        Theme.Apply(Resources, dark, UsesBackdrop);
        if (!UsesBackdrop) return;
        nint handle = new WindowInteropHelper(this).EnsureHandle();
        SetAttribute(handle, 20, dark ? 1 : 0);
        SetAttribute(handle, 33, 2);
        HwndSource.FromHwnd(handle)!.CompositionTarget!.BackgroundColor = Colors.Transparent;
        var margins = new Rect(-1, -1, -1, -1);
        DwmExtendFrameIntoClientArea(handle, ref margins);
        SetAttribute(handle, 38, 3);
    }

    protected override void OnDeactivated(EventArgs e)
    {
        base.OnDeactivated(e);
        if (!working) HidePanel();
    }

    protected override void OnActivated(EventArgs e)
    {
        base.OnActivated(e);
        autoClose.Stop();
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            HidePanel();
            e.Handled = true;
        }
        base.OnPreviewKeyDown(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        dock.Changed -= OnDockChanged;
        autoClose.Stop();
        base.OnClosed(e);
    }

    // Windows 10, virtual machines and Remote Desktop do not round or blur windows.
    private void DrawOwnCard()
    {
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Width += Gap * 2;
        Card.Margin = new Thickness(Gap);
        CardShadow.Visibility = Visibility.Visible;
        CardFrame.CornerRadius = new CornerRadius(8);
        CardFrame.BorderThickness = new Thickness(1);
        Footer.CornerRadius = new CornerRadius(0, 0, 7, 7);
    }

    private static DoubleAnimation Ease(double? from, double to, int milliseconds) =>
        new() { From = from, To = to, Duration = TimeSpan.FromMilliseconds(milliseconds), EasingFunction = new ExponentialEase { Exponent = 5 } };

    private static void SetAttribute(nint handle, int attribute, int value) => DwmSetWindowAttribute(handle, attribute, ref value, 4);

    private void OnDockChanged()
    {
        if (IsVisible) Refresh(true);
    }

    private void Refresh(bool animate)
    {
        var target = dock.Target;
        var isDocked = target != 0;
        Docked.Visibility = isDocked ? Visibility.Visible : Visibility.Collapsed;
        Picker.Visibility = isDocked ? Visibility.Collapsed : Visibility.Visible;
        StartupSwitch.IsChecked = StartupEntry.Enabled;
        if (!isDocked)
        {
            docked = null;
            var windows = list();
            Choices.ItemsSource = windows;
            PickerHint.Text = windows.Count == 0 ? "Open an app first, then come back to dock it." : "Maximized apps will stop at its edge.";
            return;
        }
        if (docked?.Handle != target) docked = OpenWindow.From(target);
        var left = settings.Side == DockSide.Left;
        DockedName.Text = docked.App;
        DockedName.ToolTip = docked.Title;
        DockedState.Text = dock.IsParked ? "Minimized, so its space is free" : left ? "Docked on the left" : "Docked on the right";
        LeftIcon.Source = left ? docked.Icon : null;
        RightIcon.Source = left ? null : docked.Icon;
        SetSide(LeftSide, left, animate);
        SetSide(RightSide, !left, animate);
    }

    private static void SetSide(Button side, bool on, bool animate)
    {
        side.Tag = on ? "On" : null;
        var width = on ? 78.0 : 38.0;
        if (animate && SystemParameters.ClientAreaAnimation)
        {
            side.BeginAnimation(WidthProperty, Ease(null, width, 240));
            return;
        }
        side.BeginAnimation(WidthProperty, null);
        side.Width = width;
    }

    // Uses the whole screen rather than the work area, which shrinks while a window is docked.
    private void Place()
    {
        nint handle = new WindowInteropHelper(this).Handle;
        if (handle == 0 || !IsVisible) return;
        var taskbar = FindWindow("Shell_TrayWnd", null);
        var area = MonitorOf(taskbar != 0 ? taskbar : handle).Monitor;
        var bar = default(Rect);
        if (taskbar != 0) GetWindowRect(taskbar, out bar);
        var gap = !UsesBackdrop ? 0 : (int)(Gap * GetDpiForWindow(handle) / 96.0);
        GetWindowRect(handle, out var size);
        var x = area.Right - gap - size.Width;
        var y = area.Bottom - gap - size.Height;
        if (bar.Width > bar.Height)
        {
            if (bar.Top > area.Top + area.Height / 2) y = Math.Min(y, bar.Top - gap - size.Height);
            else y = Math.Max(area.Top, bar.Bottom) + gap;
        }
        else if (bar.Height > 0)
        {
            if (bar.Left > area.Left + area.Width / 2) x = Math.Min(x, bar.Left - gap - size.Width);
            else x = Math.Max(area.Left, bar.Right) + gap;
        }
        SetWindowPos(handle, 0, x, y, 0, 0, SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE);
    }

    // Docking can briefly activate the other app, which must not close the panel.
    private void Work(Action action)
    {
        working = true;
        Message.Visibility = Visibility.Collapsed;
        try { action(); }
        finally
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
            {
                if (IsVisible) Activate();
                working = false;
            });
        }
    }

    private void OnPick(object sender, RoutedEventArgs e)
    {
        var window = ((OpenWindow)((Button)sender).DataContext).Handle;
        Work(() =>
        {
            if (IsIconic(window)) ShowWindow(window, SW_RESTORE);
            dock.Dock(window);
        });
    }

    private void OnPutBack(object sender, RoutedEventArgs e) => Work(() => dock.Undock());

    private void OnLeft(object sender, RoutedEventArgs e) => Work(() => dock.SetSide(DockSide.Left));

    private void OnRight(object sender, RoutedEventArgs e) => Work(() => dock.SetSide(DockSide.Right));

    private void OnStartup(object sender, RoutedEventArgs e) => StartupEntry.Enabled = StartupSwitch.IsChecked == true;
}
