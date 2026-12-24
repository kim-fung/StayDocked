using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using static StayDocked.Native;

namespace StayDocked;

/// <summary>Briefly outlines the strip when a window docks. Clicks pass straight through it.</summary>
internal static class DockHighlight
{
    internal static void Show(Rect strip)
    {
        if (!SystemParameters.ClientAreaAnimation || strip.Width <= 0) return;
        var accent = Theme.Accent(Theme.AppsDark);
        var window = new Window
        {
            WindowStyle = WindowStyle.None,
            ResizeMode = ResizeMode.NoResize,
            AllowsTransparency = true,
            Background = Brushes.Transparent,
            ShowInTaskbar = false,
            ShowActivated = false,
            Topmost = true,
            IsHitTestVisible = false,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -10000,
            Content = new Border
            {
                CornerRadius = new CornerRadius(8),
                BorderThickness = new Thickness(3),
                BorderBrush = new SolidColorBrush(accent),
                Background = new SolidColorBrush(Color.FromArgb(0x24, accent.R, accent.G, accent.B))
            }
        };
        nint handle = new WindowInteropHelper(window).EnsureHandle();
        SetWindowLongPtr(handle, -20, (nint)((long)GetWindowLongPtr(handle, -20) | 0x20 | 0x80 | 0x08000000));
        window.Show();
        // Twice, because moving to a screen with different scaling resizes the window.
        for (var i = 0; i < 2; i++)
            SetWindowPos(handle, 0, strip.Left, strip.Top, strip.Width, strip.Height, SWP_NOZORDER | SWP_NOACTIVATE);
        var fade = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(450)) { BeginTime = TimeSpan.FromMilliseconds(150) };
        fade.Completed += (_, _) => window.Close();
        window.BeginAnimation(UIElement.OpacityProperty, fade);
    }
}
