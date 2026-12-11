using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Automation;

namespace Penny;

internal static class UI
{
    public const string Ink = "#24243A", Muted = "#85859A", Green = "#279684", Red = "#CD6B79";
    public static string Accent => ThemeManager.Current.Accent;
    public static string Line => ThemeManager.Current.Line;
    public static SolidColorBrush Brush(string color) => (SolidColorBrush)new BrushConverter().ConvertFromString(color)!;
    public static TextBlock Text(string text, double size = 14, string color = Ink, FontWeight? weight = null)
        => new() { Text = text, FontSize = size, Foreground = Brush(color), FontWeight = weight ?? FontWeights.Normal, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
    public static TextBlock Label(string text) => Text(text.ToUpperInvariant(), 10.5, Muted, FontWeights.SemiBold);
    public static StackPanel Stack(params UIElement[] children)
    {
        var p = new StackPanel(); foreach (var child in children) p.Children.Add(child); return p;
    }
    public static StackPanel Row(params UIElement[] children)
    {
        var p = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        foreach (var child in children) p.Children.Add(child); return p;
    }
    public static Border Card(UIElement content, string? bg = null, double padding = 22, double radius = 16)
        => new() { Background = Brush(bg ?? ThemeManager.Current.Surface), CornerRadius = new(radius), Padding = new(padding), Child = content, BorderBrush = Brush(ThemeManager.Current.Border), BorderThickness = new(1) };
    public static Border Gap(double height = 16) => new() { Height = height };
    public static Border Space(double width = 12) => new() { Width = width };
    public static Button Button(string label, Action action, bool primary = false)
    {
        var b = new Button { Content = label };
        if (primary) { b.SetResourceReference(Control.BackgroundProperty, "ThemeAccent"); b.Foreground = Brushes.White; b.SetResourceReference(Control.BorderBrushProperty, "ThemeAccent"); }
        b.Click += (_, _) => action(); return b;
    }
    public static Button Quiet(string label, Action action)
    {
        var b = Button(label, action); b.Background = Brushes.Transparent; b.BorderThickness = new(0); b.Padding = new(8, 6, 8, 6); b.FontSize = 12; b.SetResourceReference(Control.ForegroundProperty, "ThemeAccent"); return b;
    }
    public static Grid Columns(params (UIElement element, double weight)[] children)
    {
        var grid = new Grid(); int i = 0;
        foreach (var (element, weight) in children)
        {
            if (i > 0) grid.ColumnDefinitions.Add(new() { Width = new(16) });
            grid.ColumnDefinitions.Add(new() { Width = new(weight, GridUnitType.Star) });
            Grid.SetColumn(element, i * 2); grid.Children.Add(element); i++;
        }
        return grid;
    }
    public static DockPanel Between(UIElement left, UIElement right)
    {
        var d = new DockPanel { LastChildFill = true };
        DockPanel.SetDock(right, Dock.Right); d.Children.Add(right); d.Children.Add(left); return d;
    }
    public static Border Badge(string icon, string color, double size = 40)
    {
        var text = Text(icon, size * .44, color, FontWeights.SemiBold); text.HorizontalAlignment = HorizontalAlignment.Center;
        return new() { Width = size, Height = size, CornerRadius = new(size * .3), Background = Brush(color),
            Child = new Border { Background = Brush(Tint(color, .06)), CornerRadius = new(size * .28), Margin = new(1), Child = text } };
    }
    public static Border Pill(string text, string? color = null, string? background = null)
        => new() { Background = Brush(background ?? ThemeManager.Current.Soft), CornerRadius = new(6), Padding = new(8, 4, 8, 4), Child = Text(text, 10.5, color ?? Accent, FontWeights.SemiBold), VerticalAlignment = VerticalAlignment.Center };
    public static string Tint(string color, double strength)
    {
        var c = (Color)ColorConverter.ConvertFromString(color);
        byte Blend(byte channel) => (byte)Math.Round(255 + (channel - 255) * strength);
        return $"#{Blend(c.R):X2}{Blend(c.G):X2}{Blend(c.B):X2}";
    }
    public static string Readable(string color)
    {
        var c = (Color)ColorConverter.ConvertFromString(color);
        return $"#{(byte)(c.R * .72):X2}{(byte)(c.G * .72):X2}{(byte)(c.B * .72):X2}";
    }
    public static Grid Progress(decimal value, decimal maximum, string color, double height = 7)
    {
        double ratio = maximum <= 0 ? 0 : Math.Clamp((double)(value / maximum), 0, 1);
        var g = new Grid { Height = height, Margin = new(0, 10, 0, 0) };
        g.Children.Add(new Border { Background = Brush(Line), CornerRadius = new(height / 2) });
        var bar = new Border { Background = Brush(color), CornerRadius = new(height / 2), HorizontalAlignment = HorizontalAlignment.Left };
        g.SizeChanged += (_, _) => bar.Width = g.ActualWidth * ratio;
        g.Children.Add(bar); return g;
    }
    public static string Money(BudgetData d, decimal amount, bool decimals = false)
    {
        string symbol = d.Currency switch { "USD" => "$", "EUR" => "€", "GBP" => "£", _ => "₹" };
        var culture = CultureInfo.GetCultureInfo(d.Currency == "INR" ? "en-IN" : "en-US");
        string format = decimals || amount != decimal.Truncate(amount) ? "N2" : "N0";
        return (amount < 0 ? "−" : "") + symbol + Math.Abs(amount).ToString(format, culture);
    }
    public static string Number(decimal amount) => amount.ToString("0.##", CultureInfo.InvariantCulture);
    public static void Name(DependencyObject control, string name) => AutomationProperties.SetName(control, name);
    public static Border Divider() => new() { Height = 1, Background = Brush(Line), Margin = new(0, 6, 0, 6) };
}
