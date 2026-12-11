using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using static Penny.UI;

namespace Penny;

internal static class ThemeManager
{
    public static ThemePalette Current { get; private set; } = ThemeCatalog.All[0];
    public static void Apply(string name)
    {
        Current = ThemeCatalog.Get(name);
        var p = Current; var resources = Application.Current.Resources;
        foreach (var (key, color) in new (string, string)[] {
            ("ThemeAccent", p.Accent), ("ThemeBackground", p.Background), ("ThemeSurface", p.Surface),
            ("ThemeField", p.Field), ("ThemeBorder", p.Border), ("ThemeLine", p.Line),
            ("ThemeSoft", p.Soft), ("ThemeSelection", p.Selection), ("ThemeAccentLight", p.AccentLight),
            ("ThemeSidebar", p.Sidebar), ("ThemeSidebarSelected", p.SidebarSelected), ("ThemeLogo", p.Logo),
            ("ThemeOnAccentMuted", p.OnAccentMuted) }) resources[key] = Brush(color);
        resources[SystemColors.HighlightBrushKey] = Brush(p.Accent);
        resources[SystemColors.HighlightTextBrushKey] = Brushes.White;
        var drawing = new DrawingGroup();
        drawing.Children.Add(new GeometryDrawing(Brush(p.Accent), null, new RectangleGeometry(new Rect(0, 0, 32, 32), 9, 9)));
        drawing.Children.Add(new GeometryDrawing(Brushes.White, null, Geometry.Parse("F0 M9,7 L17,7 C26,7 26,20 17,20 L13,20 L13,26 L9,26 Z M13,11 L13,16 L17,16 C21,16 21,11 17,11 Z")));
        var icon = new DrawingImage(drawing); icon.Freeze(); resources["AppIcon"] = icon;
    }
}

public partial class MainWindow
{
    private UIElement ThemeSettings()
    {
        var choices = new WrapPanel();
        foreach (var palette in ThemeCatalog.All)
        {
            bool selected = Data.Theme == palette.Name;
            var swatches = Row();
            foreach (string color in new[] { palette.Accent, palette.Sidebar, palette.Background, palette.Selection })
                swatches.Children.Add(new Border { Width = 23, Height = 23, CornerRadius = new(7), Background = Brush(color), BorderBrush = Brush(palette.Border), BorderThickness = new(1), Margin = new(0, 0, 5, 0) });
            var content = Stack(Text(palette.Name + (selected ? "  ✓" : ""), 14, palette.Accent, FontWeights.SemiBold), Gap(12), swatches);
            var button = Button("", () => Commit(() => Data.Theme = palette.Name, "Theme saved"));
            button.Content = content; button.Width = 170; button.Padding = new(15); button.Margin = new(0, 0, 10, 10);
            button.HorizontalContentAlignment = HorizontalAlignment.Left; button.Background = Brush(palette.Background);
            button.BorderBrush = Brush(selected ? palette.Accent : palette.Border); button.BorderThickness = new(selected ? 2 : 1);
            Name(button, "App theme: " + palette.Name); choices.Children.Add(button);
        }
        return Card(Stack(Text("App theme", 17, Ink, FontWeights.SemiBold), Gap(7), Text("Changes the background, sidebar, buttons, fields and app accents. Saved on this device.", 12, Muted), Gap(16), choices), padding: 20);
    }
}
