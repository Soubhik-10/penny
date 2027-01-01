using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Penny;

// Opt-in, isolated visual smoke check. Renders only this app's own visual tree.
public partial class MainWindow
{
    internal void RenderPreviews(string directory)
    {
        Directory.CreateDirectory(directory);
        var iconVisual = new DrawingVisual();
        using (var dc = iconVisual.RenderOpen()) dc.DrawImage((ImageSource)Application.Current.Resources["AppIcon"], new Rect(0, 0, 256, 256));
        var iconBitmap = new RenderTargetBitmap(256, 256, 96, 96, PixelFormats.Pbgra32); iconBitmap.Render(iconVisual);
        var iconPng = new PngBitmapEncoder(); iconPng.Frames.Add(BitmapFrame.Create(iconBitmap));
        using (var png = new MemoryStream())
        {
            iconPng.Save(png); var bytes = png.ToArray();
            using var icon = new BinaryWriter(File.Create(Path.Combine(directory, "penny.ico")));
            icon.Write((ushort)0); icon.Write((ushort)1); icon.Write((ushort)1);
            icon.Write((byte)0); icon.Write((byte)0); icon.Write((byte)0); icon.Write((byte)0);
            icon.Write((ushort)1); icon.Write((ushort)32); icon.Write((uint)bytes.Length); icon.Write(22u); icon.Write(bytes);
        }
        void Capture(string filename, Window window)
        {
            window.UpdateLayout();
            window.Dispatcher.Invoke(() => { }, DispatcherPriority.Render);
            var visual = (FrameworkElement)window.Content;
            int width = (int)Math.Ceiling(visual.ActualWidth + visual.Margin.Left + visual.Margin.Right), height = (int)Math.Ceiling(visual.ActualHeight + visual.Margin.Top + visual.Margin.Bottom);
            var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
            var backdrop = new DrawingVisual();
            using (var dc = backdrop.RenderOpen()) dc.DrawRectangle(window.Background, null, new Rect(0, 0, width, height));
            bitmap.Render(backdrop);
            bitmap.Render(visual);
            var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using var file = File.Create(Path.Combine(directory, filename)); encoder.Save(file);
        }
        foreach (string target in new[] { "Overview", "Transactions", "Calendar", "Reports", "Budgets", "Recurring", "Savings goals", "Categories", "Settings" })
        {
            Navigate(target); Capture(target.Replace(" ", "-").ToLowerInvariant() + ".png", this);
        }
        Data.AmountColors = true; Navigate("Transactions"); Capture("amount-heatmap.png", this);
        Navigate("Calendar"); Capture("calendar-heatmap.png", this);
        var initialMonth = month; month = month.AddMonths(1); Render(); Capture("calendar-next-month.png", this); month = initialMonth;
        Data.AmountColors = false;
        var previewData = Data; Data = BudgetData.New(); Navigate("Overview"); Capture("first-run.png", this); Data = previewData;
        var checks = new List<string>();
        void Check(bool condition, string description)
        {
            if (!condition) throw new Exception(description); checks.Add("PASS: " + description);
        }
        T Field<T>(FormWindow form, string label) where T : DependencyObject => Descendants<T>(form.Body).Single(x => System.Windows.Automation.AutomationProperties.GetName(x) == label);
        void Exercise(Action open, string saveLabel, Action<FormWindow> edit, string? screenshot = null)
        {
            Exception? formFailure = null;
            Dispatcher.BeginInvoke(() =>
            {
                try
                {
                    var form = Application.Current.Windows.OfType<FormWindow>().Single(); edit(form);
                    if (screenshot != null) Capture(screenshot, form);
                    var save = Descendants<Button>(form).Single(b => b.Content as string == saveLabel);
                    save.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    if (Application.Current.Windows.OfType<FormWindow>().Any()) throw new Exception("Form stayed open: " + Descendants<TextBlock>(form).LastOrDefault(t => t.Foreground.ToString() == UI.Red)?.Text);
                }
                catch (Exception ex) { formFailure = ex; foreach (var form in Application.Current.Windows.OfType<FormWindow>().ToList()) form.Close(); }
            }, DispatcherPriority.ApplicationIdle);
            open(); if (formFailure != null) throw new Exception("Form smoke check failed: " + saveLabel, formFailure);
        }
        string originalTheme = Data.Theme;
        var themeLedger = Store.Clone(Data);
        foreach (var palette in ThemeCatalog.All)
        {
            Navigate("Settings");
            Descendants<Button>(body).Single(b => System.Windows.Automation.AutomationProperties.GetName(b) == "App theme: " + palette.Name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(Data.Theme == palette.Name && store.Load().Theme == palette.Name, "Theme selection is saved: " + palette.Name);
            Check(((SolidColorBrush)Background).Color == (Color)ColorConverter.ConvertFromString(palette.Background), "Window background follows theme: " + palette.Name);
            Check(((SolidColorBrush)Application.Current.Resources["ThemeAccent"]).Color == (Color)ColorConverter.ConvertFromString(palette.Accent), "Controls use the theme accent: " + palette.Name);
            Navigate("Overview"); Capture("theme-" + palette.Name.ToLowerInvariant() + ".png", this);
        }
        var afterTheme = Store.Clone(Data); afterTheme.Theme = themeLedger.Theme;
        Check(System.Text.Json.JsonSerializer.Serialize(themeLedger, Store.JsonOptions) == System.Text.Json.JsonSerializer.Serialize(afterTheme, Store.JsonOptions), "Themes only change the appearance preference");
        Commit(() => Data.Theme = originalTheme, "Theme restored");
        var spending = Reporting.Create(Data, month, Ledger.MonthEnd(month)).Categories(Data, EntryKind.Expense);
        var rows = Descendants<Button>(body).Where(b => System.Windows.Automation.AutomationProperties.GetName(b).StartsWith("Spending details: ")).ToList();
        Check(spending.Count > 4 && rows.Select(b => System.Windows.Automation.AutomationProperties.GetName(b))
            .SequenceEqual(spending.Select(s => $"Spending details: {s.Category.Name}, {UI.Money(Data, s.Total)}")), "Overview shows every spending category and total in order");
        Exercise(() => rows.Last().RaiseEvent(new RoutedEventArgs(Button.ClickEvent)), "Close",
            f => Check(Descendants<TextBlock>(f.Body).Any(t => t.Text == spending.Last().Entries.First().Title), "The last spending category opens its transactions"));
        Navigate("Reports");
        var reportDataBefore = System.Text.Json.JsonSerializer.Serialize(Data, Store.JsonOptions);
        reportFromPicker!.SelectedDate = DateTime.Today; reportToPicker!.SelectedDate = DateTime.Today;
        Descendants<Button>(body).Single(b => System.Windows.Automation.AutomationProperties.GetName(b) == "Apply report range").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(reportSnapshot?.From == DateTime.Today && reportSnapshot.To == DateTime.Today && reportSnapshot.Days == 1, "Custom report dates apply inclusively");
        var reportAccounts = Descendants<ComboBox>(body).Single(c => System.Windows.Automation.AutomationProperties.GetName(c) == "Report account");
        reportAccounts.SelectedIndex = 1;
        Check(reportSnapshot!.Entries.All(e => e.AccountId == Data.Accounts[0].Id), "Report account filter applies to matching transactions");
        reportAccounts.SelectedIndex = 0;
        var reportTypes = Descendants<ComboBox>(body).Single(c => System.Windows.Automation.AutomationProperties.GetName(c) == "Report category type"); reportTypes.SelectedIndex = 1;
        var unusedCategories = Descendants<CheckBox>(body).Single(c => System.Windows.Automation.AutomationProperties.GetName(c) == "Show unused report categories"); unusedCategories.IsChecked = true;
        Check(reportCategories.Count == Data.Categories.Count(c => c.IsIncome) && reportCategories.All(c => c.Category.IsIncome), "Income report and unused category controls work");
        unusedCategories.IsChecked = false; reportTypes.SelectedIndex = 0;
        if (reportCategories.Count > 0)
        {
            var category = reportCategories[0];
            Exercise(() => ReportDetails(reportSnapshot!, category), "Close", f => Check(Descendants<TextBlock>(f.Body).Any(t => t.Text == UI.Money(Data, category.Total)), "Category drilldown shows its period total"), "report-details.png");
        }
        reportFromPicker.SelectedDate = DateTime.Today.AddDays(1); UpdateReport();
        Check(reportSnapshot == null && reportError!.Visibility == Visibility.Visible && reportResults!.Children.Count == 0, "Invalid report range shows an error without stale statistics");
        reportFromPicker.SelectedDate = DateTime.Today; UpdateReport();
        Check(reportDataBefore == System.Text.Json.JsonSerializer.Serialize(Data, Store.JsonOptions), "Report filters and drilldown leave the ledger unchanged");
        var calendarEntries = Data.Entries;
        var calendarAccount = Data.Accounts[0].Id;
        var calendarIncome = new Entry { Title = "Calendar income", Kind = EntryKind.Income, Amount = 1000, Date = DateTime.Today, AccountId = calendarAccount };
        Data.Entries = [calendarIncome,
            new() { Title = "Calendar expense", Kind = EntryKind.Expense, Amount = 200, Date = DateTime.Today, AccountId = calendarAccount },
            new() { Title = "Calendar transfer", Kind = EntryKind.Transfer, Amount = 350, Date = DateTime.Today, AccountId = calendarAccount, ToAccountId = Data.Accounts[1].Id },
            new() { Title = "Calendar correction", Kind = EntryKind.Adjustment, Amount = 900, Date = DateTime.Today, AccountId = calendarAccount }];
        void CheckDayTotal(string expected, string color)
        {
            Navigate("Calendar"); UpdateLayout();
            var day = Descendants<Button>(body).Single(b => System.Windows.Automation.AutomationProperties.GetName(b).StartsWith($"{DateTime.Today:dd MMMM yyyy},"));
            Check(Descendants<TextBlock>(day).Any(t => t.Text == expected && t.Foreground.ToString() == UI.Brush(color).ToString()), "Calendar daily net and colour: " + expected);
        }
        CheckDayTotal("+" + UI.Money(Data, 800), UI.Green);
        Data.Entries.Remove(calendarIncome); CheckDayTotal("−" + UI.Money(Data, 200), UI.Red);
        calendarIncome.Amount = 200; Data.Entries.Add(calendarIncome); CheckDayTotal(UI.Money(Data, 0), UI.Muted);
        Data.Entries = calendarEntries;
        Navigate("Calendar"); UpdateLayout();
        int dates = Descendants<Button>(body).Count(b => System.Windows.Automation.AutomationProperties.GetName(b).Contains("transactions"));
        Check(dates is >= 28 and <= 42, "Whole calendar grid exposes each date and its details");
        Exercise(() => DayDialog(DateTime.Today), "Cancel", f => Check(Descendants<TextBlock>(f.Body).Any(), "Calendar day opens its detailed transaction list"), "calendar-day.png");
        Exercise(ColumnsDialog, "Save columns", f => Field<TextBox>(f, "Add a custom column (optional)").Text = "UI merchant");
        var merchant = Data.CustomColumns.Last();
        Check(Data.VisibleColumns.Contains("custom:" + merchant.Id), "Custom column added and shown in the table");
        decimal original = Ledger.Total(Data, DateTime.Today);
        var ids = Data.Entries.Select(e => e.Id).ToHashSet();
        Exercise(() => EntryDialog(), "Save transaction", f =>
        {
            Field<TextBox>(f, "Title").Text = "Visual check · calculated expense";
            Field<TextBox>(f, "Amount · numbers or a calculation").Text = "(799 * 2) + 50";
            Field<TextBox>(f, "UI merchant (optional)").Text = "Neighbourhood shop";
        }, "transaction-form.png");
        var expense = Data.Entries.Single(e => !ids.Contains(e.Id));
        Check(expense.Amount == 1648m && expense.Fields[merchant.Id] == "Neighbourhood shop", "Transaction form saves calculation and custom fields");
        Check(Ledger.Total(Data, DateTime.Today) == original - 1648, "Expense form recalculates total balance");
        original = Ledger.Total(Data, DateTime.Today);
        decimal beforeSource = Ledger.Balance(Data, Data.Accounts[0], DateTime.Today), beforeDestination = Ledger.Balance(Data, Data.Accounts[1], DateTime.Today);
        Exercise(() => EntryDialog(initialKind: EntryKind.Transfer), "Save transaction", f =>
        {
            Field<TextBox>(f, "Title").Text = "UI transfer"; Field<TextBox>(f, "Amount · numbers or a calculation").Text = "250";
        }, "transfer-form.png");
        Check(Ledger.Total(Data, DateTime.Today) == original && Ledger.Balance(Data, Data.Accounts[0], DateTime.Today) == beforeSource - 250 && Ledger.Balance(Data, Data.Accounts[1], DateTime.Today) == beforeDestination + 250, "Transfer form moves money between both accounts and preserves the total");
        Exercise(() => EntryDialog(initialKind: EntryKind.Income), "Save transaction", f =>
        {
            Field<TextBox>(f, "Title").Text = "UI salary"; Field<TextBox>(f, "Amount · numbers or a calculation").Text = "5000 * 2";
            Field<ComboBox>(f, "Bank account").SelectedIndex = 1;
        });
        Check(Ledger.Total(Data, DateTime.Today) == original + 10000, "Salary form credits the selected bank account");
        decimal priorSpend = Ledger.Spent(Data, month), desiredBalance = Ledger.Balance(Data, Data.Accounts[0], DateTime.Today) + 60;
        Exercise(() => ReconcileDialog(Data.Accounts[0]), "Update balance", f => Field<TextBox>(f, "Actual bank balance").Text = UI.Number(desiredBalance));
        Check(Ledger.Balance(Data, Data.Accounts[0], DateTime.Today) == desiredBalance && Ledger.Spent(Data, month) == priorSpend, "Balance correction form preserves spending totals");
        Exercise(() => AccountDialog(Data.Accounts[1]), "Save account", f => Field<TextBox>(f, "Bank name / label (optional)").Text = "My second bank");
        Check(Data.Accounts[1].Bank == "My second bank", "Bank details are editable");
        var pet = Data.Categories.First(c => c.Name == "Pet food");
        Exercise(() => BudgetDialog(pet), "Save budget", f => Field<TextBox>(f, "Spending limit").Text = "1000 * 3");
        Check(Ledger.Budget(Data, month, pet.Id) == 3000, "Budget form accepts calculated limits");
        int count = Data.Entries.Count;
        Exercise(() => EntryDialog(schedule: true), "Save schedule", f =>
        {
            Field<TextBox>(f, "Title").Text = "UI recurring pet food"; Field<TextBox>(f, "Amount · numbers or a calculation").Text = "50 * 2";
            Field<DatePicker>(f, "First occurrence").SelectedDate = DateTime.Today.AddDays(2); Field<TextBox>(f, "UI merchant (optional)").Text = "Pet shop";
        });
        Check(Data.Entries.Count == count && Data.Rules.Last().Fields[merchant.Id] == "Pet shop", "Future recurring form schedules without posting early and keeps custom fields");
        Exercise(() => GoalDialog(), "Save goal", f =>
        {
            Field<TextBox>(f, "Goal name").Text = "UI savings goal"; Field<TextBox>(f, "Target amount").Text = "10000"; Field<TextBox>(f, "Amount saved so far").Text = "2500";
        });
        Check(Data.Goals.Last().Saved == 2500, "Savings goal form persists progress");
        Navigate("Transactions"); searchBox!.Text = "Neighbourhood shop";
        Check(visibleEntries.Count == 1 && visibleEntries[0].Id == expense.Id, "Search includes custom field values");
        searchBox.Text = "UI transfer"; UpdateLayout();
        var amounts = Descendants<TextBlock>(ledgerRows!).Select(t => t.Text).ToHashSet();
        Check(visibleEntries.Count == 1 && new[] { beforeSource, beforeSource - 250, beforeDestination, beforeDestination + 250 }.All(n => amounts.Contains(UI.Money(Data, n))),
            "Filtered transfer shows both account balances before and after");
        Check(TransactionCsvLines().Last().Contains(FormattableString.Invariant($",{beforeSource},{beforeSource - 250},{beforeDestination},{beforeDestination + 250},")),
            "Filtered CSV carries the same transfer balances");
        searchBox.Text = ""; Capture("custom-columns.png", this);
        bool beforeMode = Data.AmountColors; colourModeButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(Data.AmountColors != beforeMode && store.Load().AmountColors == Data.AmountColors, "Colour toggle persists across restarts");
        var savedFood = Data.Presets.Where(p => p.CategoryId == pet.Id && p.RecurringRuleId == null && p.Price.HasValue).ToList();
        if (savedFood.Count > 0)
        {
            int beforeItems = Data.Entries.Count; decimal expected = savedFood.Sum(p => p.Price!.Value) + savedFood[0].Price!.Value;
            Exercise(() => EntryDialog(initialCategory: pet.Id, initialItems: savedFood.Select(p => p.Line())), "Save transaction", f =>
            {
                var quantities = Descendants<TextBox>(f.Body).Where(t => System.Windows.Automation.AutomationProperties.GetName(t) == "Item quantity").ToList();
                quantities[0].Text = "2";
                Check(AmountMath.Evaluate(Field<TextBox>(f, "Amount · numbers or a calculation").Text) == expected, "Purchase quantities recalculate the expense total");
            }, "purchase-breakdown.png");
            Check(Data.Entries.Count == beforeItems + 1 && Data.Entries.Last().Amount == expected && Data.Entries.Last().Items.Count == savedFood.Count, "Saved-purchase bundle records exact item breakdown");
        }
        foreach (var preset in Data.Presets.Where(p => p.Price == null).ToList())
        {
            var testPreset = preset; int priorCount = Data.Entries.Count;
            Exercise(() => QuickPurchase(testPreset), "Save transaction", f =>
            {
                var price = Field<TextBox>(f, "Item unit price");
                Check(string.IsNullOrWhiteSpace(price.Text), testPreset.Name + " starts with a blank price"); price.Text = "299";
                var scoped = Data.CustomColumns.Where(c => c.CategoryId == testPreset.CategoryId).ToList();
                foreach (var column in scoped)
                {
                    var input = Field<TextBox>(f, column.Name + (column.IsRequired ? " (required)" : " (optional)"));
                    var choice = column.Suggestions.LastOrDefault() ?? "Someone else";
                    var button = Descendants<Button>(f.Body).FirstOrDefault(b => b.Content as string == choice && b.IsVisible);
                    if (button != null) button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); else input.Text = choice;
                    Check(input.Text == choice, column.Name + " quick choice fills its field");
                }
            }, Data.Categories.Single(c => c.Id == preset.CategoryId).Name == "Mobile recharge" ? "mobile-recharge.png" : preset.CategoryId == pet.Id ? "blank-price-purchase.png" : null);
            Check(Data.Entries.Count == priorCount + 1 && Data.Entries.Last().Amount == 299 && testPreset.Price == null, testPreset.Name + " records the entered price without inventing a usual price");
        }
        Navigate("Overview"); Width = 1060; Height = 760; UpdateLayout(); Capture("compact-layout.png", this);
        Check(ActualWidth >= 1060, "Compact desktop layout renders");
        Navigate("Transactions"); Capture("compact-transactions.png", this);
        Check(Descendants<ScrollViewer>(ledgerRows!).Single().ScrollableWidth == 0 && Descendants<TextBlock>(ledgerRows!).Any(t => t.Text == "BALANCE BEFORE"), "Compact ledger fits both balance columns");
        month = new DateTime(2026, 3, 1); Navigate("Calendar"); Capture("calendar-six-weeks.png", this);
        Check(Descendants<Button>(body).Count(b => System.Windows.Automation.AutomationProperties.GetName(b).Contains("transactions")) == 42, "Six-week month fits a complete calendar grid");
        Navigate("Reports"); Capture("reports-compact.png", this);
        File.WriteAllLines(Path.Combine(directory, "ui-check.txt"), checks.Append("All nine views, reports, first-run state and both colour modes rendered. Isolated preview data only."));
    }
    private static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T value) yield return value;
            foreach (var descendant in Descendants<T>(child)) yield return descendant;
        }
    }
}
