namespace StayDocked;

internal enum DockSide { Left, Right }

/// <summary>What to remember about one app: its width and the screen it was last docked on.</summary>
internal sealed class AppMemory
{
    public int? Width { get; set; }
    public string Display { get; set; } = "";
}

internal sealed class Settings
{
    private const char Separator = '|';

    public DockSide Side { get; set; } = DockSide.Right;
    public int Width { get; set; } = 420;
    public string? AlwaysDock { get; set; }
    public Shortcut? DockShortcut { get; set; }
    public Shortcut? SwapShortcut { get; set; }
    public List<string> Recent { get; } = [];

    public string? FilePath { get; private set; }
    public bool IsFirstRun { get; private set; }

    private readonly Dictionary<string, AppMemory> apps = new(StringComparer.OrdinalIgnoreCase);

    internal static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "StayDocked", "settings.txt");

    internal AppMemory App(string key)
    {
        if (!apps.TryGetValue(key, out var memory)) apps[key] = memory = new AppMemory();
        return memory;
    }

    internal static Settings Load(string path)
    {
        var settings = new Settings { FilePath = path, IsFirstRun = !File.Exists(path) };
        try
        {
            foreach (var line in File.ReadAllLines(path))
            {
                var parts = line.Split(['='], 2);
                if (parts.Length == 2) settings.Read(parts[0], parts[1]);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return settings;
    }

    private void Read(string name, string value)
    {
        switch (name)
        {
            case nameof(Side) when Enum.TryParse(value, out DockSide side) && Enum.IsDefined(typeof(DockSide), side): Side = side; break;
            case nameof(Width) when int.TryParse(value, out var width): Width = ClampWidth(width); break;
            case nameof(AlwaysDock) when value.Length > 0: AlwaysDock = value; break;
            case nameof(DockShortcut): DockShortcut = Shortcut.Parse(value); break;
            case nameof(SwapShortcut): SwapShortcut = Shortcut.Parse(value); break;
            case nameof(Recent) when value.Length > 0 && Recent.Count < 2: Recent.Add(value); break;
            case nameof(App):
                var parts = value.Split([Separator], 3);
                if (parts.Length != 3 || parts[2].Length == 0) break;
                var memory = App(parts[2]);
                if (int.TryParse(parts[0], out var appWidth)) memory.Width = ClampWidth(appWidth);
                memory.Display = parts[1];
                break;
        }
    }

    internal static int ClampWidth(int width) => Math.Max(200, Math.Min(2000, width));

    internal void Save()
    {
        if (FilePath is null) return;
        var lines = new List<string> { $"{nameof(Side)}={Side}", $"{nameof(Width)}={Width}" };
        if (AlwaysDock is not null) lines.Add($"{nameof(AlwaysDock)}={AlwaysDock}");
        if (DockShortcut is { } dock) lines.Add($"{nameof(DockShortcut)}={dock.Stored}");
        if (SwapShortcut is { } swap) lines.Add($"{nameof(SwapShortcut)}={swap.Stored}");
        lines.AddRange(Recent.Select(key => $"{nameof(Recent)}={key}"));
        lines.AddRange(apps.Select(a => $"{nameof(App)}={a.Value.Width}{Separator}{a.Value.Display}{Separator}{a.Key}"));
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllLines(FilePath, lines);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
