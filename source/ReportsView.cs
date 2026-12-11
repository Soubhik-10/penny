using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using static Penny.UI;

namespace Penny;

public partial class MainWindow
{
    private DateTime? reportFrom, reportTo;
    private string? reportAccount;
    private EntryKind reportKind = EntryKind.Expense;
    private bool reportUnused;
    private DatePicker? reportFromPicker, reportToPicker;
    private StackPanel? reportResults;
    private TextBlock? reportError;
    private Button? reportExport;
    private PeriodStatistics? reportSnapshot;
    private List<CategoryStatistics> reportCategories = [];

    private void ReportMonth()
    {
        reportFrom = month; reportTo = Ledger.MonthEnd(month);
    }
    private void Reports()
    {
        if (reportFrom == null || reportTo == null) ReportMonth();
        if (reportAccount != null && !Data.Accounts.Any(a => a.Id == reportAccount)) reportAccount = null;
        reportExport = Button("Export summary CSV  ↗", ExportReport);
        Heading("Category summary", "Posted income and spending for a selected period.", reportExport);
        reportFromPicker = new DatePicker { SelectedDate = reportFrom, SelectedDateFormat = DatePickerFormat.Short };
        reportToPicker = new DatePicker { SelectedDate = reportTo, SelectedDateFormat = DatePickerFormat.Short };
        Name(reportFromPicker, "Report start date"); Name(reportToPicker, "Report end date");
        var accounts = new ComboBox { ItemsSource = new[] { "Both accounts" }.Concat(Data.Accounts.Select(a => a.Name)).ToList() };
        accounts.SelectedIndex = reportAccount == null ? 0 : Math.Max(0, Data.Accounts.FindIndex(a => a.Id == reportAccount) + 1); Name(accounts, "Report account");
        var type = new ComboBox { ItemsSource = new[] { "Expense categories", "Income categories" }, SelectedIndex = reportKind == EntryKind.Expense ? 0 : 1 }; Name(type, "Report category type");
        UIElement Field(string label, UIElement control) => Stack(Label(label), Gap(7), control);
        var filters = Columns((Field("From (inclusive)", reportFromPicker), 1), (Field("To (inclusive)", reportToPicker), 1), (Field("Account", accounts), 1.1), (Field("Category table", type), 1.1));
        var presets = new WrapPanel();
        void Preset(string label, Func<(DateTime from, DateTime to)> dates)
        {
            var b = Quiet(label, () => { var selected = dates(); reportFromPicker.SelectedDate = selected.from; reportToPicker.SelectedDate = selected.to; UpdateReport(); });
            b.Margin = new(0, 0, 7, 0); presets.Children.Add(b);
        }
        Preset("This month", () => (Ledger.MonthStart(DateTime.Today), DateTime.Today));
        Preset("Last month", () => (Ledger.MonthStart(DateTime.Today).AddMonths(-1), Ledger.MonthStart(DateTime.Today).AddDays(-1)));
        Preset("Last 7 days", () => (DateTime.Today.AddDays(-6), DateTime.Today));
        Preset("Last 30 days", () => (DateTime.Today.AddDays(-29), DateTime.Today));
        Preset("This year", () => (new(DateTime.Today.Year, 1, 1), DateTime.Today));
        Preset("All tracked", () => (Data.TrackingStartDate.Date, DateTime.Today));
        var apply = Button("Apply range", UpdateReport, true); Name(apply, "Apply report range");
        var unused = new CheckBox { Content = "Show unused categories", IsChecked = reportUnused, VerticalAlignment = VerticalAlignment.Center }; Name(unused, "Show unused report categories");
        var options = Between(unused, apply);
        body.Children.Add(Card(Stack(filters, Gap(12), presets, Gap(9), options), padding: 18));
        reportError = Text("", 12, Red); reportError.Margin = new(0, 12, 0, 0); reportError.Visibility = Visibility.Collapsed; body.Children.Add(reportError);
        reportResults = new StackPanel { Margin = new(0, 21, 0, 0) }; body.Children.Add(reportResults);
        accounts.SelectionChanged += (_, _) => { reportAccount = accounts.SelectedIndex <= 0 ? null : Data.Accounts[accounts.SelectedIndex - 1].Id; UpdateReport(); };
        type.SelectionChanged += (_, _) => { reportKind = type.SelectedIndex == 1 ? EntryKind.Income : EntryKind.Expense; UpdateReport(); };
        unused.Checked += (_, _) => { reportUnused = true; UpdateReport(); }; unused.Unchecked += (_, _) => { reportUnused = false; UpdateReport(); };
        UpdateReport();
    }

    private void UpdateReport()
    {
        if (reportResults == null || reportFromPicker == null || reportToPicker == null || reportError == null || reportExport == null) return;
        reportResults.Children.Clear(); reportCategories = []; reportSnapshot = null; reportExport.IsEnabled = false;
        try
        {
            var from = reportFromPicker.SelectedDate ?? throw new InvalidDataException("Choose a report start date.");
            var to = reportToPicker.SelectedDate ?? throw new InvalidDataException("Choose a report end date.");
            var stats = Reporting.Create(Data, from, to, reportAccount);
            reportSnapshot = stats; reportFrom = from.Date; reportTo = to.Date;
            reportCategories = stats.Categories(Data, reportKind, reportUnused);
            reportError.Visibility = Visibility.Collapsed; reportExport.IsEnabled = reportCategories.Count > 0;
            string account = reportAccount == null ? "Both accounts" : Data.Accounts.Single(a => a.Id == reportAccount).Name;
            reportResults.Children.Add(Text($"{from:dd MMM yyyy} – {to:dd MMM yyyy} · {account}", 13, Ink, FontWeights.SemiBold));
            reportResults.Children.Add(Gap(13));
            reportResults.Children.Add(Columns((Metric("Posted expenses", stats.Expenses, "↗", $"{stats.ExpenseCount} expense {(stats.ExpenseCount == 1 ? "entry" : "entries")}", Red), 1),
                (Metric("Posted income", stats.Income, "↙", $"{stats.IncomeCount} income {(stats.IncomeCount == 1 ? "entry" : "entries")}", Green), 1),
                (Metric("Income − expenses", stats.Net, "≈", "Opening balances & transfers excluded", Accent), 1)));
            reportResults.Children.Add(Gap(16));
            string coverage = stats.Days == 0 ? "This range has no tracked, posted days." : $"Tracked period: {stats.EffectiveFrom:dd MMM yyyy} – {stats.EffectiveTo:dd MMM yyyy} · {stats.Days} calendar day{(stats.Days == 1 ? "" : "s")}";
            reportResults.Children.Add(Between(Text(coverage, 11, Muted), Text($"Average recorded spending / day: {Money(Data, decimal.Round(stats.DailyExpense, 2, MidpointRounding.AwayFromZero))}", 11, Ink, FontWeights.SemiBold)));
            reportResults.Children.Add(Gap(20));
            int active = reportCategories.Count(c => c.Count > 0);
            var table = Stack(Between(Text(reportKind == EntryKind.Income ? "Income by category" : "Expenses by category", 17, Ink, FontWeights.SemiBold), Text($"{active} active {(active == 1 ? "category" : "categories")}", 11, Muted)), Gap(14));
            if (reportCategories.Count == 0)
                table.Children.Add(Empty(stats.Days == 0 ? "Outside the tracked period" : "No matching entries", stats.Days == 0 ? $"Tracking starts {Data.TrackingStartDate:dd MMM yyyy}. Future entries are excluded." : "Change the dates, account or category type."));
            else
            {
                table.Children.Add(ReportTableHeader());
                decimal maximum = Math.Max(1, reportCategories.Max(c => c.Total));
                foreach (var category in reportCategories) table.Children.Add(ReportCategoryRow(stats, category, maximum));
            }
            reportResults.Children.Add(Card(table)); reportResults.Children.Add(Gap(14));
            reportResults.Children.Add(Text("Click a category for its transactions and item breakdown. Shares use the selected category type's total. Daily averages include zero-spend days within the tracked period. Figures reflect recorded entries; future entries, transfers and balance corrections are excluded.", 11, Muted));
        }
        catch (InvalidDataException ex) { reportError.Text = ex.Message; reportError.Visibility = Visibility.Visible; }
    }

    private static Grid ReportGrid()
    {
        var grid = new Grid(); grid.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star), MinWidth = 180 });
        foreach (double width in new[] { 145d, 72, 65, 120 }) grid.ColumnDefinitions.Add(new() { Width = new(width) });
        return grid;
    }
    private static void ReportCell(Grid grid, UIElement element, int column, bool right = false)
    {
        var border = new Border { Child = element, Padding = new(8, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
        if (right && element is FrameworkElement f) f.HorizontalAlignment = HorizontalAlignment.Right;
        Grid.SetColumn(border, column); grid.Children.Add(border);
    }
    private UIElement ReportTableHeader()
    {
        var grid = ReportGrid(); grid.MinHeight = 34;
        string[] labels = ["Category", "Total", "Share", "Entries", "Avg / entry"];
        for (int i = 0; i < labels.Length; i++) ReportCell(grid, Label(labels[i]), i, i > 0);
        return new Border { Child = grid, Background = Brush(ThemeManager.Current.Field), CornerRadius = new(6), Margin = new(0, 0, 0, 7) };
    }
    private UIElement ReportCategoryRow(PeriodStatistics stats, CategoryStatistics summary, decimal maximum)
    {
        var c = summary.Category; var grid = ReportGrid(); grid.MinHeight = 76;
        string color = Data.AmountColors ? Tint(c.IsIncome ? "#168A60" : "#CF4C63", .45 + .55 * Math.Sqrt((double)(summary.Total / maximum))) : c.Color;
        var categoryName = Text(c.Name, 12.5, Ink, FontWeights.SemiBold); categoryName.TextWrapping = TextWrapping.NoWrap; categoryName.TextTrimming = TextTrimming.CharacterEllipsis;
        var nameGrid = new Grid(); nameGrid.ColumnDefinitions.Add(new() { Width = new(43) }); nameGrid.ColumnDefinitions.Add(new());
        var badge = Badge(c.Icon, color, 32); badge.HorizontalAlignment = HorizontalAlignment.Left; nameGrid.Children.Add(badge); Grid.SetColumn(categoryName, 1); nameGrid.Children.Add(categoryName);
        decimal total = reportKind == EntryKind.Income ? stats.Income : stats.Expenses;
        var name = Button("", () => ReportDetails(stats, summary)); name.Content = Stack(nameGrid, Progress(summary.Total, total, color, 4));
        name.Padding = new(0); name.Background = Brushes.Transparent; name.BorderThickness = new(0); name.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        Name(name, "Report details: " + c.Name); name.ToolTip = "Show matching transactions and purchase items";
        ReportCell(grid, name, 0);
        ReportCell(grid, Text(Money(Data, summary.Total), 14, c.IsIncome ? Green : Readable(color), FontWeights.SemiBold), 1, true);
        ReportCell(grid, Text(summary.Share.ToString("0.#", CultureInfo.InvariantCulture) + "%", 12, Muted), 2, true);
        ReportCell(grid, Text(summary.Count.ToString(), 12, Muted), 3, true);
        ReportCell(grid, Text(Money(Data, decimal.Round(summary.Average, 2, MidpointRounding.AwayFromZero)), 12, Ink), 4, true);
        return new Border { Child = grid, BorderBrush = Brush(Line), BorderThickness = new(0, 0, 0, 1) };
    }

    private void ReportDetails(PeriodStatistics period, CategoryStatistics summary)
    {
        var f = new FormWindow(this, summary.Category.Name, $"{period.From:dd MMM yyyy} – {period.To:dd MMM yyyy} · {summary.Count} {(summary.Count == 1 ? "entry" : "entries")}", "Close", () => { }, readOnly: true);
        var color = summary.Category.IsIncome ? Green : Red;
        f.Body.Children.Add(Text(Money(Data, summary.Total), 28, color, FontWeights.SemiBold));
        f.Body.Children.Add(Gap(8));
        f.Hint($"{summary.Share:0.#}% of {(summary.Category.IsIncome ? "income" : "spending")} · Average {Money(Data, decimal.Round(summary.Average, 2, MidpointRounding.AwayFromZero))} / entry");
        if (summary.Count > 0) f.Hint($"Smallest {Money(Data, summary.Smallest)} · Largest {Money(Data, summary.Largest)}");
        var items = summary.Items();
        if (items.Count > 0)
        {
            f.Body.Children.Add(Label("Purchase items")); f.Body.Children.Add(Gap(8));
            foreach (var item in items)
            {
                f.Body.Children.Add(Between(Stack(Text(item.Name, 12, Ink, FontWeights.SemiBold), Gap(3), Text("Quantity: " + Number(item.Quantity), 10.5, Muted)), Text(Money(Data, item.Total), 13, Ink, FontWeights.SemiBold)));
                f.Body.Children.Add(Gap(12));
            }
            decimal other = summary.Total - items.Sum(i => i.Total);
            if (other > 0) f.Hint("Entries without an item breakdown: " + Money(Data, other));
            f.Body.Children.Add(Divider());
        }
        f.Body.Children.Add(Label("Transactions")); f.Body.Children.Add(Gap(7));
        foreach (var entry in summary.Entries)
        {
            var bank = Data.Accounts.Single(a => a.Id == entry.AccountId);
            var row = Between(Stack(Text(entry.Title, 12, Ink, FontWeights.SemiBold), Gap(4), Text($"{entry.Date:dd MMM yyyy} · {bank.Name}", 10.5, Muted)), Text(Money(Data, entry.Amount), 13, color, FontWeights.SemiBold));
            row.ToolTip = EntryTooltip(entry); row.Margin = new(0, 8, 0, 8); f.Body.Children.Add(row); f.Body.Children.Add(Divider());
        }
        if (summary.Count == 0) f.Hint("No entries for this category in the selected period.");
        f.ShowDialog();
    }

    private void ExportReport()
    {
        if (reportSnapshot == null || reportCategories.Count == 0) return;
        var p = reportSnapshot;
        var picker = new SaveFileDialog { Title = "Export category summary", Filter = "CSV file (*.csv)|*.csv", FileName = $"Penny-categories-{p.From:yyyy-MM-dd}-to-{p.To:yyyy-MM-dd}.csv", AddExtension = true };
        if (picker.ShowDialog(this) != true) return;
        string path = Path.GetFullPath(picker.FileName);
        if (path.Equals(Path.GetFullPath(store.FilePath), StringComparison.OrdinalIgnoreCase) || path.Equals(Path.GetFullPath(store.FilePath + ".bak"), StringComparison.OrdinalIgnoreCase))
        { MessageBox.Show("Choose a separate CSV file for the export.", "Export summary"); return; }
        static string Cell(string value)
        {
            if (value.TrimStart().StartsWith('=') || value.TrimStart().StartsWith('+') || value.TrimStart().StartsWith('-') || value.TrimStart().StartsWith('@')) value = "'" + value;
            return "\"" + value.Replace("\"", "\"\"") + "\"";
        }
        string NumberCell(decimal amount) => decimal.Round(amount, 2, MidpointRounding.AwayFromZero).ToString("0.##", CultureInfo.InvariantCulture);
        string account = p.AccountId == null ? "Both accounts" : Data.Accounts.Single(a => a.Id == p.AccountId).Name;
        var lines = new List<string> { "Requested from,Requested to,Posted from,Posted through,Tracked days,Account,Currency,Type,Category,Total,Share (%),Entry count,Average per entry,Smallest,Largest" };
        foreach (var c in reportCategories)
            lines.Add(string.Join(",", p.From.ToString("yyyy-MM-dd"), p.To.ToString("yyyy-MM-dd"), p.Days == 0 ? "" : p.EffectiveFrom.ToString("yyyy-MM-dd"), p.Days == 0 ? "" : p.EffectiveTo.ToString("yyyy-MM-dd"), p.Days.ToString(), Cell(account), Data.Currency, reportKind.ToString(), Cell(c.Category.Name), NumberCell(c.Total), NumberCell(c.Share), c.Count.ToString(), NumberCell(c.Average), NumberCell(c.Smallest), NumberCell(c.Largest)));
        File.WriteAllLines(path, lines, new UTF8Encoding(true)); Notify("Category summary exported");
    }
}
