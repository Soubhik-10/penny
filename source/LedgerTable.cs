using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using static Penny.UI;

namespace Penny;

public partial class MainWindow
{
    private UIElement LedgerTable()
    {
        var columns = new List<(string key, string label, double width)> { ("Title", "Transaction", 176) };
        foreach (string key in Data.VisibleColumns)
        {
            string label = key.StartsWith("custom:") ? Data.CustomColumns.First(c => c.Id == key[7..]).Name : key;
            columns.Add((key, label, key switch { "Date" => 98, "Category" => 124, "Account" => 150, "Notes" => 200, _ => 108 }));
        }
        columns.Add(("Amount", "Amount", 110));
        if (!Data.HideBalanceChanges)
        {
            columns.Add(("Before", "Balance before", 110));
            columns.Add(("Arrow", "", 18));
            columns.Add(("After", "After", 106));
        }
        columns.Add(("Actions", "", 90));
        double fullWidth = columns.Sum(c => c.width);
        var viewport = new ScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, PanningMode = PanningMode.Both };
        bool? compact = null;
        viewport.SizeChanged += (_, _) =>
        {
            double width = viewport.ActualWidth - 1;
            bool narrow = width < fullWidth;
            if (compact != narrow)
            {
                compact = narrow;
                var layout = narrow ? columns.Where(c => c.key is not ("Date" or "Category" or "Notes") && !c.key.StartsWith("custom:"))
                    .Select(c => (c.key, c.label, width: c.key switch { "Title" => 156, "Account" => 132, "Amount" => 104, _ => c.width })).ToList() : columns;
                viewport.Content = BuildLedgerTable(layout, narrow);
            }
            var table = (StackPanel)viewport.Content;
            table.Width = Math.Max(table.MinWidth, width);
        };
        return viewport;
    }

    private StackPanel BuildLedgerTable(List<(string key, string label, double width)> columns, bool compact)
    {
        var table = new StackPanel { MinWidth = columns.Sum(c => c.width) };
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
            if (columns[i].key is "Amount" or "Before" or "After") text.HorizontalAlignment = HorizontalAlignment.Right;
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
            string categoryName = category?.Name ?? (e.Kind == EntryKind.Transfer ? "Transfer" : "Balance correction");
            string color = e.Kind == EntryKind.Income ? Green : category?.Color ?? Accent;
            bool heat = Data.AmountColors && e.Kind is EntryKind.Income or EntryKind.Expense;
            double intensity = heat ? Math.Sqrt((double)(e.Amount / maxima[e.Kind])) : 0;
            string hue = e.Kind == EntryKind.Income ? "#168A60" : "#CF4C63";
            if (heat) color = Tint(hue, .4 + .6 * intensity);
            var row = RowGrid();
            var balances = BalancesFor(e);
            var account = Data.Accounts.First(a => a.Id == e.AccountId);
            var recipient = e.Kind == EntryKind.Transfer ? Data.Accounts.First(a => a.Id == e.ToAccountId) : null;
            StackPanel BothSides(Func<BankAccount, TextBlock> line)
            {
                var block = Stack(line(account));
                if (recipient != null) { block.Children.Add(Gap(6)); block.Children.Add(line(recipient)); }
                block.VerticalAlignment = VerticalAlignment.Center;
                return block;
            }
            for (int i = 0; i < columns.Count; i++)
            {
                var c = columns[i]; UIElement cell;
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
                        if (compact)
                        {
                            var details = new List<string>();
                            if (Data.VisibleColumns.Contains("Date")) details.Add(e.Date.ToString("dd MMM"));
                            if (Data.VisibleColumns.Contains("Category")) details.Add(categoryName);
                            if (details.Count > 0) title.Children.Add(Text(string.Join(" · ", details), 10.5, Readable(color)));
                            foreach (var field in Data.CustomColumns.Where(f => Data.VisibleColumns.Contains("custom:" + f.Id)))
                                if (!string.IsNullOrWhiteSpace(e.Fields.GetValueOrDefault(field.Id)))
                                    title.Children.Add(CellText(field.Name + ": " + e.Fields[field.Id]));
                            if (Data.VisibleColumns.Contains("Notes") && e.Notes.Length > 0) title.Children.Add(CellText(e.Notes));
                            title.Margin = new(0, 8, 0, 8);
                        }
                        if (e.Date.Date > DateTime.Today) { title.Children.Add(Gap(3)); title.Children.Add(Text("Scheduled", 9.5, Accent)); }
                        else if (e.RuleId != null) { title.Children.Add(Gap(3)); title.Children.Add(Text("↻  Recurring", 9.5, Muted)); }
                        else if (e.Items.Count > 0) { title.Children.Add(Gap(3)); title.Children.Add(Text($"{e.Items.Count} items · hover for breakdown", 9.5, Muted)); }
                        var titleGrid = new Grid(); titleGrid.ColumnDefinitions.Add(new() { Width = new(40) }); titleGrid.ColumnDefinitions.Add(new());
                        var badge = Badge(icon, color, 31); badge.HorizontalAlignment = HorizontalAlignment.Left; titleGrid.Children.Add(badge); Grid.SetColumn(title, 1); titleGrid.Children.Add(title); cell = titleGrid;
                        break;
                    case "Date": cell = CellText(e.Date.ToString("dd MMM yyyy")); break;
                    case "Category": cell = CellText(categoryName, heat ? e.Kind == EntryKind.Income ? "#14714F" : "#AC354F" : Readable(color), true); break;
                    case "Account":
                        cell = BothSides(a => CellText((recipient == null ? "" : a == account ? "↗  " : "↙  ") + a.Name, Readable(a.Color)));
                        break;
                    case "Notes": cell = CellText(e.Notes); break;
                    case "Amount":
                        string amountColor = heat ? e.Kind == EntryKind.Income ? "#14714F" : "#AC354F" : Readable(color);
                        cell = BothSides(a =>
                        {
                            decimal delta = Ledger.Effect(e, a.Id);
                            var value = CellText((delta > 0 ? "+" : "") + Money(Data, delta), amountColor, true);
                            value.TextAlignment = TextAlignment.Right;
                            return value;
                        });
                        break;
                    case "Before": case "After": case "Arrow":
                        cell = BothSides(a =>
                        {
                            var change = a == account ? balances?.Account : balances?.Recipient;
                            bool after = c.key == "After", arrow = c.key == "Arrow";
                            string value = change == null ? (arrow ? "" : "—") : arrow ? "→" : Money(Data, after ? change.Value.After : change.Value.Before);
                            var t = CellText(value, after ? Ink : arrow ? Accent : "#68687F", after);
                            t.TextAlignment = arrow ? TextAlignment.Center : TextAlignment.Right;
                            t.ToolTip = change == null ? "Scheduled · not posted" : BalanceText(a, change.Value);
                            return t;
                        });
                        break;
                    case "Actions": cell = Row(Quiet("Edit", () => EntryDialog(e)), Quiet("×", () => DeleteEntry(e))); break;
                    default: cell = CellText(e.Fields.GetValueOrDefault(c.key[7..]) ?? ""); break;
                }
                var wrapper = new Border { Child = cell, Padding = c.key == "Arrow" ? new(0) : new(10, 0, 10, 0) }; Grid.SetColumn(wrapper, i); row.Children.Add(wrapper);
            }
            row.ToolTip = EntryTooltip(e);
            table.Children.Add(new Border { Child = row, BorderBrush = Brush(heat ? color : Line), BorderThickness = new(heat ? 3 : 0, 0, 0, heat ? 0 : 1), CornerRadius = new(heat ? 7 : 0), Margin = new(0, 0, 0, heat ? 5 : 0), Background = heat ? Brush(Tint(hue, .045 + .22 * intensity)) : Brushes.Transparent });
        }
        return table;
    }
}
