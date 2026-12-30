using System.IO;
using System.Text.Json;

namespace RaceOverlay;

internal enum Widget { Relative, Pace, HeadToHead }

internal sealed class PanelSettings
{
    public Widget Widget { get; set; }
    public bool Enabled { get; set; }
    public int X { get; set; }
    public int Y { get; set; }
    public int Width { get; set; } = 560;
    public int Height { get; set; } = 320;
    public int Rows { get; set; } = 7;
    public int Lookback { get; set; } = 5;
    public double Opacity { get; set; } = .9;
    public int FontSize { get; set; } = 14;
    public string Accent { get; set; } = "Mint";
    public string NameFormat { get; set; } = "Full name";
    public int Precision { get; set; } = 3;
    public bool Header { get; set; } = true;
    public List<string> Fields { get; set; } = [];

    public string Title => Widget switch
    {
        Widget.Relative => "Relative timing",
        Widget.Pace => "Lap pace",
        _ => "Head to head"
    };

    public string[] AvailableFields => Widget switch
    {
        Widget.Relative => ["Position", "Number", "Driver", "Gap", "Last lap", "Best lap", "Lap", "iRating", "License", "Class", "Pit", "Incidents"],
        Widget.Pace => ["Position", "Number", "Driver", "Average", "Delta", "Samples"],
        _ => ["Number", "Driver", "Gap", "Last lap", "Sectors"]
    };

    public static PanelSettings[] Defaults() =>
    [
        new() { Widget = Widget.Relative, Enabled = true, X = 60, Y = 105, Fields = ["Position", "Number", "Driver", "Gap", "Last lap", "Best lap", "Pit"] },
        new() { Widget = Widget.Pace, X = 60, Y = 455, Height = 280, Rows = 8, Fields = ["Driver", "Average", "Delta", "Samples"] },
        new() { Widget = Widget.HeadToHead, X = 680, Y = 105, Width = 430, Height = 250, Fields = ["Number", "Driver", "Gap", "Last lap", "Sectors"] }
    ];
}

internal sealed class LayoutStore
{
    private readonly string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "RaceOverlay", "layout.json");

    public string? Error { get; private set; }

    public PanelSettings[] Load()
    {
        var defaults = PanelSettings.Defaults();
        try
        {
            if (!File.Exists(path)) return defaults;
            var saved = JsonSerializer.Deserialize<PanelSettings[]>(File.ReadAllText(path)) ?? [];
            return defaults.Select(item => saved.FirstOrDefault(panel => panel?.Widget == item.Widget) ?? item).ToArray();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            Error = "Could not load the saved layout. Using defaults. " + error.Message;
            return defaults;
        }
    }

    public void Save(PanelSettings[] panels)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path + ".tmp", JsonSerializer.Serialize(panels, new JsonSerializerOptions { WriteIndented = true }));
            File.Move(path + ".tmp", path, overwrite: true);
            Error = null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Error = "Could not save the layout. " + error.Message;
        }
    }
}
