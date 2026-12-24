using System.Windows.Input;

namespace StayDocked;

internal record struct Shortcut(ModifierKeys Modifiers, Key Key)
{
    internal string Stored => $"{(int)Modifiers},{(int)Key}";

    internal IEnumerable<string> Keys
    {
        get
        {
            if (Modifiers.HasFlag(ModifierKeys.Control)) yield return "Ctrl";
            if (Modifiers.HasFlag(ModifierKeys.Shift)) yield return "Shift";
            if (Modifiers.HasFlag(ModifierKeys.Alt)) yield return "Alt";
            yield return Key is >= Key.D0 and <= Key.D9 ? ((int)(Key - Key.D0)).ToString() : Key.ToString();
        }
    }

    // One modifier is not enough for ordinary keys, or shortcuts like Ctrl+C would stop working everywhere.
    internal bool IsAllowed
    {
        get
        {
            var pressed = Modifiers;
            var modifiers = new[] { ModifierKeys.Control, ModifierKeys.Shift, ModifierKeys.Alt }.Count(m => pressed.HasFlag(m));
            if ((Modifiers & ~(ModifierKeys.Control | ModifierKeys.Shift | ModifierKeys.Alt)) != 0) return false;
            if (Key is >= Key.F1 and <= Key.F11) return modifiers >= 1 && !(Modifiers == ModifierKeys.Alt && Key == Key.F4);
            return modifiers >= 2 && Key is (>= Key.A and <= Key.Z) or (>= Key.D0 and <= Key.D9);
        }
    }

    internal static Shortcut? Parse(string text)
    {
        var parts = text.Split(',');
        if (parts.Length != 2 || !int.TryParse(parts[0], out var modifiers) || !int.TryParse(parts[1], out var key)) return null;
        var shortcut = new Shortcut((ModifierKeys)modifiers, (Key)key);
        return shortcut.IsAllowed ? shortcut : null;
    }
}

internal enum ShortcutAction { Dock = 1, Swap = 2 }

/// <summary>Registers the two shortcuts with Windows and saves any the user picks.</summary>
internal sealed class Shortcuts : IDisposable
{
    private const uint NoRepeat = 0x4000;
    internal static readonly Shortcut DefaultDock = new(ModifierKeys.Control | ModifierKeys.Alt, Key.D);
    internal static readonly Shortcut DefaultSwap = new(ModifierKeys.Control | ModifierKeys.Shift | ModifierKeys.Alt, Key.D);

    private readonly nint window;
    private readonly Settings settings;
    private readonly Dictionary<ShortcutAction, Shortcut> active = [];

    internal Shortcuts(nint window, Settings settings)
    {
        this.window = window;
        this.settings = settings;
        Resume();
    }

    internal Shortcut? this[ShortcutAction action] => active.TryGetValue(action, out var shortcut) ? shortcut : null;

    /// <summary>Lets go of both shortcuts so the user can press them while choosing new ones.</summary>
    internal void Pause()
    {
        foreach (var action in active.Keys) Native.UnregisterHotKey(window, (int)action);
        active.Clear();
    }

    internal void Resume()
    {
        Pause();
        if (settings.DockShortcut is { } dock) Register(ShortcutAction.Dock, dock);
        else if (!Register(ShortcutAction.Dock, DefaultDock) && settings.SwapShortcut != DefaultSwap) Register(ShortcutAction.Dock, DefaultSwap);
        Register(ShortcutAction.Swap, settings.SwapShortcut ?? DefaultSwap);
    }

    /// <summary>Call while paused. Returns why the shortcut can't be used, or null if it was saved.</summary>
    internal string? Change(ShortcutAction action, Shortcut shortcut)
    {
        if (!shortcut.IsAllowed) return "Use at least two of Ctrl, Shift and Alt with a letter or number.";
        var other = action == ShortcutAction.Dock ? settings.SwapShortcut ?? DefaultSwap : settings.DockShortcut ?? DefaultDock;
        if (shortcut == other) return "StayDocked already uses that shortcut.";
        if (!Register(action, shortcut)) return "Another app already uses that shortcut.";
        if (action == ShortcutAction.Dock) settings.DockShortcut = shortcut;
        else settings.SwapShortcut = shortcut;
        settings.Save();
        return null;
    }

    public void Dispose() => Pause();

    private bool Register(ShortcutAction action, Shortcut shortcut)
    {
        if (active.ContainsValue(shortcut)) return false;
        if (!Native.RegisterHotKey(window, (int)action, (uint)shortcut.Modifiers | NoRepeat, (uint)KeyInterop.VirtualKeyFromKey(shortcut.Key))) return false;
        active[action] = shortcut;
        return true;
    }
}
