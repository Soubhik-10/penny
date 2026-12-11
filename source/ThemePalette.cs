using System.Globalization;

namespace Penny;

public sealed record ThemePalette(string Name, string Accent, string Background, string Sidebar)
{
    public string Surface => "#FFFFFF";
    public string Field => Tint(Accent, .025);
    public string Border => Tint(Accent, .14);
    public string Line => Tint(Accent, .08);
    public string Soft => Tint(Accent, .08);
    public string Selection => Tint(Accent, .20);
    public string AccentLight => Tint(Accent, .45);
    public string Logo => Tint(Accent, .75);
    public string OnAccentMuted => Tint(Accent, .12);
    public string SidebarSelected => Mix(Sidebar, Accent, .36);
    public string SidebarText => Mix(Sidebar, "#FFFFFF", .74);
    public string SidebarIcon => Tint(Accent, .35);
    public static string Tint(string color, double strength) => Mix("#FFFFFF", color, strength);
    private static string Mix(string first, string second, double strength)
    {
        strength = Math.Clamp(strength, 0, 1);
        int Channel(int at) => (int)Math.Round(int.Parse(first.Substring(at, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture) * (1 - strength) + int.Parse(second.Substring(at, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture) * strength);
        return $"#{Channel(1):X2}{Channel(3):X2}{Channel(5):X2}";
    }
}

public static class ThemeCatalog
{
    public static IReadOnlyList<ThemePalette> All { get; } = Array.AsReadOnly<ThemePalette>([
        new("Purple", "#7864D9", "#F7F5FC", "#29243F"),
        new("Blue", "#2F6FBC", "#F3F7FC", "#1E2D47"),
        new("Pink", "#B94480", "#FCF3F8", "#3F253A"),
        new("Teal", "#237E76", "#F2F9F7", "#1E3735"),
        new("Amber", "#966318", "#FCF8F1", "#382C22")]);
    public static ThemePalette Get(string name) => All.First(t => t.Name == name);
}
