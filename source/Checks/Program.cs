using Penny;
using System.Text.Json;

int assertions = 0;
void Equal<T>(T expected, T actual, string label)
{
    assertions++;
    if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new Exception($"{label}: expected {expected}, got {actual}");
}
void Reject(Action action, string label)
{
    assertions++;
    try { action(); } catch { return; }
    throw new Exception(label + ": should have been rejected");
}
BudgetData Fresh()
{
    var d = BudgetData.New();
    d.TrackingStartDate = new(2024, 1, 1);
    foreach (var a in d.Accounts) a.OpeningDate = new(2024, 1, 1);
    return d;
}
Entry Add(BudgetData d, EntryKind kind, decimal amount, DateTime date, int account = 0, int other = 1)
{
    var e = new Entry { Title = "Test entry", Kind = kind, Amount = amount, Date = date, AccountId = d.Accounts[account].Id,
        ToAccountId = kind == EntryKind.Transfer ? d.Accounts[other].Id : null,
        CategoryId = kind is EntryKind.Expense or EntryKind.Income ? d.Categories.First(c => c.IsIncome == (kind == EntryKind.Income)).Id : null };
    Ledger.ValidateEntry(d, e); d.Entries.Add(e); return e;
}

// Calculation input, precedence, signed values, rounding, and malformed expressions.
foreach (var (expression, expected) in new (string, decimal)[] {
    ("799 * 2", 1598), ("(1200 + 450) / 2", 825), ("45,000 + 1,200", 46200),
    ("2+3*4", 14), ("100/3", 33.33m), (".005", .01m), ("-25+10", -15),
    ("5 × 2 ÷ 4", 2.5m), ("−2 * (-4)", 8), ("0.1+0.2", .3m) })
    Equal(expected, AmountMath.Evaluate(expression), "Amount: " + expression);
foreach (string expression in new[] { "", "1/0", "1+", "(2*3", "2..5", "12abc", "1e9", "999999999999*10", new string('(', 30) + "1" + new string(')', 30) })
    Reject(() => AmountMath.Evaluate(expression), "Invalid calculation " + expression);

// Complete two-bank ledger: salary, expenses on both accounts, transfer, correction, carry-forward.
var ledger = Fresh(); var jan = new DateTime(2026, 1, 1); var janEnd = new DateTime(2026, 1, 31);
ledger.Accounts[0].OpeningBalance = 1000; ledger.Accounts[1].OpeningBalance = 500;
Add(ledger, EntryKind.Income, 5000, jan); Add(ledger, EntryKind.Expense, 120.35m, jan.AddDays(1));
Add(ledger, EntryKind.Expense, 80.20m, jan.AddDays(2), account: 1);
decimal beforeTransfer = Ledger.Total(ledger, janEnd);
var transfer = Add(ledger, EntryKind.Transfer, 750, jan.AddDays(3));
Equal(beforeTransfer, Ledger.Total(ledger, janEnd), "Transfer conserves total balance");
Add(ledger, EntryKind.Adjustment, -10, jan.AddDays(4));
Add(ledger, EntryKind.Income, 1000, jan.AddMonths(1));
Equal(5119.65m, Ledger.Balance(ledger, ledger.Accounts[0], janEnd), "Everyday balance");
Equal(1169.80m, Ledger.Balance(ledger, ledger.Accounts[1], janEnd), "Savings balance");
Equal(6289.45m, Ledger.Total(ledger, janEnd), "Combined balance");
Equal(200.55m, Ledger.Spent(ledger, jan), "Transfers and adjustments excluded from expenses");
Equal(5119.65m, Ledger.CarryIn(ledger, ledger.Accounts[0], jan.AddMonths(1)), "Automatic prior balance");
var history = Ledger.PostedBalances(ledger, janEnd);
Equal(new BalanceChange(5879.65m, 5129.65m), history[transfer.Id].Account, "Transfer debits the sender");
Equal(new BalanceChange(419.80m, 1169.80m), history[transfer.Id].Recipient!.Value, "Transfer credits the recipient");
Equal(new BalanceChange(5129.65m, 5119.65m), history[ledger.Entries[4].Id].Account, "Signed correction after transfer");
Equal(false, history.ContainsKey(ledger.Entries.Last().Id), "Future income has no posted balance");
ledger.Entries.Remove(transfer);
Equal(5869.65m, Ledger.Balance(ledger, ledger.Accounts[0], janEnd), "Deleting transfer restores source");
Equal(419.80m, Ledger.Balance(ledger, ledger.Accounts[1], janEnd), "Deleting transfer restores receiver");
decimal bankActual = 5800, correction = bankActual - Ledger.Balance(ledger, ledger.Accounts[0], janEnd);
Add(ledger, EntryKind.Adjustment, correction, janEnd);
Equal(bankActual, Ledger.Balance(ledger, ledger.Accounts[0], janEnd), "Reconciliation matches bank");
Equal(200.55m, Ledger.Spent(ledger, jan), "Reconciliation does not change spending");
Ledger.Validate(ledger);

// Backdated entries change later balances even when the displayed month excludes them.
var nextMonth = jan.AddMonths(1);
var later = ledger.Entries.Single(e => e.Date == nextMonth);
later.CreatedAt = nextMonth.AddHours(10);
var earlier = Add(ledger, EntryKind.Expense, 1.25m, nextMonth);
earlier.CreatedAt = nextMonth.AddHours(9);
var backdated = Add(ledger, EntryKind.Income, 10, janEnd);
history = Ledger.PostedBalances(ledger, nextMonth);
Equal(new BalanceChange(5810, 5808.75m), history[earlier.Id].Account, "Opening includes corrections, deletion and backdated income");
Equal(new BalanceChange(5808.75m, 6808.75m), history[later.Id].Account, "Same-day balance follows creation time");
backdated.Amount = 20;
Equal(6818.75m, Ledger.PostedBalances(ledger, nextMonth)[later.Id].Account.After, "Historical edits recalculate later months");
earlier.CreatedAt = later.CreatedAt;
var tied = Ledger.InMonth(ledger, nextMonth, today: nextMonth);
Equal(Ledger.Balance(ledger, ledger.Accounts[0], nextMonth), Ledger.PostedBalances(ledger, nextMonth)[tied.First().Id].Account.After, "Tied timestamps follow the visible ledger order");

// Dates, scheduling, account/category constraints, and independent monthly budgets.
var dates = Fresh(); dates.Accounts[0].OpeningDate = jan;
Add(dates, EntryKind.Expense, 10, jan.AddDays(3)); Add(dates, EntryKind.Expense, 20, jan.AddDays(20));
Equal(1, Ledger.InMonth(dates, jan, today: jan.AddDays(14)).Count, "Future entries not posted early");
Equal(2, Ledger.InMonth(dates, jan, postedOnly: false).Count, "Scheduled entries remain visible");
Equal(-10m, Ledger.Balance(dates, dates.Accounts[0], jan.AddDays(14)), "Future balance cutoff");
Equal(-10m, Ledger.CarryIn(dates, dates.Accounts[0], jan.AddMonths(1), today: jan.AddDays(14)), "Future month's carry excludes scheduled entries");
Equal(0m, Ledger.Balance(dates, dates.Accounts[0], jan.AddDays(-1)), "Not open yet");
Reject(() => Add(dates, EntryKind.Expense, 1, jan.AddDays(-1)), "Pre-opening transaction");
Reject(() => Add(dates, EntryKind.Transfer, 10, jan, other: 0), "Self transfer");
Reject(() => Add(dates, EntryKind.Expense, 0, jan), "Zero amount");
Reject(() => Add(dates, EntryKind.Expense, -10, jan), "Negative expense");
Reject(() => Add(dates, EntryKind.Expense, 1.001m, jan), "Fractional pennies");
var expense = dates.Entries[0]; string oldCategory = expense.CategoryId!;
expense.CategoryId = dates.Categories.First(c => c.IsIncome).Id;
Reject(() => Ledger.Validate(dates), "Income category on expense"); expense.CategoryId = oldCategory;
dates.Budgets[Ledger.BudgetKey(jan, oldCategory)] = 50;
dates.Budgets[Ledger.BudgetKey(jan.AddMonths(1), oldCategory)] = 80;
Equal(50m, Ledger.Budget(dates, jan, oldCategory), "January budget");
Equal(80m, Ledger.Budget(dates, jan.AddMonths(1), oldCategory), "February budget");

// Month ends, leap years, catch-up, duplicate prevention, pause/resume and end dates.
var recurring = Fresh(); var salary = recurring.Categories.First(c => c.IsIncome);
var rule = new RecurringRule { Title = "Salary", Kind = EntryKind.Income, Amount = 100, AccountId = recurring.Accounts[0].Id, CategoryId = salary.Id, StartDate = new(2026, 1, 31) };
recurring.Rules.Add(rule);
Equal(new DateTime(2026, 2, 28), rule.Occurrence(1), "Short month clamps");
Equal(new DateTime(2026, 3, 31), rule.Occurrence(2), "Original day restored");
Equal(3, Ledger.PostDue(recurring, new(2026, 3, 31)), "Catch up all due salary");
Equal(300m, Ledger.Total(recurring, new(2026, 3, 31)), "Catch-up affects balance once");
Equal(0, Ledger.PostDue(recurring, new(2026, 3, 31)), "No repeat on recheck");
var roundTrip = Store.Clone(recurring);
Equal(0, Ledger.PostDue(roundTrip, new(2026, 3, 31)), "No repeat after restart");
recurring.Entries.RemoveAt(0);
Equal(0, Ledger.PostDue(recurring, new(2026, 3, 31)), "Deleted occurrence stays deleted");
rule.Enabled = false;
Equal(0, Ledger.PostDue(recurring, new(2026, 5, 31)), "Paused schedule");
rule.Enabled = true; rule.EndDate = new(2026, 4, 30);
Equal(1, Ledger.PostDue(recurring, new(2026, 5, 31)), "End date respected on resume");
var leap = new RecurringRule { StartDate = new(2024, 2, 29), Frequency = Frequency.Yearly };
Equal(new DateTime(2025, 2, 28), leap.Occurrence(1), "Leap year clamp");
Equal(new DateTime(2028, 2, 29), leap.Occurrence(4), "Leap day restored");
var weekly = new RecurringRule { StartDate = new(2026, 12, 28), Frequency = Frequency.Weekly };
Equal(new DateTime(2027, 1, 4), weekly.Occurrence(1), "Weekly year boundary");
Ledger.Validate(recurring);

// Calendar forecasts are read-only, respect schedules, and never double-count a stored entry.
var forecastLedger = Fresh(); var forecastColumn = new CustomColumn { Name = "Store" }; forecastLedger.CustomColumns.Add(forecastColumn);
var forecastRule = new RecurringRule { Title = "Month-end salary", Kind = EntryKind.Income, Amount = 100, AccountId = forecastLedger.Accounts[0].Id,
    CategoryId = forecastLedger.Categories.First(c => c.IsIncome).Id, StartDate = new(2026, 1, 31), Notes = "Forecast note", Fields = new() { [forecastColumn.Id] = "Payroll" } };
forecastLedger.Rules.Add(forecastRule);
var forecast = Ledger.PlannedOccurrences(forecastLedger, jan, today: jan.AddDays(9));
Equal(1, forecast.Count, "Upcoming occurrence shown in calendar");
Equal(janEnd, forecast[0].Date, "Calendar uses original pay day");
Equal(0, forecastLedger.Entries.Count, "Calendar forecast does not write ledger entries");
Equal(0, forecastRule.OccurrenceIndex, "Calendar forecast does not advance recurring cursor");
Equal("Forecast note", forecast[0].Notes, "Forecast retains notes");
forecast[0].Fields[forecastColumn.Id] = "Changed preview";
Equal("Payroll", forecastRule.Fields[forecastColumn.Id], "Forecast fields do not mutate rule");
Equal(new DateTime(2026, 2, 28), Ledger.PlannedOccurrences(forecastLedger, jan.AddMonths(1), today: jan.AddDays(9))[0].Date, "Calendar clamps shorter months");
Equal(0, Ledger.PlannedOccurrences(forecastLedger, jan, today: janEnd).Count, "Calendar does not forecast posted days");
var stored = Add(forecastLedger, EntryKind.Income, 100, janEnd); stored.RuleId = forecastRule.Id;
Equal(0, Ledger.PlannedOccurrences(forecastLedger, jan, today: jan.AddDays(9)).Count, "Stored scheduled entry is not forecast twice");
forecastRule.Enabled = false;
Equal(0, Ledger.PlannedOccurrences(forecastLedger, jan.AddMonths(1), today: jan.AddDays(9)).Count, "Paused rules excluded from calendar");
forecastRule.Enabled = true; forecastRule.EndDate = new(2026, 2, 28);
Equal(0, Ledger.PlannedOccurrences(forecastLedger, jan.AddMonths(2), today: jan.AddDays(9)).Count, "Forecast respects end date");
Equal(1, Ledger.PlannedOccurrences(forecastLedger, jan.AddMonths(1), today: jan.AddDays(9)).Count, "Forecast includes end date");

// Failed catch-up must not partially post another rule or advance its cursor.
var atomic = Fresh();
atomic.Rules.Add(new() { Title = "Valid", Kind = EntryKind.Income, Amount = 100, AccountId = atomic.Accounts[0].Id, CategoryId = atomic.Categories.First(c => c.IsIncome).Id, StartDate = jan });
atomic.Rules.Add(new() { Title = "Invalid", Kind = EntryKind.Income, Amount = 100, AccountId = "missing", StartDate = jan });
Reject(() => Ledger.PostDue(atomic, jan), "Atomic recurring validation");
Equal(0, atomic.Entries.Count, "No partial entries"); Equal(0, atomic.Rules[0].OccurrenceIndex, "Cursor did not advance");

// Real file persistence, previous-save recovery, validated imports, and failed saves.
string testPath = args.Length > 0 ? args[0] : Path.Combine(Path.GetTempPath(), "Penny-Checks-" + Guid.NewGuid().ToString("N"));
var store = new Store(testPath);
var merchant = new CustomColumn { Name = "Merchant" }; ledger.CustomColumns.Add(merchant);
ledger.VisibleColumns.Add("custom:" + merchant.Id); ledger.Entries[0].Fields[merchant.Id] = "Local store";
ledger.AmountColors = true; store.Save(ledger);
Equal(ledger.Entries.Count, store.Load().Entries.Count, "Persisted transactions");
Equal(true, store.Load().AmountColors, "Persisted colour mode");
Equal("Local store", store.Load().Entries[0].Fields[merchant.Id], "Custom field persisted");
Equal(true, store.Load().VisibleColumns.Contains("custom:" + merchant.Id), "Visible custom column persisted");
ledger.Accounts[0].Name = "Renamed account"; store.Save(ledger);
Equal("Everyday account", Store.Parse(File.ReadAllText(store.FilePath + ".bak")).Accounts[0].Name, "Previous version backed up");
Equal("Renamed account", store.Load().Accounts[0].Name, "Latest version saved");
var invalid = Store.Clone(ledger); invalid.Entries[0].Amount = -1;
Reject(() => store.Save(invalid), "Reject bad save");
Equal("Renamed account", store.Load().Accounts[0].Name, "Failed save left data intact");
var duplicate = Store.Clone(ledger); duplicate.Accounts[1].Id = duplicate.Accounts[0].Id;
Reject(() => Store.Parse(JsonSerializer.Serialize(duplicate, Store.JsonOptions)), "Duplicate account IDs");
Reject(() => Store.Parse("{\"Version\":2}"), "Unknown backup version");
Reject(() => Store.Parse("{broken json"), "Corrupted backup");
var badColumns = Store.Clone(ledger); badColumns.CustomColumns.Add(new() { Name = "merchant" });
Reject(() => Ledger.Validate(badColumns), "Duplicate custom column names");
var badFields = Store.Clone(ledger); badFields.Entries[0].Fields["unknown"] = "invalid";
Reject(() => Ledger.Validate(badFields), "Unknown custom field rejected");

// Itemised purchases keep exact totals and retain historical prices when presets change.
var purchases = Fresh(); var petCategory = purchases.Categories.Single(c => c.Name == "Pet food");
var food = new PurchasePreset { Name = "Sample food", CategoryId = petCategory.Id, Price = 1200 };
purchases.Presets.Add(food);
var itemised = Add(purchases, EntryKind.Expense, 2400, jan); itemised.CategoryId = petCategory.Id;
itemised.Items = [food.Line()]; itemised.Items[0].Quantity = 2; Ledger.Validate(purchases);
Equal(2400m, itemised.Items.Sum(i => i.Total), "Item quantity calculates exact total");
food.Price = 1500;
Equal(1200m, itemised.Items[0].UnitPrice, "Historical item keeps its price");
Equal(1500m, food.Line().UnitPrice, "Next quick purchase uses updated price");
itemised.Amount = 2399; Reject(() => Ledger.Validate(purchases), "Item total mismatch rejected"); itemised.Amount = 2400;
itemised.Items[0].Quantity = 0; Reject(() => Ledger.Validate(purchases), "Zero item quantity rejected"); itemised.Items[0].Quantity = 2;
var itemRoundTrip = Store.Clone(purchases);
Equal(2m, itemRoundTrip.Entries[0].Items[0].Quantity, "Item quantity survives backup round trip");

// Daily completion is independent of financial balances; generated entries do not silence reminders.
var checkins = Fresh();
Equal(false, Ledger.HasFilledDay(checkins, DateTime.Today), "Empty day needs a check-in");
decimal beforeCheckIn = Ledger.Total(checkins, DateTime.Today);
Ledger.CheckIn(checkins, DateTime.Today); Ledger.CheckIn(checkins, DateTime.Today);
Equal(true, Ledger.HasFilledDay(checkins, DateTime.Today), "No-expense day can be marked complete");
Equal(1, checkins.CheckedDays.Count, "Repeated check-in stays unique");
Equal(beforeCheckIn, Ledger.Total(checkins, DateTime.Today), "Check-in does not alter bank balances");
Equal(true, Ledger.HasFilledDay(Store.Clone(checkins), DateTime.Today), "Check-in survives restart");
Reject(() => Ledger.CheckIn(checkins, DateTime.Today.AddDays(1)), "Future check-in rejected");
Reject(() => Ledger.CheckIn(checkins, checkins.TrackingStartDate.AddDays(-1)), "Pre-start check-in rejected");
Equal(true, Ledger.HasFilledDay(checkins, checkins.TrackingStartDate.AddDays(-1)), "Pre-start days are not missing");
Equal(false, Ledger.HasFilledDay(recurring, new(2026, 3, 31)), "Automatic recurring entry alone is not a user check-in");
recurring.Entries.Single(e => e.Date == new DateTime(2026, 3, 31)).ConfirmedByUser = true;
Equal(true, Ledger.HasFilledDay(recurring, new(2026, 3, 31)), "Confirming an automatic entry fills the day");

// Arbitrary-period statistics: inclusive dates, partial tracking, account filters and item rollups.
var statsData = Fresh(); statsData.TrackingStartDate = new(2026, 1, 10);
statsData.Accounts[0].OpeningBalance = 500000; statsData.Accounts[1].OpeningBalance = 250000;
var statsPet = statsData.Categories.Single(c => c.Name == "Pet food");
var statsStart = new DateTime(2026, 1, 10); var statsToday = new DateTime(2026, 2, 2);
var firstPet = Add(statsData, EntryKind.Expense, 100, statsStart.AddHours(23)); firstPet.CategoryId = statsPet.Id;
firstPet.Items = [new() { PresetId = "food", Name = "Original food name", UnitPrice = 100 }];
var secondPet = Add(statsData, EntryKind.Expense, 300, statsStart.AddDays(2), account: 1); secondPet.CategoryId = statsPet.Id;
secondPet.Items = [new() { PresetId = "food", Name = "Updated food name", UnitPrice = 150, Quantity = 2 }];
Add(statsData, EntryKind.Expense, 600, janEnd);
Add(statsData, EntryKind.Income, 2000, jan.AddMonths(1), account: 1);
var lastPet = Add(statsData, EntryKind.Expense, 50, statsToday.AddHours(23)); lastPet.CategoryId = statsPet.Id;
Add(statsData, EntryKind.Expense, 9000, statsToday.AddDays(1));
Add(statsData, EntryKind.Transfer, 7000, statsStart.AddDays(1));
Add(statsData, EntryKind.Adjustment, -2500, statsStart.AddDays(2));
string statsBefore = JsonSerializer.Serialize(statsData, Store.JsonOptions);
var statistics = Reporting.Create(statsData, jan, statsToday, today: statsToday);
Equal(1050m, statistics.Expenses, "Period expense total excludes transfers, corrections, opening balances and future entries");
Equal(2000m, statistics.Income, "Period income across accounts"); Equal(950m, statistics.Net, "Period net income minus spending");
Equal(24, statistics.Days, "Average uses only days since tracking started"); Equal(43.75m, statistics.DailyExpense, "Daily average includes zero-spend days");
Equal(4, statistics.ExpenseCount, "Period expense count"); Equal(1, statistics.IncomeCount, "Period income count");
var expenseStats = statistics.Categories(statsData, EntryKind.Expense);
Equal(2, expenseStats.Count, "Only active expense categories shown by default"); Equal(600m, expenseStats[0].Total, "Categories sorted by total");
Equal(1050m, expenseStats.Sum(c => c.Total), "Category totals reconcile to period spending");
Equal(100m, decimal.Round(expenseStats.Sum(c => c.Share), 8), "Category shares reconcile to 100 percent");
var petStats = expenseStats.Single(c => c.Category.Id == statsPet.Id);
Equal(450m, petStats.Total, "Pet category total"); Equal(3, petStats.Count, "Pet category entry count");
Equal(150m, petStats.Average, "Average per category entry"); Equal(300m, petStats.Largest, "Largest category entry"); Equal(50m, petStats.Smallest, "Smallest category entry");
var itemStats = petStats.Items(); Equal(1, itemStats.Count, "Renamed preset grouped by stable ID");
Equal(3m, itemStats[0].Quantity, "Item quantities summed across purchases"); Equal(400m, itemStats[0].Total, "Item cost uses actual historical prices");
Equal(50m, petStats.Total - itemStats.Sum(i => i.Total), "Unitemised spending stays separate");
Equal(750m, Reporting.Create(statsData, jan, statsToday, statsData.Accounts[0].Id, statsToday).Expenses, "First-account period filter");
var secondBankStats = Reporting.Create(statsData, jan, statsToday, statsData.Accounts[1].Id, statsToday);
Equal(300m, secondBankStats.Expenses, "Second-account expense filter"); Equal(2000m, secondBankStats.Income, "Second-account income filter");
Equal(100m, Reporting.Create(statsData, statsStart.AddHours(12), statsStart, today: statsToday).Expenses, "Single-day inclusive boundary ignores time components");
Equal(0m, Reporting.Create(statsData, statsStart.AddDays(1), statsStart.AddDays(1), today: statsToday).Expenses, "Transfer-only day has no spending");
var beforeTracking = Reporting.Create(statsData, jan, statsStart.AddDays(-1), today: statsToday);
Equal(0, beforeTracking.Days, "Entire pre-start range has no tracked days"); Equal(0m, beforeTracking.DailyExpense, "Empty range does not divide by zero");
var unusedStats = beforeTracking.Categories(statsData, EntryKind.Expense, includeUnused: true);
Equal(statsData.Categories.Count(c => !c.IsIncome), unusedStats.Count, "Unused category option covers all expense categories");
Equal(true, unusedStats.All(c => c.Share == 0 && c.Average == 0 && c.Smallest == 0 && c.Largest == 0), "Unused categories have zero-safe statistics");
Equal(0, Reporting.Create(statsData, statsToday.AddDays(1), statsToday.AddMonths(1), today: statsToday).Entries.Count, "Entire future range excludes scheduled entries");
Equal(1050m, Reporting.Create(statsData, jan, statsToday.AddMonths(1), today: statsToday).Expenses, "Range ending in the future stops at today");
Equal(2000m, statistics.Categories(statsData, EntryKind.Income).Single().Total, "Income categories reported separately");
Equal(statsBefore, JsonSerializer.Serialize(statsData, Store.JsonOptions), "Reports do not modify balances, records or preferences");
Reject(() => Reporting.Create(statsData, statsToday, jan), "Reversed report range rejected");
Reject(() => Reporting.Create(statsData, jan, statsToday, "unknown-account"), "Unknown report account rejected");
Reject(() => statistics.Categories(statsData, EntryKind.Transfer), "Transfers cannot become income or spending categories");

// Theme preferences round-trip independently of financial records.
Equal("Purple", BudgetData.New().Theme, "Default app theme");
Equal(5, ThemeCatalog.All.Select(t => t.Name).Distinct().Count(), "Five distinct app themes");
foreach (var palette in ThemeCatalog.All)
{
    var themed = Store.Clone(ledger); themed.Theme = palette.Name;
    var restored = Store.Clone(themed);
    Equal(palette.Name, restored.Theme, "Theme preference survives restart: " + palette.Name);
    Equal(Ledger.Total(ledger, janEnd), Ledger.Total(restored, janEnd), "Theme does not affect balances: " + palette.Name);
    Equal(true, new[] { palette.Accent, palette.Background, palette.Sidebar, palette.Soft, palette.Border, palette.SidebarSelected }.All(c => System.Text.RegularExpressions.Regex.IsMatch(c, "^#[0-9A-F]{6}$")), "Theme palette colours are valid: " + palette.Name);
}
var unsupportedTheme = Store.Clone(ledger); unsupportedTheme.Theme = "Unknown";
Reject(() => Ledger.Validate(unsupportedTheme), "Unknown theme rejected on import");
Console.WriteLine($"PASS · {assertions} assertions: money maths, two-account ledger, transfers, corrections, carry-forward, dates, budgets, recurring schedules, persistence and import validation.");
