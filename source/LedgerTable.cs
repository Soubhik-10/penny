using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using static Penny.UI;

namespace Penny;

public partial class MainWindow
{
    private UIElement LedgerTable()
    {
        var columns = new List<(string key, string label, double width)> { ("Title", "Transaction", 220) };
        foreach (string key in Data.VisibleColumns)
        {
            string label = key.StartsWith("custom:") ? Data.CustomColumns.First(c => c.Id == key[7..]).Name : key;
            columns.Add((key, label, key switch { "Date" => 102, "Category" => 150, "Account" => 168, "Notes" => 220, _ => 150 }));
        }
        columns.Add(("Amount", "Amount", 143)); columns.Add(("Actions", "", 96));
        double minimum = columns.Sum(c => c.width);
        var table = new StackPanel { MinWidth = minimum };
        Grid RowGrid()
        {
            var grid = new Grid { MinHeight = 65 };
            foreach (var c in columns) grid.ColumnDefinitions.Add(new() { Width = c.key == "Title" ? new(1, GridUnitType.Star) : new(c.width), MinWidth = c.width });
            return grid;
        }
        var header = RowGrid(); header.MinHeight = 36;
        for (int i = 0; i < columns.Count; i++)
        {
            var text = Label(columns[i].label); text.Margin = new(10, 0, 10, 0);
            if (columns[i].key == "Amount") text.HorizontalAlignment = HorizontalAlignment.Right;
            Grid.SetColumn(text, i); header.Children.Add(text);
        }
        table.Children.Add(new Border { Child = header, Background = Brush(ThemeManager.Current.Field), CornerRadius = new(6), Margin = new(0, 0, 0, 6) });
        var all = Ledger.InMonth(Data, month, postedOnly: false);
        var maxima = new Dictionary<EntryKind, decimal>();
        foreach (var kind in new[] { EntryKind.Income, EntryKind.Expense }) maxima[kind] = Math.Max(1, all.Where(e => e.Kind == kind).Select(e => e.Amount).DefaultIfEmpty(0).Max());
        foreach (var entry in visibleEntries)
        {
            var e = entry;
            var category = Data.Categories.FirstOrDefault(c => c.Id == e.CategoryId);
            string color = e.Kind == EntryKind.Income ? Green : category?.Color ?? Accent;
            bool heat = Data.AmountColors && e.Kind is EntryKind.Income or EntryKind.Expense;
            double intensity = heat ? Math.Sqrt((double)(e.Amount / maxima[e.Kind])) : 0;
            string hue = e.Kind == EntryKind.Income ? "#168A60" : "#CF4C63";
            if (heat) color = Tint(hue, .4 + .6 * intensity);
            var row = RowGrid();
            for (int i = 0; i < columns.Count; i++)
            {
                var c = columns[i]; UIElement cell;
                string account = Data.Accounts.First(a => a.Id == e.AccountId).Name;
                TextBlock CellText(string value, string foreground = "#737389", bool bold = false)
                {
                    var t = Text(value, 11.5, foreground, bold ? FontWeights.SemiBold : FontWeights.Normal);
                    t.TextWrapping = TextWrapping.NoWrap; t.TextTrimming = TextTrimming.CharacterEllipsis; t.ToolTip = value; return t;
                }
                switch (c.key)
                {
                    case "Title":
                        string icon = e.Kind == EntryKind.Transfer ? "⇄" : e.Kind == EntryKind.Adjustment ? "≋" : category?.Icon ?? "✦";
                        var title = Stack(CellText(e.Title, Ink, true)); title.VerticalAlignment = VerticalAlignment.Center;
                        if (e.Date.Date > DateTime.Today) { title.Children.Add(Gap(3)); title.Children.Add(Text("Scheduled", 9.5, Accent)); }
                        else if (e.RuleId != null) { title.Children.Add(Gap(3)); title.Children.Add(Text("↻  Recurring", 9.5, Muted)); }
                        else if (e.Items.Count > 0) { title.Children.Add(Gap(3)); title.Children.Add(Text($"{e.Items.Count} items · hover for breakdown", 9.5, Muted)); }
                        var titleGrid = new Grid(); titleGrid.ColumnDefinitions.Add(new() { Width = new(40) }); titleGrid.ColumnDefinitions.Add(new());
                        var badge = Badge(icon, color, 31); badge.HorizontalAlignment = HorizontalAlignment.Left; titleGrid.Children.Add(badge); Grid.SetColumn(title, 1); titleGrid.Children.Add(title); cell = titleGrid;
                        break;
                    case "Date": cell = CellText(e.Date.ToString("dd MMM yyyy")); break;
                    case "Category": cell = CellText(category?.Name ?? (e.Kind == EntryKind.Transfer ? "Transfer" : "Balance correction"), heat ? e.Kind == EntryKind.Income ? "#14714F" : "#AC354F" : Readable(color), true); break;
                    case "Account": cell = CellText(account + (e.Kind == EntryKind.Transfer ? " → " + Data.Accounts.First(a => a.Id == e.ToAccountId).Name : "")); break;
                    case "Notes": cell = CellText(e.Notes); break;
                    case "Amount":
                        string prefix = e.Kind == EntryKind.Income || (e.Kind == EntryKind.Adjustment && e.Amount > 0) ? "+" : e.Kind == EntryKind.Expense ? "−" : e.Kind == EntryKind.Transfer ? "⇄ " : "";
                        string amountColor = heat ? e.Kind == EntryKind.Income ? "#14714F" : "#AC354F" : Readable(color);
                        cell = CellText(prefix + Money(Data, e.Amount), amountColor, true); ((FrameworkElement)cell).HorizontalAlignment = HorizontalAlignment.Right;
                        break;
                    case "Actions": cell = Row(Quiet("Edit", () => EntryDialog(e)), Quiet("×", () => DeleteEntry(e))); break;
                    default: cell = CellText(e.Fields.GetValueOrDefault(c.key[7..]) ?? ""); break;
                }
                var wrapper = new Border { Child = cell, Padding = new(10, 0, 10, 0) }; Grid.SetColumn(wrapper, i); row.Children.Add(wrapper);
            }
            row.ToolTip = EntryTooltip(e);
            table.Children.Add(new Border { Child = row, BorderBrush = Brush(heat ? color : Line), BorderThickness = new(heat ? 3 : 0, 0, 0, heat ? 0 : 1), CornerRadius = new(heat ? 7 : 0), Margin = new(0, 0, 0, heat ? 5 : 0), Background = heat ? Brush(Tint(hue, .045 + .22 * intensity)) : Brushes.Transparent });
        }
        var viewport = new ScrollViewer { Content = table, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, PanningMode = PanningMode.Both };
        viewport.SizeChanged += (_, _) => table.Width = Math.Max(minimum, viewport.ActualWidth - 1);
        return viewport;
    }
}
