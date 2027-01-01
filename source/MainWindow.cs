using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using static Penny.UI;

namespace Penny;

public partial class MainWindow : Window
{
    private readonly Store store;
    public BudgetData Data { get; private set; }
    private readonly bool demo;
    private DateTime month = Ledger.MonthStart(DateTime.Today);
    private string page = "Overview";
    private readonly StackPanel body = new();
    private readonly StackPanel navigation = new();
    private readonly ScrollViewer scroller;
    private readonly TextBlock breadcrumb = Text("", 13, Muted);
    private readonly Button monthButton;
    private readonly Border monthPicker;
    private readonly Button colourModeButton;
    private readonly Border toast;
    private readonly TextBlock toastText = Text("", 12, "#FFFFFF");
    private readonly Button undoButton;
    private Action? undo;
    private readonly DispatcherTimer toastTimer = new() { Interval = TimeSpan.FromSeconds(7) };
    private readonly DispatcherTimer recurringTimer = new() { Interval = TimeSpan.FromMinutes(1) };
    private DateTime lastRefreshDay = DateTime.Today;
    private StackPanel? ledgerRows;
    private TextBox? searchBox;
    private ComboBox? accountFilter, kindFilter;
    private string query = "", accountId = "All accounts", kindName = "All types";
    private List<Entry> visibleEntries = [];
    private Dictionary<string, EntryBalances>? postedBalances;
    private EntryBalances? BalancesFor(Entry entry) =>
        (postedBalances ??= Ledger.PostedBalances(Data, DateTime.Today)).GetValueOrDefault(entry.Id);

    public MainWindow(Store store, BudgetData data, bool demo)
    {
        Style = (Style)Application.Current.FindResource(typeof(Window));
        this.store = store; Data = data; this.demo = demo;
        Title = demo ? "Penny · Preview data" : "Penny";
        Width = 1440; Height = 960; MinWidth = 1060; MinHeight = 720;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        var root = new Grid(); root.ColumnDefinitions.Add(new() { Width = new(202) }); root.ColumnDefinitions.Add(new());
        var sidebar = new Grid(); sidebar.SetResourceReference(Panel.BackgroundProperty, "ThemeSidebar");
        sidebar.RowDefinitions.Add(new() { Height = GridLength.Auto }); sidebar.RowDefinitions.Add(new());
        var logoMark = new Border { Width = 36, Height = 36, CornerRadius = new(12), Child = Text("p", 29, "#FFFFFF", FontWeights.Bold), Padding = new(9, 0, 0, 3) }; logoMark.SetResourceReference(Border.BackgroundProperty, "ThemeLogo");
        var logo = Row(logoMark, Space(11), Text("penny", 28, "#FFFFFF", FontWeights.Bold));
        var logoBlock = Stack(logo); logoBlock.Margin = new(25, 32, 10, 32);
        sidebar.Children.Add(logoBlock);
        navigation.Margin = new(13, 0, 13, 0);
        var navScroll = new ScrollViewer { Content = navigation, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        Grid.SetRow(navScroll, 1); sidebar.Children.Add(navScroll);
        root.Children.Add(sidebar);
        var main = new Grid(); main.RowDefinitions.Add(new() { Height = new(83) }); main.RowDefinitions.Add(new());
        Grid.SetColumn(main, 1); root.Children.Add(main);
        var toolbar = new DockPanel { Margin = new(30, 0, 30, 0), LastChildFill = true };
        var controls = Row();
        colourModeButton = Button("", () => Commit(() => Data.AmountColors = !Data.AmountColors, "Colour mode updated"));
        colourModeButton.FontSize = 11; colourModeButton.Padding = new(12, 11, 12, 11);
        colourModeButton.ToolTip = "Switch between category colours and an amount-based income / expense heatmap";
        controls.Children.Add(colourModeButton); controls.Children.Add(Space(12));
        var prev = Quiet("‹", () => ChangeMonth(-1)); prev.FontSize = 23; prev.ToolTip = "Previous month · Ctrl+Left";
        var next = Quiet("›", () => ChangeMonth(1)); next.FontSize = 23; next.ToolTip = "Next month · Ctrl+Right";
        monthButton = Quiet("", MonthDialog); monthButton.Foreground = Brush(Ink); monthButton.MinWidth = 140;
        monthPicker = Card(Row(prev, monthButton, next), "#FFFFFF", 1, 9);
        var add = Button("＋  Add transaction", () => EntryDialog(), true); add.ToolTip = "Add a transaction · Ctrl+N";
        controls.Children.Add(monthPicker); controls.Children.Add(Space(14)); controls.Children.Add(add);
        DockPanel.SetDock(controls, Dock.Right); toolbar.Children.Add(controls); toolbar.Children.Add(breadcrumb); main.Children.Add(toolbar);
        scroller = new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        body.Margin = new(30, 7, 30, 32); Grid.SetRow(scroller, 1); main.Children.Add(scroller);
        undoButton = Quiet("Undo", () => { if (undo == null) return; var action = undo; undo = null; Commit(action, "Deletion undone"); }); undoButton.SetResourceReference(Control.ForegroundProperty, "ThemeOnAccentMuted"); undoButton.Visibility = Visibility.Collapsed;
        toast = new Border { CornerRadius = new(10), Padding = new(18, 12, 12, 12), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new(0, 0, 0, 24), Child = Row(Text("✓", 16, "#ACDFCA"), Space(10), toastText, Space(12), undoButton), Visibility = Visibility.Collapsed };
        toast.SetResourceReference(Border.BackgroundProperty, "ThemeSidebar"); Grid.SetColumn(toast, 1); Panel.SetZIndex(toast, 10); root.Children.Add(toast);
        toastTimer.Tick += (_, _) => { toast.Visibility = Visibility.Collapsed; toastTimer.Stop(); undo = null; };
        recurringTimer.Tick += (_, _) => CheckRecurring(); recurringTimer.Start();
        Activated += (_, _) => CheckRecurring(); Closed += (_, _) => { recurringTimer.Stop(); toastTimer.Stop(); };
        PreviewKeyDown += Shortcuts;
        Content = root; Render();
    }

    private void Shortcuts(object sender, KeyEventArgs e)
    {
        if ((Keyboard.Modifiers & ModifierKeys.Control) == 0) return;
        if (e.Key == Key.N) { e.Handled = true; EntryDialog(); }
        else if (e.Key == Key.T) { e.Handled = true; EntryDialog(initialKind: EntryKind.Transfer); }
        else if (e.Key == Key.F) { e.Handled = true; page = "Transactions"; Render(); searchBox?.Focus(); }
        else if (e.Key == Key.Left) { e.Handled = true; ChangeMonth(-1); }
        else if (e.Key == Key.Right) { e.Handled = true; ChangeMonth(1); }
    }
    private void CheckRecurring()
    {
        try
        {
            if (lastRefreshDay != DateTime.Today)
            {
                if (month == Ledger.MonthStart(lastRefreshDay)) month = Ledger.MonthStart(DateTime.Today);
                lastRefreshDay = DateTime.Today; Render();
            }
            if (!Data.Rules.Any(r => r.Enabled && r.NextDate <= DateTime.Today && (r.EndDate == null || r.NextDate <= r.EndDate))) return;
            int count = 0; Commit(() => count = Ledger.PostDue(Data, DateTime.Today), "Recurring ledger updated");
            if (count > 0) Notify($"{count} recurring transaction{(count == 1 ? "" : "s")} added");
        }
        catch (Exception ex) { recurringTimer.Stop(); MessageBox.Show("A recurring item needs attention.\n\n" + ex.Message, "Penny"); }
    }
    private void Commit(Action change, string message)
    {
        var previous = Store.Clone(Data);
        try { change(); store.Save(Data); }
        catch { Data = previous; throw; }
        Render(); Notify(message);
    }
    private void Notify(string message, Action? undoAction = null)
    {
        undo = undoAction; toastText.Text = message; undoButton.Visibility = undo == null ? Visibility.Collapsed : Visibility.Visible;
        toast.Visibility = Visibility.Visible; toastTimer.Stop(); toastTimer.Start();
    }
    private void Navigate(string target) { page = target; Render(); scroller.ScrollToTop(); }
    private void ChangeMonth(int delta)
    {
        var next = month.AddMonths(delta); if (next.Year < 1900 || next.Year > 2200) return;
        month = next; if (page == "Reports") ReportMonth(); Render();
    }
    private void MonthDialog()
    {
        FormWindow f = null!; DatePicker picker = null!;
        f = new(this, "Jump to a month", "Pick any date in the month you want to see.", "View month", () =>
        {
            var date = picker.SelectedDate ?? throw new InvalidDataException("Choose a valid date.");
            if (date.Year < 1900 || date.Year > 2200) throw new InvalidDataException("Choose a year between 1900 and 2200.");
            month = Ledger.MonthStart(date); if (page == "Reports") ReportMonth(); Render();
        });
        picker = f.Date("Month", month); f.ShowDialog();
    }

    private void Render()
    {
        if (ThemeManager.Current.Name != Data.Theme) ThemeManager.Apply(Data.Theme);
        breadcrumb.Text = page + (demo ? "   ·   PREVIEW DATA" : ""); monthButton.Content = month.ToString("MMMM yyyy");
        monthPicker.Visibility = page == "Reports" ? Visibility.Collapsed : Visibility.Visible;
        colourModeButton.Content = Data.AmountColors ? "◉  Amount heatmap" : "◉  Category colours";
        colourModeButton.Foreground = Brush(Data.AmountColors ? Green : Accent);
        navigation.Children.Clear();
        (string name, string icon)[] links = [("Overview", "◫"), ("Transactions", "⇄"), ("Calendar", "▦"), ("Reports", "▥"), ("Budgets", "◉"), ("Recurring", "↻"), ("Savings goals", "⚑"), ("Categories", "▤"), ("Settings", "⚙")];
        foreach (var (name, icon) in links)
        {
            if (name == "Categories") navigation.Children.Add(Gap(28));
            var content = Row(Text(icon, 19, page == name ? ThemeManager.Current.SidebarIcon : ThemeManager.Current.SidebarText), Space(14), Text(name, 13, page == name ? "#FFFFFF" : ThemeManager.Current.SidebarText, page == name ? FontWeights.SemiBold : FontWeights.Normal));
            var button = new Button { Content = content, HorizontalContentAlignment = HorizontalAlignment.Left, Padding = new(17, 13, 17, 13), Margin = new(0, 0, 0, 5), BorderThickness = new(0), Background = page == name ? Brush(ThemeManager.Current.SidebarSelected) : Brushes.Transparent };
            Name(button, name); button.Click += (_, _) => Navigate(name); navigation.Children.Add(button);
        }
        body.Children.Clear(); ledgerRows = null; searchBox = null; postedBalances = null;
        switch (page)
        {
            case "Overview": Overview(); break;
            case "Transactions": Transactions(); break;
            case "Calendar": Calendar(); break;
            case "Reports": Reports(); break;
            case "Budgets": Budgets(); break;
            case "Recurring": Recurring(); break;
            case "Savings goals": Goals(); break;
            case "Categories": Categories(); break;
            case "Settings": Settings(); break;
        }
    }

    private void Heading(string title, string subtitle, UIElement? action = null)
    {
        var titleStack = Stack(Text(title, 29, Ink, FontWeights.SemiBold), Gap(7), Text(subtitle, 12.5, Muted));
        body.Children.Add(action == null ? titleStack : Between(titleStack, action)); body.Children.Add(Gap(25));
    }
    private void Section(string title, string? caption = null, UIElement? action = null)
    {
        UIElement s = caption == null ? Label(title) : Stack(Label(title), Gap(5), Text(caption, 12, Muted));
        body.Children.Add(action == null ? s : Between(s, action)); body.Children.Add(Gap(12));
    }
    private UIElement Metric(string label, decimal value, string icon, string caption, string color = Green)
    {
        var header = Between(Label(label), Badge(icon, color, 34));
        return Card(Stack(header, Gap(9), Text(Money(Data, value), 29, color, FontWeights.SemiBold), Gap(9), Text(caption, 11, Muted)));
    }
    private void Overview()
    {
        Heading("Overview", $"{month:MMMM yyyy} · Tracking starts {Data.TrackingStartDate:dd MMM yyyy}", TodayStatus());
        var cutoff = Ledger.MonthEnd(month) < DateTime.Today ? Ledger.MonthEnd(month) : DateTime.Today;
        var entries = Ledger.InMonth(Data, month);
        decimal income = entries.Where(e => e.Kind == EntryKind.Income).Sum(e => e.Amount), spend = entries.Where(e => e.Kind == EntryKind.Expense).Sum(e => e.Amount);
        var total = Ledger.Total(Data, cutoff);
        var hero = Card(Stack(Between(Text("TOTAL BALANCE", 10.5, ThemeManager.Current.OnAccentMuted, FontWeights.SemiBold), Text("◈", 25, ThemeManager.Current.OnAccentMuted)), Gap(11), Text(Money(Data, total), 34, "#FFFFFF", FontWeights.SemiBold), Gap(12), Text($"Both accounts · as of {cutoff:dd MMM yyyy}", 11, ThemeManager.Current.OnAccentMuted)), Accent);
        body.Children.Add(Columns((hero, 1.2), (Metric("Income this month", income, "↙", "Salary + other income", Green), 1), (Metric("Spent this month", spend, "↗", "Transfers & corrections excluded", Red), 1)));
        body.Children.Add(Gap(24));
        Section("Accounts", action: Quiet("⇄  Transfer money", () => EntryDialog(initialKind: EntryKind.Transfer)));
        body.Children.Add(Columns((AccountCard(Data.Accounts[0], cutoff), 1), (AccountCard(Data.Accounts[1], cutoff), 1)));
        body.Children.Add(Gap(22));
        if (Data.Presets.Count > 0) { body.Children.Add(FrequentPurchases()); body.Children.Add(Gap(22)); }
        if (Data.Entries.Count == 0)
        {
            var welcome = Stack(Text("Set up accounts", 20, Ink, FontWeights.SemiBold), Gap(7), Text("Enter an opening balance and date for each bank account before recording transactions.", 12, "#706B88"), Gap(15),
                Row(Button("Set up account 1", () => AccountDialog(Data.Accounts[0]), true), Space(10), Button("Set up account 2", () => AccountDialog(Data.Accounts[1])), Space(10), Quiet("💼  Add salary", Salary)));
            body.Children.Add(Card(welcome, ThemeManager.Current.Soft)); body.Children.Add(Gap(22));
        }
        var flow = Card(Stack(Between(Text("Cash flow", 16, Ink, FontWeights.SemiBold), Row(Pill("●  Income", Green, "#E9F5F0"), Space(7), Pill("●  Spending", Red, "#FBEFF1"))), Gap(3), Text("Last six months", 11, Muted), Gap(8), new CashFlowChart(Data, month) { Height = 165 }));
        var spending = Card(SpendingBreakdown());
        var recent = Stack(Between(Text("Recent activity", 16, Ink, FontWeights.SemiBold), Quiet("View all  →", () => Navigate("Transactions"))), Gap(9));
        foreach (var e in entries.Take(4)) recent.Children.Add(EntryRow(e, compact: true));
        if (entries.Count == 0) recent.Children.Add(Empty("No activity yet", "Your first transaction will appear here."));
        var upcoming = Stack(Between(Text("Coming up", 16, Ink, FontWeights.SemiBold), Quiet("Manage  →", () => Navigate("Recurring"))), Gap(9));
        var upcomingRules = Data.Rules.Where(r => r.Enabled && (r.EndDate == null || r.NextDate <= r.EndDate)).OrderBy(r => r.NextDate).Take(3).ToList();
        foreach (var r in upcomingRules) upcoming.Children.Add(UpcomingRow(r));
        if (upcomingRules.Count == 0) upcoming.Children.Add(Empty("No recurring transactions", "Add a salary, expense or transfer schedule.", "＋  Add recurring", () => EntryDialog(schedule: true)));
        body.Children.Add(Columns((Stack(flow, Gap(23), Card(recent)), 1.3), (Stack(spending, Gap(23), Card(upcoming)), 1)));
        body.Children.Add(Gap(18));
        var net = income - spend;
        body.Children.Add(Text($"{(net >= 0 ? "↗" : "↘")}  Net this month: {Money(Data, net)}     ·     Entries after today are scheduled and don't affect posted balances.", 11, Muted));
    }

    private UIElement AccountCard(BankAccount a, DateTime cutoff)
    {
        decimal balance = Ledger.Balance(Data, a, cutoff), carry = Ledger.CarryIn(Data, a, month);
        string carryText = a.OpeningDate > Ledger.MonthEnd(month) ? "Account not started in this month" : $"Carried in / opening: {Money(Data, carry)}";
        var accountName = Stack(Text(a.Name, 15, Ink, FontWeights.SemiBold), Gap(4), Text(a.Bank, 11, Muted));
        var top = Between(Row(Badge(a.IsSalaryAccount ? "💼" : "▤", a.Color), Space(12), accountName), Quiet("Edit", () => AccountDialog(a)));
        var amount = Text(Money(Data, balance), 26, a.Color, FontWeights.SemiBold);
        return Card(Stack(top, Gap(15), Between(amount, Quiet("Reconcile  ↗", () => ReconcileDialog(a))), Gap(7), Text(carryText, 11, Muted)), padding: 20);
    }
    private UIElement SpendingBreakdown()
    {
        var period = Reporting.Create(Data, month, Ledger.MonthEnd(month));
        var categories = period.Categories(Data, EntryKind.Expense);
        var total = period.Expenses;
        var p = Stack(Text("Spending by category", 16, Ink, FontWeights.SemiBold), Gap(3), Text("Both accounts", 11, Muted), Gap(9));
        if (categories.Count == 0)
        {
            p.Children.Add(Empty("No expenses", "Expenses for the selected month appear here.")); return p;
        }
        foreach (var summary in categories)
        {
            var c = summary.Category;
            var amount = Money(Data, summary.Total);
            var values = Row(Text($"{summary.Share:0.#}%", 11, Muted), Space(10), Text(amount, 12, Ink, FontWeights.SemiBold));
            var progress = Progress(summary.Total, total, c.Color, 5);
            progress.Margin = new(0, 5, 0, 0);
            var row = Quiet("", () => ReportDetails(period, summary));
            row.Content = Stack(Between(Text($"{c.Icon}  {c.Name}", 12, Ink), values), progress);
            row.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            row.Padding = new(0, 6, 0, 6);
            row.ToolTip = "Show transactions and purchase items";
            Name(row, $"Spending details: {c.Name}, {amount}");
            p.Children.Add(row);
        }
        return p;
    }
    private UIElement Empty(string title, string caption, string? label = null, Action? action = null)
    {
        var p = Stack(Text(title, 15, "#73718D", FontWeights.SemiBold), Gap(6), Text(caption, 12, Muted));
        p.Margin = new(0, 24, 0, 22);
        if (label != null && action != null) { p.Children.Add(Gap(10)); var b = Quiet(label, action); b.HorizontalAlignment = HorizontalAlignment.Left; p.Children.Add(b); }
        return p;
    }
    private void Salary() => EntryDialog(initialKind: EntryKind.Income, initialCategory: Data.Categories.FirstOrDefault(c => c.IsIncome && c.Name == "Salary")?.Id);
    private UIElement UpcomingRow(RecurringRule r)
    {
        var category = Data.Categories.FirstOrDefault(c => c.Id == r.CategoryId);
        var info = Stack(Text(r.Title, 12, Ink, FontWeights.SemiBold), Gap(4), Text($"{r.NextDate:dd MMM} · {r.Frequency.ToString().ToLowerInvariant()}", 10.5, Muted));
        var amount = Text((r.Kind == EntryKind.Income ? "+" : r.Kind == EntryKind.Transfer ? "⇄ " : "−") + Money(Data, r.Amount), 12, r.Kind == EntryKind.Income ? Green : Ink, FontWeights.SemiBold);
        var row = Between(Row(Badge(category?.Icon ?? "⇄", category?.Color ?? Accent, 33), Space(10), info), amount);
        row.Margin = new(0, 8, 0, 8); return row;
    }

    private UIElement EntryRow(Entry e, bool compact = false)
    {
        var category = Data.Categories.FirstOrDefault(c => c.Id == e.CategoryId);
        var a = Data.Accounts.First(x => x.Id == e.AccountId);
        string color = e.Kind == EntryKind.Income ? Green : e.Kind == EntryKind.Adjustment ? "#9397AB" : category?.Color ?? Accent;
        double heat = 0;
        bool heatEligible = Data.AmountColors && e.Kind is EntryKind.Income or EntryKind.Expense;
        if (heatEligible)
        {
            var maximum = Ledger.InMonth(Data, month, postedOnly: false).Where(x => x.Kind == e.Kind).Select(x => x.Amount).DefaultIfEmpty(1).Max();
            heat = Math.Sqrt((double)(e.Amount / Math.Max(1, maximum)));
            color = Tint(e.Kind == EntryKind.Income ? "#168A60" : "#CF4C63", .4 + .6 * heat);
        }
        string icon = e.Kind == EntryKind.Transfer ? "⇄" : e.Kind == EntryKind.Adjustment ? "≋" : category?.Icon ?? "✦";
        bool future = e.Date.Date > DateTime.Today;
        string amount = (e.Kind == EntryKind.Expense ? "−" : e.Kind == EntryKind.Income ? "+" : e.Kind == EntryKind.Transfer ? "⇄ " : e.Amount > 0 ? "+" : "") + Money(Data, e.Amount);
        var grid = new Grid { Margin = new(0, 6, 0, 6), MinHeight = compact ? 51 : 63 };
        grid.ColumnDefinitions.Add(new() { Width = new(50) }); grid.ColumnDefinitions.Add(new());
        grid.ColumnDefinitions.Add(new() { Width = new(compact ? 125 : 155) });
        if (!compact) grid.ColumnDefinitions.Add(new() { Width = new(108) });
        var badge = Badge(icon, color, 36); badge.HorizontalAlignment = HorizontalAlignment.Left; grid.Children.Add(badge);
        string details = compact ? $"{e.Date:dd MMM} · {category?.Name ?? e.Kind.ToString()}" : $"{e.Date:dd MMM yyyy}  ·  {a.Name}" + (e.Kind == EntryKind.Transfer ? " → " + Data.Accounts.First(x => x.Id == e.ToAccountId).Name : "  ·  " + (category?.Name ?? "Balance correction"));
        if (e.RuleId != null) details += "  ↻";
        var titleRow = new DockPanel();
        if (future) { var pill = Pill("Scheduled", Accent); DockPanel.SetDock(pill, Dock.Right); pill.Margin = new(8, 0, 8, 0); titleRow.Children.Add(pill); }
        var title = Text(e.Title, compact ? 12 : 13, Ink, FontWeights.SemiBold); title.TextTrimming = TextTrimming.CharacterEllipsis; title.TextWrapping = TextWrapping.NoWrap; titleRow.Children.Add(title);
        var info = Stack(titleRow, Gap(4), Text(details, 10.5, Muted)); info.VerticalAlignment = VerticalAlignment.Center; info.Margin = new(0, 0, 8, 0); Grid.SetColumn(info, 1); grid.Children.Add(info);
        string amountColor = heatEligible ? e.Kind == EntryKind.Income ? "#14714F" : "#AC354F" : e.Kind == EntryKind.Income || (e.Kind == EntryKind.Adjustment && e.Amount > 0) ? Green : e.Kind == EntryKind.Expense ? category?.Color ?? "#AB5E6E" : Ink;
        var sum = Text(amount, compact ? 13 : 14, amountColor, FontWeights.SemiBold);
        sum.HorizontalAlignment = HorizontalAlignment.Right; Grid.SetColumn(sum, 2); grid.Children.Add(sum);
        if (!compact)
        {
            var actions = Row(Quiet("Edit", () => EntryDialog(e)), Quiet("×", () => DeleteEntry(e))); actions.HorizontalAlignment = HorizontalAlignment.Right; Grid.SetColumn(actions, 3); grid.Children.Add(actions);
        }
        grid.ToolTip = EntryTooltip(e);
        return new Border { Child = grid, BorderThickness = new(heatEligible ? 3 : 0, 0, 0, heatEligible ? 0 : 1), BorderBrush = Brush(heatEligible ? color : Line),
            Background = heatEligible ? Brush(Tint(e.Kind == EntryKind.Income ? "#168A60" : "#CF4C63", .045 + .22 * heat)) : Brushes.Transparent,
            Padding = new(heatEligible ? 10 : 0, 0, heatEligible ? 10 : 0, 0), CornerRadius = new(heatEligible ? 7 : 0), Margin = new(0, 0, 0, heatEligible ? 5 : 0) };
    }
    private void DeleteEntry(Entry e)
    {
        if (MessageBox.Show($"Delete “{e.Title}”? The account balances will be recalculated.", "Delete transaction", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        Commit(() => Data.Entries.RemoveAll(x => x.Id == e.Id), "Transaction deleted");
        Notify("Transaction deleted", () => Data.Entries.Add(e));
    }

    private void Transactions()
    {
        Heading("Transactions", "Balances include all posted entries, even when filters are active.", Quiet("Export CSV  ↗", ExportCsv));
        var quick = Row(Button("💼  Salary / income", Salary), Space(9), Button("⇄  Transfer", () => EntryDialog(initialKind: EntryKind.Transfer)), Space(9), Button("＋  Expense", () => EntryDialog()));
        body.Children.Add(Between(quick, Button("▦  Columns", ColumnsDialog))); body.Children.Add(Gap(18));
        if (Data.AmountColors) { body.Children.Add(Row(Pill("●  Income", Green, "#E9F5F0"), Space(8), Pill("●  Expense", Red, "#FBEFF1"), Space(12), Text("Pale → deep: smaller → larger amounts within each type this month. Transfers stay neutral.", 11, Muted))); body.Children.Add(Gap(14)); }
        searchBox = new TextBox { Text = query, ToolTip = "Search title, category, bank or notes", MinWidth = 180 };
        Name(searchBox, "Search transactions");
        accountFilter = new ComboBox { ItemsSource = new[] { "All accounts" }.Concat(Data.Accounts.Select(a => a.Name)).ToList(), MinWidth = 170 };
        accountFilter.SelectedIndex = accountId == "All accounts" ? 0 : Math.Max(0, Data.Accounts.FindIndex(a => a.Id == accountId) + 1);
        kindFilter = new ComboBox { ItemsSource = new[] { "All types", "Expense", "Income", "Transfer", "Adjustment" }, SelectedItem = kindName, MinWidth = 145 };
        Name(accountFilter, "Filter by account"); Name(kindFilter, "Filter by type");
        searchBox.TextChanged += (_, _) => { query = searchBox.Text; UpdateLedgerRows(); };
        accountFilter.SelectionChanged += (_, _) => { accountId = accountFilter.SelectedIndex <= 0 ? "All accounts" : Data.Accounts[accountFilter.SelectedIndex - 1].Id; UpdateLedgerRows(); };
        kindFilter.SelectionChanged += (_, _) => { kindName = (string?)kindFilter.SelectedItem ?? "All types"; UpdateLedgerRows(); };
        var filters = Columns((Stack(Label("Search"), Gap(6), searchBox), 2), (Stack(Label("Bank account"), Gap(6), accountFilter), 1), (Stack(Label("Type"), Gap(6), kindFilter), 1));
        body.Children.Add(Card(filters, padding: 18)); body.Children.Add(Gap(18));
        ledgerRows = new StackPanel(); body.Children.Add(Card(ledgerRows)); UpdateLedgerRows();
    }
    private void UpdateLedgerRows()
    {
        if (ledgerRows == null) return;
        visibleEntries = Ledger.InMonth(Data, month, postedOnly: false).Where(e =>
            (accountId == "All accounts" || e.AccountId == accountId || e.ToAccountId == accountId) &&
            (kindName == "All types" || e.Kind.ToString() == kindName) &&
            (string.IsNullOrWhiteSpace(query) || string.Join(" ", e.Title, e.Notes, Data.Categories.FirstOrDefault(c => c.Id == e.CategoryId)?.Name,
                Data.Accounts.First(a => a.Id == e.AccountId).Name, Data.Accounts.FirstOrDefault(a => a.Id == e.ToAccountId)?.Name, string.Join(" ", e.Fields.Values), string.Join(" ", e.Items.Select(i => i.Name))).Contains(query, StringComparison.OrdinalIgnoreCase))).ToList();
        ledgerRows.Children.Clear();
        var posted = visibleEntries.Where(e => e.Date.Date <= DateTime.Today).ToList();
        decimal income = posted.Where(e => e.Kind == EntryKind.Income).Sum(e => e.Amount);
        decimal spent = posted.Where(e => e.Kind == EntryKind.Expense).Sum(e => e.Amount);
        var count = Row(Text($"{visibleEntries.Count} transaction{(visibleEntries.Count == 1 ? "" : "s")} · {month:MMM yyyy}", 13, Ink, FontWeights.SemiBold));
        if (accountId != "All accounts" || kindName != "All types" || query.Length > 0)
            count.Children.Add(Quiet("Clear filters", () => { query = ""; accountId = "All accounts"; kindName = "All types"; Render(); }));
        var totals = Row(Pill("Income  " + Money(Data, income), "#176C54", "#E9F5F0"), Space(8),
            Pill("Spent  " + Money(Data, spent), "#A53B50", "#FBEFF1"), Space(8), Pill("Net  " + Money(Data, income - spent)));
        totals.ToolTip = "Matching posted income and expenses. Transfers and balance corrections are excluded.";
        ledgerRows.Children.Add(Between(count, totals));
        ledgerRows.Children.Add(Gap(13));
        if (visibleEntries.Count == 0) { ledgerRows.Children.Add(Empty("No transactions", "Change the month or filters, or add a transaction.", "＋  Add transaction", () => EntryDialog())); return; }
        ledgerRows.Children.Add(LedgerTable());
    }

    private void Budgets()
    {
        Heading("Budgets", "Monthly category limits across both accounts.", Quiet("Copy previous month  ↗", CopyBudgets));
        decimal total = Data.Categories.Where(c => !c.IsIncome).Sum(c => Ledger.Budget(Data, month, c.Id));
        decimal spend = Ledger.Spent(Data, month), allocatedSpend = Data.Categories.Where(c => !c.IsIncome && Ledger.Budget(Data, month, c.Id) > 0).Sum(c => Ledger.Spent(Data, month, c.Id));
        body.Children.Add(Columns((Metric("Monthly budget", total, "◉", "Sum of your category limits", Accent), 1), (Metric("Spent this month", spend, "↗", $"{Money(Data, spend - allocatedSpend)} in categories without limits", Red), 1), (Metric("Budget remaining", total - allocatedSpend, "≈", "Within categories that have a limit", Green), 1)));
        body.Children.Add(Gap(23));
        var wrap = new Grid(); wrap.ColumnDefinitions.Add(new()); wrap.ColumnDefinitions.Add(new() { Width = new(16) }); wrap.ColumnDefinitions.Add(new());
        var categories = Data.Categories.Where(c => !c.IsIncome).ToList();
        for (int i = 0; i < categories.Count; i++)
        {
            if (i % 2 == 0) wrap.RowDefinitions.Add(new() { Height = GridLength.Auto });
            var c = categories[i]; decimal limit = Ledger.Budget(Data, month, c.Id), used = Ledger.Spent(Data, month, c.Id);
            var p = Stack(Between(Row(Badge(c.Icon, c.Color, 36), Space(10), Text(c.Name, 14, Ink, FontWeights.SemiBold)), Quiet(limit > 0 ? "Edit limit" : "Set limit", () => BudgetDialog(c))), Gap(17),
                Between(Text(Money(Data, used), 20, Ink, FontWeights.SemiBold), Text(limit > 0 ? "of " + Money(Data, limit) : "No limit set", 12, Muted)), Progress(used, limit, used > limit && limit > 0 ? Red : c.Color), Gap(9),
                Text(limit <= 0 ? "Add a limit to start tracking this category." : used > limit ? $"{Money(Data, used - limit)} over budget" : $"{Money(Data, limit - used)} left to spend", 11, used > limit && limit > 0 ? Red : Muted));
            var card = Card(p, padding: 20); card.Margin = new(0, 0, 0, 16); Grid.SetRow(card, i / 2); Grid.SetColumn(card, i % 2 * 2); wrap.Children.Add(card);
        }
        body.Children.Add(wrap); body.Children.Add(Quiet("＋  Add another category", () => CategoryDialog()));
    }
    private void CopyBudgets()
    {
        var previous = month.AddMonths(-1);
        var limits = Data.Categories.Where(c => !c.IsIncome && Ledger.Budget(Data, previous, c.Id) > 0).ToList();
        if (limits.Count == 0) { Notify("No category limits in the previous month"); return; }
        if (Data.Categories.Any(c => Ledger.Budget(Data, month, c.Id) > 0) && MessageBox.Show("Replace this month's limits with the previous month's limits?", "Copy budgets", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
        Commit(() => { foreach (var c in Data.Categories.Where(c => !c.IsIncome)) Data.Budgets[Ledger.BudgetKey(month, c.Id)] = Ledger.Budget(Data, previous, c.Id); }, "Previous month's budgets copied");
    }

    private void Recurring()
    {
        Heading("Recurring transactions", "Schedules for income, expenses and transfers.", Button("＋  New recurring", () => EntryDialog(schedule: true), true));
        var info = Card(Stack(Text("Due entries are added while the app is open or on next launch. These schedules record transactions; they don't make bank payments.", 12, Muted)), ThemeManager.Current.Soft);
        body.Children.Add(info); body.Children.Add(Gap(23));
        if (Data.Rules.Count == 0) { body.Children.Add(Card(Empty("No recurring transactions", "Add an income, expense or transfer schedule.", "💼  Set up recurring salary", () => EntryDialog(initialKind: EntryKind.Income, initialCategory: Data.Categories.FirstOrDefault(c => c.Name == "Salary")?.Id, schedule: true)))); return; }
        foreach (var r in Data.Rules.OrderBy(r => r.NextDate))
        {
            bool ended = r.EndDate != null && r.NextDate > r.EndDate;
            var cat = Data.Categories.FirstOrDefault(c => c.Id == r.CategoryId);
            var a = Data.Accounts.First(a => a.Id == r.AccountId);
            var title = Row(Badge(cat?.Icon ?? "⇄", cat?.Color ?? Accent), Space(13), Stack(Text(r.Title, 16, Ink, FontWeights.SemiBold), Gap(5), Text($"{r.Frequency} · {a.Name} · {(ended ? "Schedule complete" : "Next: " + r.NextDate.ToString("dd MMM yyyy"))}", 11, Muted)));
            var buttons = Row(Pill(ended ? "Complete" : r.Enabled ? "Active" : "Paused", ended || !r.Enabled ? Muted : Green, ended || !r.Enabled ? "#F1F1F6" : "#E9F5F0"), Space(14), Text(Money(Data, r.Amount), 20, r.Kind == EntryKind.Income ? Green : Ink, FontWeights.SemiBold), Space(18),
                Quiet("Edit", () => EntryDialog(rule: r)), Quiet(r.Enabled ? "Pause" : "Resume", () => Commit(() => { var actual = Data.Rules.Single(x => x.Id == r.Id); actual.Enabled = !actual.Enabled; Ledger.PostDue(Data, DateTime.Today); }, "Schedule updated")), Quiet("×", () => DeleteRule(r)));
            var card = Card(Between(title, buttons), padding: 20); card.Margin = new(0, 0, 0, 13); body.Children.Add(card);
        }
        body.Children.Add(Gap(5)); body.Children.Add(Text("Resuming a paused schedule catches up all its missed occurrences. Editing a schedule changes future entries; posted transactions stay editable in Transactions.", 11, Muted));
    }
    private void DeleteRule(RecurringRule r)
    {
        if (MessageBox.Show($"Remove the recurring schedule for “{r.Title}”? Already posted transactions will stay in your ledger.", "Remove schedule", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
        Commit(() => { Data.Rules.RemoveAll(x => x.Id == r.Id); foreach (var p in Data.Presets.Where(p => p.RecurringRuleId == r.Id)) p.RecurringRuleId = null; }, "Recurring schedule removed");
    }

    private void Goals()
    {
        Heading("Savings goals", "Targets, progress and contribution estimates.", Button("＋  New goal", () => GoalDialog(), true));
        body.Children.Add(Card(Text("Goals are planning trackers. Updating a saved amount doesn't debit or reserve money in either bank account. Use a transfer to record money moved into savings.", 12, Muted), ThemeManager.Current.Soft, 18)); body.Children.Add(Gap(22));
        if (Data.Goals.Count == 0) { body.Children.Add(Card(Empty("No savings goals", "Add a target amount and date.", "＋  Add goal", () => GoalDialog()))); return; }
        foreach (var g in Data.Goals)
        {
            decimal remaining = Math.Max(0, g.Target - g.Saved);
            int months = Math.Max(1, (g.DueDate.Year - DateTime.Today.Year) * 12 + g.DueDate.Month - DateTime.Today.Month);
            var heading = Between(Row(Badge("⚑", g.Color, 42), Space(13), Stack(Text(g.Name, 18, Ink, FontWeights.SemiBold), Gap(5), Text($"Target: {g.DueDate:dd MMM yyyy}", 11, Muted))), Row(Quiet("Update progress", () => GoalDialog(g)), Quiet("×", () => DeleteGoal(g))));
            var amounts = Between(Text(Money(Data, g.Saved), 28, g.Color, FontWeights.SemiBold), Text("of " + Money(Data, g.Target), 14, Muted));
            var detail = remaining == 0 ? "Goal reached" : g.DueDate < DateTime.Today ? $"{Money(Data, remaining)} remaining · target date has passed" : $"{Money(Data, remaining)} remaining · about {Money(Data, decimal.Ceiling(remaining / months))} per month";
            var card = Card(Stack(heading, Gap(23), amounts, Progress(g.Saved, g.Target, g.Color, 9), Gap(12), Text(detail, 12, remaining == 0 ? Green : Muted))); card.Margin = new(0, 0, 0, 16); body.Children.Add(card);
        }
    }
    private void DeleteGoal(Goal g)
    {
        if (MessageBox.Show($"Delete the planning goal “{g.Name}”? Your bank balances won't change.", "Delete goal", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
        Commit(() => Data.Goals.RemoveAll(x => x.Id == g.Id), "Goal removed");
    }

    private void Categories()
    {
        Heading("Categories & purchases", "Manage categories, saved purchases and usual prices.", Button("＋  Add category", () => CategoryDialog(), true));
        Section("Frequent purchases", "Saved items and prices, organised under their parent category.", Button("＋ Save an item", () => PresetDialog()));
        if (Data.Presets.Count == 0) body.Children.Add(Card(Empty("No frequent purchases", "Save an item with a usual or blank price.")));
        else
        {
            var presets = new StackPanel();
            foreach (var p in Data.Presets)
            {
                var c = Data.Categories.Single(c => c.Id == p.CategoryId);
                var row = Between(Row(Badge(c.Icon, c.Color, 34), Space(12), Stack(Text(p.Name, 13, Ink, FontWeights.SemiBold), Gap(4), Text(c.Name + (p.RecurringRuleId != null ? " · recurring" : ""), 10.5, Muted))),
                    Row(Text(p.Price.HasValue ? Money(Data, p.Price.Value) : "Enter price", 14, Readable(c.Color), FontWeights.SemiBold), Space(14), Quiet(p.RecurringRuleId != null ? "Schedule" : "Quick add", () => QuickPurchase(p)), Quiet("Edit", () => PresetDialog(p)), Quiet("×", () => DeletePreset(p))));
                row.Margin = new(0, 7, 0, 7); presets.Children.Add(row); presets.Children.Add(Divider());
            }
            body.Children.Add(Card(presets));
        }
        body.Children.Add(Gap(25));
        foreach (bool income in new[] { true, false })
        {
            Section(income ? "Money coming in" : "Money going out");
            var p = new StackPanel();
            foreach (var c in Data.Categories.Where(c => c.IsIncome == income))
            {
                int count = Data.Entries.Count(e => e.CategoryId == c.Id);
                var row = Between(Row(Badge(c.Icon, c.Color, 36), Space(13), Stack(Text(c.Name, 14, Ink, FontWeights.SemiBold), Gap(3), Text($"{count} transaction{(count == 1 ? "" : "s")}", 10.5, Muted))), Row(Quiet("Edit", () => CategoryDialog(c)), Quiet("Remove", () => DeleteCategory(c)))); row.Margin = new(0, 9, 0, 9); p.Children.Add(row); p.Children.Add(Divider());
            }
            body.Children.Add(Card(p, padding: 18)); body.Children.Add(Gap(22));
        }
    }
    private void DeleteCategory(Category c)
    {
        if (Data.Entries.Any(e => e.CategoryId == c.Id) || Data.Rules.Any(r => r.CategoryId == c.Id) || Data.Presets.Any(p => p.CategoryId == c.Id) || Data.CustomColumns.Any(f => f.CategoryId == c.Id) || Data.Budgets.Any(b => b.Key.EndsWith("|" + c.Id) && b.Value > 0))
        { MessageBox.Show("This category has transactions, recurring items or a budget. Edit its name instead, or move those items to another category first.", "Category in use"); return; }
        if (MessageBox.Show($"Remove “{c.Name}”?", "Remove category", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
        Commit(() => { Data.Categories.RemoveAll(x => x.Id == c.Id); foreach (var key in Data.Budgets.Keys.Where(k => k.EndsWith("|" + c.Id)).ToList()) Data.Budgets.Remove(key); }, "Category removed");
    }
    private void DeletePreset(PurchasePreset p)
    {
        if (MessageBox.Show($"Remove the frequent purchase “{p.Name}”? Posted item breakdowns and recurring schedules will stay intact.", "Remove frequent purchase", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
        Commit(() => Data.Presets.RemoveAll(x => x.Id == p.Id), "Frequent purchase removed");
    }

    private void Settings()
    {
        Heading("Settings", "Accounts, tracking dates, preferences and backups.");
        body.Children.Add(ThemeSettings()); body.Children.Add(Gap(22));
        Section("Accounts"); body.Children.Add(Columns((AccountCard(Data.Accounts[0], DateTime.Today), 1), (AccountCard(Data.Accounts[1], DateTime.Today), 1))); body.Children.Add(Gap(23));
        body.Children.Add(TrackingSettings()); body.Children.Add(Gap(22));
        var currency = new ComboBox { ItemsSource = new[] { "INR", "USD", "EUR", "GBP" }, SelectedItem = Data.Currency }; Name(currency, "Currency");
        var profile = Stack(Text("Currency", 17, Ink, FontWeights.SemiBold), Gap(14), currency, Gap(10), Text("This changes the display unit only. Existing amounts aren't converted; use one currency for both accounts.", 11, Muted), Gap(17));
        var save = Button("Save currency", () => { string c = (string)currency.SelectedItem; Commit(() => Data.Currency = c, "Currency saved"); }, true); save.HorizontalAlignment = HorizontalAlignment.Left; profile.Children.Add(save); body.Children.Add(Card(profile)); body.Children.Add(Gap(22));
        var backups = Stack(Text("Data & backups", 17, Ink, FontWeights.SemiBold), Gap(8), Text("Data is saved locally at the path below. Each save keeps the previous version as ledger.json.bak. Export a backup before updating or moving the app.", 12, Muted), Gap(18),
            Row(Button("↓  Export backup", ExportBackup, true), Space(10), Button("↑  Restore backup", ImportBackup), Space(10), Button("Open data folder  ↗", () => Process.Start(new ProcessStartInfo(store.DirectoryPath) { UseShellExecute = true }))), Gap(15), Text(store.FilePath, 10.5, Muted));
        body.Children.Add(Card(backups)); body.Children.Add(Gap(22));
        body.Children.Add(Card(Stack(Text("Colour mode", 17, Ink, FontWeights.SemiBold), Gap(8), Text("Category colours use a fixed colour per category. Amount heatmap uses green for income and red for expenses, with deeper shades for larger amounts.", 12, Muted), Gap(16),
            Row(Button("◉  Category colours", () => Commit(() => Data.AmountColors = false, "Category colours enabled"), !Data.AmountColors), Space(10), Button("◉  Amount heatmap", () => Commit(() => Data.AmountColors = true, "Amount heatmap enabled"), Data.AmountColors))))); body.Children.Add(Gap(22));
        body.Children.Add(Card(Stack(Text("Keyboard shortcuts", 17, Ink, FontWeights.SemiBold), Gap(14), Text("Ctrl+N  Add transaction       Ctrl+T  Transfer       Ctrl+F  Search transactions\nCtrl+Left / Right  Switch month       Enter Save a form       Esc Cancel", 12, Muted), Gap(18), Text("Penny 1.2", 11, Muted), Gap(4), Text("Close Penny before updating. Keep the Data folder when replacing app files.", 11, Muted))));
    }
    private void ExportBackup()
    {
        var picker = new SaveFileDialog { Title = "Export Penny backup", Filter = "Penny JSON backup (*.json)|*.json", FileName = "Penny-backup-" + DateTime.Today.ToString("yyyy-MM-dd") + ".json", AddExtension = true };
        if (picker.ShowDialog(this) != true) return;
        if (Path.GetFullPath(picker.FileName).Equals(Path.GetFullPath(store.FilePath), StringComparison.OrdinalIgnoreCase)) { MessageBox.Show("Choose a separate file for your backup.", "Export backup"); return; }
        File.WriteAllText(picker.FileName, JsonSerializer.Serialize(Data, Store.JsonOptions), new UTF8Encoding(false)); Notify("Backup exported");
    }
    private void ImportBackup()
    {
        var picker = new OpenFileDialog { Title = "Restore Penny backup", Filter = "Penny JSON backup (*.json)|*.json", CheckFileExists = true };
        if (picker.ShowDialog(this) != true) return;
        try
        {
            if (new FileInfo(picker.FileName).Length > 30_000_000) throw new InvalidDataException("This backup is too large.");
            var imported = Store.Parse(File.ReadAllText(picker.FileName));
            if (MessageBox.Show($"Restore this backup with {imported.Entries.Count} transactions? It will replace your current ledger. A dated copy of your current data will be kept in the Data folder.", "Restore backup", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
            string backup = Path.Combine(store.DirectoryPath, "before-restore-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") + ".json");
            File.WriteAllText(backup, JsonSerializer.Serialize(Data, Store.JsonOptions));
            Commit(() => { Data = imported; Ledger.PostDue(Data, DateTime.Today); }, "Backup restored");
        }
        catch (Exception ex) { MessageBox.Show("The backup couldn't be restored.\n\n" + ex.Message, "Penny", MessageBoxButton.OK, MessageBoxImage.Warning); }
    }
    private void ExportCsv()
    {
        var picker = new SaveFileDialog { Title = "Export filtered transactions", Filter = "CSV file (*.csv)|*.csv", FileName = $"Penny-transactions-{month:yyyy-MM}.csv", AddExtension = true };
        if (picker.ShowDialog(this) != true) return;
        if (Path.GetFullPath(picker.FileName).Equals(Path.GetFullPath(store.FilePath), StringComparison.OrdinalIgnoreCase) || Path.GetFullPath(picker.FileName).Equals(Path.GetFullPath(store.FilePath + ".bak"), StringComparison.OrdinalIgnoreCase))
        { MessageBox.Show("Choose a separate CSV file for the export.", "Export transactions"); return; }
        File.WriteAllLines(picker.FileName, TransactionCsvLines(), new UTF8Encoding(true)); Notify($"{visibleEntries.Count} transactions exported");
    }

    private IEnumerable<string> TransactionCsvLines()
    {
        static string Cell(string value)
        {
            if (value.TrimStart().StartsWith('=') || value.TrimStart().StartsWith('+') || value.TrimStart().StartsWith('-') || value.TrimStart().StartsWith('@')) value = "'" + value;
            return "\"" + value.Replace("\"", "\"\"") + "\"";
        }
        string balanceFields = Data.HideBalanceChanges ? "" : ",Balance before,Balance after,To account before,To account after";
        yield return $"Date,Title,Type,Amount ({Data.Currency}),Account,To account,Category,Status,Notes,Items" + balanceFields + string.Concat(Data.CustomColumns.Select(c => "," + Cell(c.Name)));
        foreach (var e in visibleEntries)
        {
            var balances = BalancesFor(e);
            string values = Data.HideBalanceChanges ? "" : FormattableString.Invariant($",{balances?.Account.Before},{balances?.Account.After},{balances?.Recipient?.Before},{balances?.Recipient?.After}");
            yield return string.Join(",", e.Date.ToString("yyyy-MM-dd"), Cell(e.Title), e.Kind.ToString(), Number(e.Amount),
                Cell(Data.Accounts.First(a => a.Id == e.AccountId).Name), Cell(Data.Accounts.FirstOrDefault(a => a.Id == e.ToAccountId)?.Name ?? ""),
                Cell(Data.Categories.FirstOrDefault(c => c.Id == e.CategoryId)?.Name ?? ""), balances == null ? "Scheduled" : "Posted",
                Cell(e.Notes), Cell(string.Join("; ", e.Items.Select(i => $"{i.Name}: {Number(i.Quantity)} x {Number(i.UnitPrice)} = {Number(i.Total)}"))))
                + values + string.Concat(Data.CustomColumns.Select(c => "," + Cell(e.Fields.GetValueOrDefault(c.Id) ?? "")));
        }
    }
}
