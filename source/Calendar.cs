using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using static Penny.UI;

namespace Penny;

public partial class MainWindow
{
    private List<Entry> CalendarEntries(DateTime period) => Ledger.InMonth(Data, period, postedOnly: false).Concat(Ledger.PlannedOccurrences(Data, period)).OrderBy(e => e.Date).ThenByDescending(e => e.Amount).ToList();

    private void Calendar()
    {
        Heading("Calendar", $"{month:MMMM yyyy} · Start date: {Data.TrackingStartDate:dd MMM yyyy} · Hover for details, click a day to open it.",
            Row(Quiet("Monthly overview  ↗", () => Navigate("Overview")), Space(8), Button("Today", () => { month = Ledger.MonthStart(DateTime.Today); Render(); })));
        var items = CalendarEntries(month);
        var posted = items.Where(e => e.Date.Date <= DateTime.Today).ToList();
        var scheduled = items.Where(e => e.Date.Date > DateTime.Today).ToList();
        decimal incoming = posted.Where(e => e.Kind == EntryKind.Income).Sum(e => e.Amount), outgoing = posted.Where(e => e.Kind == EntryKind.Expense).Sum(e => e.Amount);
        decimal plannedIn = scheduled.Where(e => e.Kind == EntryKind.Income).Sum(e => e.Amount), plannedOut = scheduled.Where(e => e.Kind == EntryKind.Expense).Sum(e => e.Amount);
        UIElement Summary(string name, decimal value, decimal planned, string color, string symbol)
        {
            return Card(Stack(Between(Label(name), Text(symbol, 16, color)), Gap(5), Between(Text(Money(Data, value), 22, color, FontWeights.SemiBold), Text($"Planned: {Money(Data, planned)}", 10.5, Muted))), padding: 16, radius: 12);
        }
        body.Children.Add(Columns((Summary("Income posted", incoming, plannedIn, Green, "↙"), 1), (Summary("Expenses posted", outgoing, plannedOut, Red, "↗"), 1), (Summary("Net this month", incoming - outgoing, plannedIn - plannedOut, Accent, "≈"), 1)));
        body.Children.Add(Gap(18));
        var weekdays = new Grid { Margin = new(0, 0, 0, 7) };
        string[] names = ["MON", "TUE", "WED", "THU", "FRI", "SAT", "SUN"];
        for (int i = 0; i < 7; i++)
        {
            weekdays.ColumnDefinitions.Add(new()); var name = Label(names[i]); name.Margin = new(11, 0, 0, 0); Grid.SetColumn(name, i); weekdays.Children.Add(name);
        }
        body.Children.Add(weekdays);
        int offset = ((int)month.DayOfWeek + 6) % 7;
        int weeks = (int)Math.Ceiling((offset + DateTime.DaysInMonth(month.Year, month.Month)) / 7d);
        var grid = new Grid(); for (int i = 0; i < 7; i++) grid.ColumnDefinitions.Add(new());
        for (int i = 0; i < weeks; i++) grid.RowDefinitions.Add(new());
        void ResizeGrid() => grid.Height = Math.Clamp(ActualHeight - 400, weeks * 60d, weeks * 94d);
        ResizeGrid();
        SizeChangedEventHandler resize = (_, _) => ResizeGrid(); SizeChanged += resize;
        grid.Unloaded += (_, _) => SizeChanged -= resize;
        var maxima = new Dictionary<EntryKind, decimal>();
        foreach (var kind in new[] { EntryKind.Income, EntryKind.Expense }) maxima[kind] = Math.Max(1, items.Where(e => e.Kind == kind).Select(e => e.Amount).DefaultIfEmpty(1).Max());
        DateTime first = month.AddDays(-offset);
        for (int i = 0; i < weeks * 7; i++)
        {
            var date = first.AddDays(i); bool current = date.Month == month.Month && date.Year == month.Year, today = date.Date == DateTime.Today;
            bool beforeStart = date.Date < Data.TrackingStartDate.Date, isStart = date.Date == Data.TrackingStartDate.Date;
            bool missing = current && !beforeStart && date.Date <= DateTime.Today && !Ledger.HasFilledDay(Data, date);
            var dayItems = current ? items.Where(e => e.Date.Date == date).ToList() : [];
            decimal spent = dayItems.Where(e => e.Kind == EntryKind.Expense).Sum(e => e.Amount);
            decimal net = dayItems.Where(e => e.Kind == EntryKind.Income).Sum(e => e.Amount) - spent;
            string dayTotal = dayItems.Any(e => e.Kind is EntryKind.Income or EntryKind.Expense)
                ? (net > 0 ? "+" : net < 0 ? "−" : "") + Money(Data, Math.Abs(net)) : "";
            var contents = new Grid(); contents.RowDefinitions.Add(new() { Height = new(22) }); contents.RowDefinitions.Add(new());
            var dayNumber = Text(date.Day.ToString(), 12, today ? "#FFFFFF" : current ? Ink : "#ABABBD", today ? FontWeights.Bold : FontWeights.SemiBold);
            dayNumber.HorizontalAlignment = HorizontalAlignment.Center;
            var dayBadge = new Border { Width = 23, Height = 22, CornerRadius = new(7), Background = today ? Brush(Accent) : Brushes.Transparent, Child = dayNumber, HorizontalAlignment = HorizontalAlignment.Left };
            var totalText = Text(dayTotal, 9, date > DateTime.Today ? Muted : net > 0 ? Green : net < 0 ? Red : Muted, FontWeights.SemiBold);
            totalText.ToolTip = "Daily net · income minus expenses";
            totalText.HorizontalAlignment = HorizontalAlignment.Right; totalText.Margin = new(isStart ? 64 : 24, 0, 0, 0); totalText.TextWrapping = TextWrapping.NoWrap; totalText.TextTrimming = TextTrimming.CharacterEllipsis;
            var dayHeader = new Grid(); dayHeader.Children.Add(totalText); dayHeader.Children.Add(dayBadge); contents.Children.Add(dayHeader);
            if (isStart) { var marker = Text("START", 8, Accent, FontWeights.Bold); marker.HorizontalAlignment = HorizontalAlignment.Left; marker.Margin = new(28, 0, 0, 0); dayHeader.Children.Add(marker); }
            var lines = new StackPanel { Margin = new(0, 4, 0, 0) };
            var chips = new List<Border>();
            foreach (var e in dayItems.Take(2))
            {
                var category = Data.Categories.FirstOrDefault(c => c.Id == e.CategoryId);
                string color = e.Kind == EntryKind.Income ? Green : category?.Color ?? Accent;
                bool heat = Data.AmountColors && e.Kind is EntryKind.Income or EntryKind.Expense;
                double intensity = heat ? Math.Sqrt((double)(e.Amount / maxima[e.Kind])) : 0;
                if (heat) color = e.Kind == EntryKind.Income ? "#168A60" : "#CF4C63";
                string prefix = e.RuleId != null && e.Date.Date > DateTime.Today ? "↻ " : e.Kind == EntryKind.Transfer ? "⇄ " : (category?.Icon ?? "≋") + " ";
                var text = Text(prefix + e.Title, 10, Readable(color), FontWeights.SemiBold); text.TextWrapping = TextWrapping.NoWrap; text.TextTrimming = TextTrimming.CharacterEllipsis;
                var chip = new Border { Child = text, Background = Brush(Tint(color, heat ? .07 + .24 * intensity : .09)), CornerRadius = new(4), Padding = new(4, 2, 4, 2), Margin = new(0, 0, 0, 3) };
                chip.ToolTip = EntryTooltip(e); ToolTipService.SetInitialShowDelay(chip, 150); lines.Children.Add(chip); chips.Add(chip);
            }
            var more = Text("", 9, Muted); lines.Children.Add(more);
            Grid.SetRow(lines, 1); contents.Children.Add(lines);
            var button = new Button { Content = contents, HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch, Padding = new(7), Margin = new(2), FontWeight = FontWeights.Normal,
                Background = Brush(today ? ThemeManager.Current.Soft : missing ? "#FFF7F8" : current ? ThemeManager.Current.Surface : ThemeManager.Current.Field), BorderBrush = Brush(today || isStart ? ThemeManager.Current.AccentLight : missing ? "#E9ABB6" : ThemeManager.Current.Border), BorderThickness = new(today || isStart ? 1.5 : 1), IsEnabled = !beforeStart };
            button.SizeChanged += (_, _) =>
            {
                int visible = button.ActualHeight < 78 ? 1 : 2;
                if (chips.Count == 2) chips[1].Visibility = visible == 1 ? Visibility.Collapsed : Visibility.Visible;
                int hidden = Math.Max(0, dayItems.Count - visible);
                more.Text = $"+ {hidden} more"; more.Visibility = hidden > 0 && button.ActualHeight >= 71 ? Visibility.Visible : Visibility.Collapsed;
            };
            Name(button, $"{date:dd MMMM yyyy}, {dayItems.Count} transactions");
            button.Click += (_, _) =>
            {
                if (!current) { month = Ledger.MonthStart(date); Render(); }
                DayDialog(date);
            };
            button.ToolTip = DayTooltip(date, dayItems); ToolTipService.SetInitialShowDelay(button, 200); ToolTipService.SetShowDuration(button, 25000);
            ToolTipService.SetShowOnDisabled(button, true);
            Grid.SetRow(button, i / 7); Grid.SetColumn(button, i % 7); grid.Children.Add(button);
        }
        body.Children.Add(grid); body.Children.Add(Gap(12));
        body.Children.Add(Text($"{posted.Count} posted · {scheduled.Count} planned / scheduled    ·    ↻ Recurring forecast    ·    Future entries are excluded from posted balances and totals.", 10.5, Muted));
    }

    private string BalanceText(BankAccount account, BalanceChange change) =>
        $"{account.Name}   {Money(Data, change.Before)} → {Money(Data, change.After)}";

    private void AddBalanceDetails(StackPanel panel, Entry entry)
    {
        if (BalancesFor(entry) is not { } balances) return;
        panel.Children.Add(Gap(10));
        panel.Children.Add(Label("Balance before → after"));
        void Add(string id, BalanceChange change)
        {
            panel.Children.Add(Gap(4));
            panel.Children.Add(Text(BalanceText(Data.Accounts.First(a => a.Id == id), change), 12, Ink, FontWeights.SemiBold));
        }
        Add(entry.AccountId, balances.Account);
        if (balances.Recipient is { } recipient) Add(entry.ToAccountId!, recipient);
    }

    private ToolTip EntryTooltip(Entry e)
    {
        var category = Data.Categories.FirstOrDefault(c => c.Id == e.CategoryId);
        var a = Data.Accounts.First(a => a.Id == e.AccountId);
        string status = e.Id.StartsWith("planned:") ? "Recurring forecast" : e.Date.Date > DateTime.Today ? "Scheduled entry" : "Posted";
        var p = Stack(Text(e.Title, 14, Ink, FontWeights.SemiBold), Gap(6), Text($"{e.Date:dd MMM yyyy} · {status}", 11, Muted), Gap(9),
            Text($"{category?.Icon ?? (e.Kind == EntryKind.Transfer ? "⇄" : "≋")}  {category?.Name ?? e.Kind.ToString()} · {Money(Data, e.Amount)}", 13, e.Kind == EntryKind.Income ? Green : e.Kind == EntryKind.Expense ? Red : Accent, FontWeights.SemiBold));
        if (e.Date.Date > DateTime.Today)
            p.Children.Add(Text(a.Name + (e.Kind == EntryKind.Transfer ? " → " + Data.Accounts.First(a => a.Id == e.ToAccountId).Name : ""), 11, Muted));
        else AddBalanceDetails(p, e);
        if (!string.IsNullOrWhiteSpace(e.Notes)) { p.Children.Add(Gap(8)); p.Children.Add(Text(e.Notes, 11)); }
        foreach (var item in e.Items) { p.Children.Add(Gap(5)); p.Children.Add(Text($"{item.Name} · {Number(item.Quantity)} × {Money(Data, item.UnitPrice)} = {Money(Data, item.Total)}", 11)); }
        foreach (var field in Data.CustomColumns.Where(c => !string.IsNullOrWhiteSpace(e.Fields.GetValueOrDefault(c.Id)))) { p.Children.Add(Gap(4)); p.Children.Add(Text(field.Name + ": " + e.Fields[field.Id], 11, Muted)); }
        return new ToolTip { Content = p, MaxWidth = 390, Background = Brush(ThemeManager.Current.Surface), BorderBrush = Brush(ThemeManager.Current.Border), BorderThickness = new(1), Padding = new(16), HasDropShadow = true };
    }
    private ToolTip DayTooltip(DateTime date, List<Entry> entries)
    {
        decimal income = entries.Where(e => e.Kind == EntryKind.Income).Sum(e => e.Amount), spent = entries.Where(e => e.Kind == EntryKind.Expense).Sum(e => e.Amount);
        var p = Stack(Text(date.ToString("dddd, d MMMM yyyy"), 14, Ink, FontWeights.SemiBold), Gap(9), Text($"Income {Money(Data, income)}   ·   Expenses {Money(Data, spent)}", 12), Gap(9));
        if (date.Date == Data.TrackingStartDate.Date) { p.Children.Add(Text("Tracking start date", 11, Accent, FontWeights.SemiBold)); p.Children.Add(Gap(8)); }
        if (date.Date < Data.TrackingStartDate.Date) { p.Children.Add(Text("Before the tracking start date.", 11, Muted)); return new ToolTip { Content = p }; }
        foreach (var e in entries.Take(12))
        {
            string bank = Data.Accounts.First(a => a.Id == e.AccountId).Name;
            p.Children.Add(Text($"{(e.Kind == EntryKind.Income ? "+" : e.Kind == EntryKind.Expense ? "−" : e.Kind == EntryKind.Transfer ? "⇄ " : "≋ ")}{Money(Data, e.Amount)}  {e.Title}\n{bank}{(e.Date.Date > DateTime.Today ? " · scheduled" : "")}", 11, e.Kind == EntryKind.Income ? Green : e.Kind == EntryKind.Expense ? "#AD5A6B" : Muted)); p.Children.Add(Gap(7));
        }
        if (entries.Count > 12) p.Children.Add(Text($"+ {entries.Count - 12} more entries. Click to see all.", 11, Muted));
        if (entries.Count == 0) p.Children.Add(Text("No transactions. Click to add an entry or mark the day complete.", 11, Muted));
        else p.Children.Add(Text("Hover an entry for notes and custom fields. Click this day to see all.", 10, Muted));
        return new ToolTip { Content = p, MaxWidth = 400, Background = Brush(ThemeManager.Current.Surface), BorderBrush = Brush(ThemeManager.Current.Border), BorderThickness = new(1), Padding = new(16), HasDropShadow = true };
    }
    private void DayDialog(DateTime date)
    {
        var entries = CalendarEntries(Ledger.MonthStart(date)).Where(e => e.Date.Date == date.Date).ToList();
        decimal incoming = entries.Where(e => e.Kind == EntryKind.Income).Sum(e => e.Amount), outgoing = entries.Where(e => e.Kind == EntryKind.Expense).Sum(e => e.Amount);
        var f = new FormWindow(this, date.ToString("dddd, d MMMM"), $"Income {Money(Data, incoming)} · Expenses {Money(Data, outgoing)}" + (date.Date > DateTime.Today ? " · planned" : ""), "＋ Add transaction",
            () => Dispatcher.BeginInvoke(() => EntryDialog(initialDate: date)));
        if (date.Date <= DateTime.Today && date.Date >= Data.TrackingStartDate.Date)
        {
            if (Ledger.HasFilledDay(Data, date)) f.Hint("Day complete");
            else { var complete = Button("No expenses / mark day complete", () => { CheckIn(date); f.Close(); }); complete.Margin = new(0, 0, 0, 14); f.Body.Children.Add(complete); }
        }
        if (entries.Count == 0) f.Hint("No entries for this day. Add a dated income, expense or transfer.");
        foreach (var item in entries.OrderBy(e => e.CreatedAt).ThenBy(e => e.Id, StringComparer.Ordinal))
        {
            var e = item; bool forecast = e.Id.StartsWith("planned:");
            var a = Data.Accounts.First(a => a.Id == e.AccountId);
            var c = Data.Categories.FirstOrDefault(c => c.Id == e.CategoryId);
            var detail = Stack(Text($"{c?.Icon ?? (e.Kind == EntryKind.Transfer ? "⇄" : "≋")}  {e.Title}", 14, Ink, FontWeights.SemiBold), Gap(5), Text($"{a.Name} · {c?.Name ?? e.Kind.ToString()}", 11, Muted), Gap(8), Text(Money(Data, e.Amount), 19, e.Kind == EntryKind.Income ? Green : e.Kind == EntryKind.Expense ? Red : Accent, FontWeights.SemiBold));
            AddBalanceDetails(detail, e);
            if (forecast) { detail.Children.Add(Gap(5)); detail.Children.Add(Text("↻  Recurring forecast · not posted yet", 10.5, Accent)); }
            if (!string.IsNullOrWhiteSpace(e.Notes)) { detail.Children.Add(Gap(8)); detail.Children.Add(Text(e.Notes, 11, Muted)); }
            foreach (var line in e.Items) { detail.Children.Add(Gap(5)); detail.Children.Add(Text($"{line.Name} · {Number(line.Quantity)} × {Money(Data, line.UnitPrice)} = {Money(Data, line.Total)}", 11)); }
            foreach (var field in Data.CustomColumns.Where(c => !string.IsNullOrWhiteSpace(e.Fields.GetValueOrDefault(c.Id)))) { detail.Children.Add(Gap(4)); detail.Children.Add(Text(field.Name + ": " + e.Fields[field.Id], 11, Muted)); }
            var edit = Quiet(forecast ? "Edit schedule" : "Edit", () =>
            {
                f.Close(); Dispatcher.BeginInvoke(() => { if (forecast) EntryDialog(rule: Data.Rules.Single(r => r.Id == e.RuleId)); else EntryDialog(e); });
            });
            var card = Card(Between(detail, edit), padding: 16, radius: 10); card.Margin = new(0, 0, 0, 12); f.Body.Children.Add(card);
        }
        f.ShowDialog();
    }
}
