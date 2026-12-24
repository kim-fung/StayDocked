
namespace StayDocked;

internal enum DockSide { Left, Right }

internal sealed class Settings
{
    public DockSide Side { get; set; } = DockSide.Right;
    public int Width { get; set; } = 420;

    public string? FilePath { get; private set; }
    public bool IsFirstRun { get; private set; }

    internal static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "StayDocked", "settings.txt");

    internal static Settings Load(string path)
    {
        var settings = new Settings { FilePath = path, IsFirstRun = !File.Exists(path) };
        try
        {
            foreach (var line in File.ReadAllLines(path))
            {
                var parts = line.Split('=');
                if (parts.Length != 2) continue;
                if (parts[0] == nameof(Side) && Enum.TryParse(parts[1], out DockSide side) && Enum.IsDefined(typeof(DockSide), side)) settings.Side = side;
                if (parts[0] == nameof(Width) && int.TryParse(parts[1], out var width)) settings.Width = ClampWidth(width);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return settings;
    }

    internal static int ClampWidth(int width) => Math.Max(200, Math.Min(2000, width));

    internal void Save()
    {
        if (FilePath is null) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllLines(FilePath, [$"{nameof(Side)}={Side}", $"{nameof(Width)}={Width}"]);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}

