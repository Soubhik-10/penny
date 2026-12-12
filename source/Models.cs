using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Penny;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum EntryKind { Expense, Income, Transfer, Adjustment }
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum Frequency { Monthly, Weekly, Yearly }

public sealed class BankAccount
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "Bank account";
    public string Bank { get; set; } = "Add your bank name";
    public decimal OpeningBalance { get; set; }
    public DateTime OpeningDate { get; set; } = new(DateTime.Today.Year, DateTime.Today.Month, 1);
    public string Color { get; set; } = "#7864D9";
    public bool IsSalaryAccount { get; set; }
    public override string ToString() => Name;
}

public sealed class Category
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "Category";
    public string Icon { get; set; } = "✦";
    public string Color { get; set; } = "#7864D9";
    public bool IsIncome { get; set; }
    public override string ToString() => $"{Icon}  {Name}";
}

public sealed class Entry
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public EntryKind Kind { get; set; }
    public string Title { get; set; } = "";
    public decimal Amount { get; set; }
    public DateTime Date { get; set; } = DateTime.Today;
    public string AccountId { get; set; } = "";
    public string? ToAccountId { get; set; }
    public string? CategoryId { get; set; }
    public string Notes { get; set; } = "";
    public string? RuleId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public Dictionary<string, string> Fields { get; set; } = [];
    public List<PurchaseLine> Items { get; set; } = [];
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? ConfirmedByUser { get; set; }
}

public sealed class PurchasePreset
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "";
    public string CategoryId { get; set; } = "";
    public decimal? Price { get; set; }
    public string? RecurringRuleId { get; set; }
    public PurchaseLine Line() => new() { PresetId = Id, Name = Name, UnitPrice = Price ?? 0 };
}

public sealed class PurchaseLine
{
    public string? PresetId { get; set; }
    public string Name { get; set; } = "";
    public decimal UnitPrice { get; set; }
    public decimal Quantity { get; set; } = 1;
    [JsonIgnore] public decimal Total => decimal.Round(UnitPrice * Quantity, 2, MidpointRounding.AwayFromZero);
    public PurchaseLine Copy() => new() { PresetId = PresetId, Name = Name, UnitPrice = UnitPrice, Quantity = Quantity };
}

public sealed class CustomColumn
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "";
    public string? CategoryId { get; set; }
    public List<string> Suggestions { get; set; } = [];
    public bool IsRequired { get; set; }
}

public sealed class RecurringRule
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Title { get; set; } = "";
    public EntryKind Kind { get; set; }
    public decimal Amount { get; set; }
    public string AccountId { get; set; } = "";
    public string? ToAccountId { get; set; }
    public string? CategoryId { get; set; }
    public Frequency Frequency { get; set; }
    public DateTime StartDate { get; set; } = DateTime.Today;
    public DateTime? EndDate { get; set; }
    public int OccurrenceIndex { get; set; }
    public bool Enabled { get; set; } = true;
    public string Notes { get; set; } = "";
    public Dictionary<string, string> Fields { get; set; } = [];
    public List<PurchaseLine> Items { get; set; } = [];
    [JsonIgnore] public DateTime NextDate => Occurrence(OccurrenceIndex);
    public DateTime Occurrence(int index) => Frequency switch
    {
        Frequency.Weekly => StartDate.Date.AddDays(7L * index),
        Frequency.Yearly => StartDate.Date.AddYears(index),
        _ => StartDate.Date.AddMonths(index)
    };
}

public sealed class Goal
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "";
    public decimal Target { get; set; }
    public decimal Saved { get; set; }
    public DateTime DueDate { get; set; } = DateTime.Today.AddMonths(6);
    public string Color { get; set; } = "#7864D9";
}

public sealed class BudgetData
{
    public int Version { get; set; } = 1;
    public string Currency { get; set; } = "INR";
    public string UserName { get; set; } = "";
    public bool AmountColors { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool HideBalanceChanges { get; set; }
    public string Theme { get; set; } = "Purple";
    public DateTime TrackingStartDate { get; set; } = new(1900, 1, 1);
    public List<string> CheckedDays { get; set; } = [];
    public List<BankAccount> Accounts { get; set; } = [];
    public List<Category> Categories { get; set; } = [];
    public List<Entry> Entries { get; set; } = [];
    public List<RecurringRule> Rules { get; set; } = [];
    public List<Goal> Goals { get; set; } = [];
    public Dictionary<string, decimal> Budgets { get; set; } = [];
    public List<CustomColumn> CustomColumns { get; set; } = [];
    public List<string> VisibleColumns { get; set; } = ["Date", "Category", "Account"];
    public List<PurchasePreset> Presets { get; set; } = [];

    public static BudgetData New()
    {
        var d = new BudgetData { TrackingStartDate = DateTime.Today };
        d.Accounts.Add(new() { Name = "Everyday account", Color = "#7864D9" });
        d.Accounts.Add(new() { Name = "Savings account", Color = "#279684" });
        (string name, string icon, string color, bool income)[] defaults = [
            ("Salary", "💼", "#279684", true), ("Freelance", "✦", "#5E83C8", true), ("Other income", "↙", "#82A757", true),
            ("Groceries", "🥬", "#A89E45", false), ("Amazon groceries", "🛒", "#D39036", false), ("Eating out", "🍜", "#C28168", false),
            ("Pet food", "🐾", "#A578CC", false), ("Steam purchases", "🎮", "#6689C8", false),
            ("Genshin · Battle Pass", "🎟", "#5F86D4", false), ("Genshin · Welkin", "💎", "#4CAAB9", false),
            ("Animal donations", "♡", "#C57C9C", false), ("Mobile recharge", "☎", "#6C9C8B", false),
            ("Insurance", "⛨", "#6E8FAE", false),
            ("Uber / Rapido", "🚕", "#4C9DA6", false), ("Swiggy / Zomato", "🍱", "#D78B50", false), ("Quick Commerce", "⚡", "#B49B39", false),
            ("Rent & bills", "⌂", "#7383B9", false), ("Transport", "🚗", "#4C9DA6", false),
            ("Subscriptions", "↻", "#CD7991", false), ("Shopping", "🛍", "#B48A61", false),
            ("Health", "✚", "#6CA18D", false), ("Tax", "🧾", "#8E78B6", false), ("Other", "✦", "#9397AB", false)];
        foreach (var x in defaults) d.Categories.Add(new() { Name = x.name, Icon = x.icon, Color = x.color, IsIncome = x.income });
        var mobile = d.Categories.Single(c => c.Name == "Mobile recharge");
        d.CustomColumns.Add(new() { Name = "For whom", CategoryId = mobile.Id, IsRequired = true, Suggestions = ["Me", "Mom"] });
        d.CustomColumns.Add(new() { Name = "Insurance type", CategoryId = d.Categories.Single(c => c.Name == "Insurance").Id, Suggestions = ["Health", "Life", "Vehicle", "Other"] });
        d.CustomColumns.Add(new() { Name = "Ride service", CategoryId = d.Categories.Single(c => c.Name == "Uber / Rapido").Id, Suggestions = ["Uber", "Rapido", "Other"] });
        d.CustomColumns.Add(new() { Name = "Food delivery app", CategoryId = d.Categories.Single(c => c.Name == "Swiggy / Zomato").Id, Suggestions = ["Swiggy", "Zomato", "Other"] });
        d.CustomColumns.Add(new() { Name = "Quick-commerce store", CategoryId = d.Categories.Single(c => c.Name == "Quick Commerce").Id, Suggestions = ["Blinkit", "Zepto", "Instamart", "Other"] });
        return d;
    }
}

public readonly record struct BalanceChange(decimal Before, decimal After);
public sealed record EntryBalances(BalanceChange Account, BalanceChange? Recipient);

public static class Ledger
{
    public const decimal MaxMoney = 999_999_999_999m;
    public static DateTime MonthStart(DateTime date) => new(date.Year, date.Month, 1);
    public static DateTime MonthEnd(DateTime date) => MonthStart(date).AddMonths(1).AddDays(-1);
    public static string BudgetKey(DateTime month, string category) => $"{month:yyyy-MM}|{category}";
    public static decimal Budget(BudgetData d, DateTime month, string category) => d.Budgets.GetValueOrDefault(BudgetKey(month, category));
    public static bool HasFilledDay(BudgetData d, DateTime day) => day.Date < d.TrackingStartDate.Date || d.CheckedDays.Contains(day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)) || d.Entries.Any(e => e.Date.Date == day.Date && (e.ConfirmedByUser == true || (e.ConfirmedByUser == null && e.RuleId == null)));
    public static void CheckIn(BudgetData d, DateTime day)
    {
        if (day.Date < d.TrackingStartDate.Date || day.Date > DateTime.Today) throw new InvalidDataException("Choose a date between the tracking start and today.");
        string key = day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture); if (!d.CheckedDays.Contains(key)) d.CheckedDays.Add(key);
    }
    public static decimal Effect(Entry e, string accountId)
    {
        if (e.Kind == EntryKind.Transfer)
            return e.AccountId == accountId ? -e.Amount : e.ToAccountId == accountId ? e.Amount : 0;
        return e.AccountId != accountId ? 0 : e.Kind == EntryKind.Expense ? -e.Amount : e.Amount;
    }
    public static decimal Balance(BudgetData d, BankAccount account, DateTime through)
    {
        if (through.Date < account.OpeningDate.Date) return 0;
        return account.OpeningBalance + d.Entries
            .Where(e => e.Date.Date >= account.OpeningDate.Date && e.Date.Date <= through.Date)
            .Sum(e => Effect(e, account.Id));
    }
    public static decimal Total(BudgetData d, DateTime through) => d.Accounts.Sum(a => Balance(d, a, through));
    // Same-day entries follow the order they were recorded, even after an edit.
    private static IOrderedEnumerable<Entry> Chronological(IEnumerable<Entry> entries) =>
        entries.OrderBy(e => e.Date.Date).ThenBy(e => e.CreatedAt).ThenBy(e => e.Id, StringComparer.Ordinal);

    public static Dictionary<string, EntryBalances> PostedBalances(BudgetData data, DateTime through)
    {
        var running = data.Accounts.ToDictionary(a => a.Id, a => a.OpeningBalance);
        var changes = new Dictionary<string, EntryBalances>();
        foreach (var entry in Chronological(data.Entries.Where(e => e.Date.Date <= through.Date)))
        {
            BalanceChange Apply(string accountId)
            {
                decimal before = running[accountId];
                running[accountId] += Effect(entry, accountId);
                return new(before, running[accountId]);
            }
            changes.Add(entry.Id, new(Apply(entry.AccountId), entry.Kind == EntryKind.Transfer ? Apply(entry.ToAccountId!) : null));
        }
        return changes;
    }
    public static decimal CarryIn(BudgetData d, BankAccount account, DateTime month, DateTime? today = null)
    {
        var start = MonthStart(month);
        var currentDay = (today ?? DateTime.Today).Date;
        if (account.OpeningDate.Date > MonthEnd(month) || account.OpeningDate.Date > currentDay) return 0;
        var cutoff = start.AddDays(-1) < currentDay ? start.AddDays(-1) : currentDay;
        return account.OpeningDate.Date >= start ? account.OpeningBalance : Balance(d, account, cutoff);
    }
    public static List<Entry> InMonth(BudgetData d, DateTime month, bool postedOnly = true, DateTime? today = null) =>
        Chronological(d.Entries.Where(e => e.Date.Year == month.Year && e.Date.Month == month.Month &&
            (!postedOnly || e.Date.Date <= (today ?? DateTime.Today).Date))).Reverse().ToList();
    public static decimal Spent(BudgetData d, DateTime month, string? category = null) => InMonth(d, month)
        .Where(e => e.Kind == EntryKind.Expense && (category == null || e.CategoryId == category)).Sum(e => e.Amount);

    public static List<Entry> PlannedOccurrences(BudgetData d, DateTime month, DateTime? today = null)
    {
        var start = MonthStart(month); var end = MonthEnd(month); var day = (today ?? DateTime.Today).Date;
        var result = new List<Entry>();
        foreach (var r in d.Rules.Where(r => r.Enabled))
        {
            // Jump close to the requested month before iterating, even for long-lived rules.
            int estimate = r.Frequency switch
            {
                Frequency.Weekly => Math.Max(0, (int)((start - r.StartDate.Date).TotalDays / 7) - 1),
                Frequency.Yearly => Math.Max(0, start.Year - r.StartDate.Year - 1),
                _ => Math.Max(0, (start.Year - r.StartDate.Year) * 12 + start.Month - r.StartDate.Month - 1)
            };
            for (int i = Math.Max(r.OccurrenceIndex, estimate); ; i++)
            {
                var date = r.Occurrence(i);
                if (date > end || (r.EndDate != null && date > r.EndDate.Value.Date)) break;
                if (date < start || date <= day || d.Entries.Any(e => e.RuleId == r.Id && e.Date.Date == date)) continue;
                result.Add(new() { Id = $"planned:{r.Id}:{date:yyyyMMdd}", Kind = r.Kind, Title = r.Title, Amount = r.Amount, Date = date,
                    AccountId = r.AccountId, ToAccountId = r.ToAccountId, CategoryId = r.CategoryId, RuleId = r.Id, Notes = r.Notes, Fields = new(r.Fields), Items = r.Items.Select(i => i.Copy()).ToList(), ConfirmedByUser = false });
            }
        }
        return result.OrderBy(e => e.Date).ToList();
    }

    public static void ValidateEntry(BudgetData d, Entry e)
    {
        if (!Enum.IsDefined(e.Kind)) throw new InvalidDataException("Unknown transaction type.");
        if (e.Date.Date < d.TrackingStartDate.Date) throw new InvalidDataException($"Tracking starts on {d.TrackingStartDate:dd MMM yyyy}. Choose a date on or after the start.");
        if (string.IsNullOrWhiteSpace(e.Title) || e.Title.Length > 120) throw new InvalidDataException("Give the transaction a title (up to 120 characters).");
        if (e.Notes == null || e.Notes.Length > 4000) throw new InvalidDataException("Notes must be under 4,000 characters.");
        if (e.Fields == null || e.Fields.Any(f => !d.CustomColumns.Any(c => c.Id == f.Key) || f.Value == null || f.Value.Length > 250))
            throw new InvalidDataException("Invalid custom field value.");
        if (e.Kind is EntryKind.Expense or EntryKind.Income)
            foreach (var column in d.CustomColumns.Where(c => c.IsRequired && (c.CategoryId == null || c.CategoryId == e.CategoryId)))
                if (string.IsNullOrWhiteSpace(e.Fields.GetValueOrDefault(column.Id))) throw new InvalidDataException("Fill in “" + column.Name + "”.");
        if (e.Items == null || e.Items.Count > 100 || e.Items.Any(i => string.IsNullOrWhiteSpace(i.Name) || i.Name.Length > 100 || i.UnitPrice <= 0 || i.UnitPrice > MaxMoney || i.UnitPrice != decimal.Round(i.UnitPrice, 2) || i.Quantity <= 0 || i.Quantity > 100000))
            throw new InvalidDataException("Give each purchase item a name, positive price and quantity.");
        if (e.Items.Count > 0 && (e.Kind != EntryKind.Expense || e.Items.Sum(i => i.Total) != e.Amount))
            throw new InvalidDataException("The expense amount must equal the sum of its purchase items.");
        if (Math.Abs(e.Amount) > MaxMoney || e.Amount != decimal.Round(e.Amount, 2) || (e.Kind != EntryKind.Adjustment && e.Amount <= 0) || e.Amount == 0)
            throw new InvalidDataException("Enter a valid non-zero amount with up to two decimal places.");
        var account = d.Accounts.SingleOrDefault(a => a.Id == e.AccountId) ?? throw new InvalidDataException("Select a bank account.");
        if (e.Date.Date < account.OpeningDate.Date) throw new InvalidDataException($"This date is before {account.Name}'s opening balance ({account.OpeningDate:dd MMM yyyy}). Edit its opening date first.");
        if (e.Kind == EntryKind.Transfer)
        {
            var other = d.Accounts.SingleOrDefault(a => a.Id == e.ToAccountId) ?? throw new InvalidDataException("Choose the receiving account.");
            if (other.Id == account.Id) throw new InvalidDataException("Choose two different accounts for a transfer.");
            if (e.Date.Date < other.OpeningDate.Date) throw new InvalidDataException("The receiving account's opening date is after this transfer.");
        }
        if (e.Kind is EntryKind.Income or EntryKind.Expense)
        {
            var category = d.Categories.SingleOrDefault(c => c.Id == e.CategoryId) ?? throw new InvalidDataException("Select a category.");
            if (category.IsIncome != (e.Kind == EntryKind.Income)) throw new InvalidDataException("Select a category matching the transaction type.");
        }
    }

    public static int PostDue(BudgetData d, DateTime today)
    {
        // Check every rule first so a malformed rule cannot partly advance the ledger.
        var pending = new List<(RecurringRule rule, int nextIndex, List<Entry> entries)>();
        foreach (var r in d.Rules.Where(r => r.Enabled))
        {
            int i = r.OccurrenceIndex;
            var entries = new List<Entry>();
            while (r.Occurrence(i) <= today.Date && (r.EndDate == null || r.Occurrence(i) <= r.EndDate.Value.Date))
            {
                if (i - r.OccurrenceIndex > 20000) throw new InvalidDataException("Recurring schedule is too large.");
                var date = r.Occurrence(i);
                if (!d.Entries.Any(e => e.RuleId == r.Id && e.Date.Date == date))
                {
                    var e = new Entry { Kind = r.Kind, Title = r.Title, Amount = r.Amount, Date = date, AccountId = r.AccountId,
                        ToAccountId = r.ToAccountId, CategoryId = r.CategoryId, RuleId = r.Id, Notes = r.Notes, Fields = new(r.Fields), Items = r.Items.Select(i => i.Copy()).ToList(), ConfirmedByUser = false };
                    ValidateEntry(d, e);
                    entries.Add(e);
                }
                i++;
            }
            pending.Add((r, i, entries));
        }
        foreach (var p in pending) { p.rule.OccurrenceIndex = p.nextIndex; d.Entries.AddRange(p.entries); }
        return pending.Sum(p => p.entries.Count);
    }

    public static void Validate(BudgetData d)
    {
        if (d.Version != 1) throw new InvalidDataException("Unsupported backup version.");
        if (d.Accounts == null || d.Categories == null || d.Entries == null || d.Rules == null || d.Goals == null || d.Budgets == null || d.CustomColumns == null || d.VisibleColumns == null || d.Presets == null || d.CheckedDays == null)
            throw new InvalidDataException("The backup is missing required data.");
        if (d.Accounts.Count != 2) throw new InvalidDataException("This ledger needs exactly two bank accounts.");
        if (d.Currency is not ("INR" or "USD" or "EUR" or "GBP")) throw new InvalidDataException("Unsupported currency.");
        if (!ThemeCatalog.All.Any(t => t.Name == d.Theme)) throw new InvalidDataException("Choose a supported app theme.");
        static void Unique(IEnumerable<string> ids)
        {
            var list = ids.ToList();
            if (list.Any(string.IsNullOrWhiteSpace) || list.Distinct().Count() != list.Count) throw new InvalidDataException("The backup contains missing or duplicate IDs.");
        }
        Unique(d.Accounts.Select(a => a.Id)); Unique(d.Categories.Select(c => c.Id)); Unique(d.Entries.Select(e => e.Id));
        Unique(d.Rules.Select(r => r.Id)); Unique(d.Goals.Select(g => g.Id));
        Unique(d.CustomColumns.Select(c => c.Id)); Unique(d.VisibleColumns);
        Unique(d.Presets.Select(p => p.Id));
        if (d.TrackingStartDate.Year < 1900 || d.TrackingStartDate.Year > 2200 || d.CheckedDays.Distinct().Count() != d.CheckedDays.Count || d.CheckedDays.Any(day => !DateTime.TryParseExact(day, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) || date.Date < d.TrackingStartDate.Date))
            throw new InvalidDataException("Invalid tracking start date or daily check-in.");
        foreach (var p in d.Presets)
            if (string.IsNullOrWhiteSpace(p.Name) || p.Name.Length > 100 || (p.Price is decimal price && (price <= 0 || price > MaxMoney || price != decimal.Round(price, 2))) || !d.Categories.Any(c => c.Id == p.CategoryId && !c.IsIncome) || (p.RecurringRuleId != null && (p.Price == null || !d.Rules.Any(r => r.Id == p.RecurringRuleId && r.Kind == EntryKind.Expense && r.CategoryId == p.CategoryId))))
                throw new InvalidDataException("A frequent purchase needs a name, expense category and a positive price if one is set.");
        foreach (var column in d.CustomColumns)
            if (column.Suggestions == null || column.Suggestions.Count > 20 || column.Suggestions.Any(s => string.IsNullOrWhiteSpace(s) || s.Length > 40) || (column.CategoryId != null && !d.Categories.Any(c => c.Id == column.CategoryId))) throw new InvalidDataException("Invalid column choices or category.");
        if (d.CustomColumns.Count > 20 || d.CustomColumns.Any(c => string.IsNullOrWhiteSpace(c.Name) || c.Name.Length > 40) || d.CustomColumns.Select(c => c.Name.ToUpperInvariant()).Distinct().Count() != d.CustomColumns.Count)
            throw new InvalidDataException("Use up to 20 custom columns with unique names (up to 40 characters).");
        if (d.VisibleColumns.Any(c => c is not ("Date" or "Category" or "Account" or "Notes") && !d.CustomColumns.Any(f => "custom:" + f.Id == c)))
            throw new InvalidDataException("Unknown visible column.");
        static bool Color(string c) => c != null && System.Text.RegularExpressions.Regex.IsMatch(c, "^#[0-9A-Fa-f]{6}$");
        foreach (var a in d.Accounts)
            if (string.IsNullOrWhiteSpace(a.Name) || a.Name.Length > 60 || !Color(a.Color) || Math.Abs(a.OpeningBalance) > MaxMoney || a.OpeningBalance != decimal.Round(a.OpeningBalance, 2))
                throw new InvalidDataException("Invalid account details.");
        foreach (var c in d.Categories)
            if (string.IsNullOrWhiteSpace(c.Name) || c.Name.Length > 50 || string.IsNullOrWhiteSpace(c.Icon) || c.Icon.Length > 8 || !Color(c.Color))
                throw new InvalidDataException("Invalid category details.");
        foreach (var e in d.Entries) ValidateEntry(d, e);
        foreach (var r in d.Rules)
        {
            if (!Enum.IsDefined(r.Frequency) || r.Kind == EntryKind.Adjustment || r.OccurrenceIndex < 0 || r.OccurrenceIndex > 20000 || r.StartDate.Year < 1900 || r.StartDate.Year > 2200 || (r.EndDate != null && r.EndDate < r.StartDate))
                throw new InvalidDataException("Invalid recurring schedule.");
            _ = r.NextDate;
            ValidateEntry(d, new() { Title = r.Title, Amount = r.Amount, Kind = r.Kind, AccountId = r.AccountId, ToAccountId = r.ToAccountId, CategoryId = r.CategoryId, Date = r.StartDate, Notes = r.Notes, Fields = r.Fields, Items = r.Items });
        }
        foreach (var g in d.Goals)
            if (string.IsNullOrWhiteSpace(g.Name) || g.Name.Length > 80 || g.Target <= 0 || g.Target > MaxMoney || g.Saved < 0 || g.Saved > MaxMoney || !Color(g.Color)) throw new InvalidDataException("Invalid savings goal.");
        foreach (var b in d.Budgets)
        {
            var parts = b.Key.Split('|');
            if (parts.Length != 2 || !DateTime.TryParseExact(parts[0], "yyyy-MM", CultureInfo.InvariantCulture, DateTimeStyles.None, out _) || !d.Categories.Any(c => c.Id == parts[1] && !c.IsIncome) || b.Value < 0 || b.Value > MaxMoney || b.Value != decimal.Round(b.Value, 2))
                throw new InvalidDataException("Invalid monthly budget.");
        }
    }
}

public sealed class Store(string directory)
{
    public string DirectoryPath { get; } = directory;
    public string FilePath => Path.Combine(DirectoryPath, "ledger.json");
    public static JsonSerializerOptions JsonOptions { get; } = new() { WriteIndented = true, PropertyNameCaseInsensitive = false };
    public static BudgetData Parse(string json)
    {
        var d = JsonSerializer.Deserialize<BudgetData>(json, JsonOptions) ?? throw new InvalidDataException("Empty backup.");
        Ledger.Validate(d);
        return d;
    }
    public BudgetData Load() => File.Exists(FilePath) ? Parse(File.ReadAllText(FilePath)) : BudgetData.New();
    public void Save(BudgetData d)
    {
        Ledger.Validate(d);
        Directory.CreateDirectory(DirectoryPath);
        var temp = FilePath + ".tmp";
        using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            JsonSerializer.Serialize(stream, d, JsonOptions);
            stream.Flush(true);
        }
        if (File.Exists(FilePath)) File.Replace(temp, FilePath, FilePath + ".bak");
        else File.Move(temp, FilePath);
    }
    public static BudgetData Clone(BudgetData d) => Parse(JsonSerializer.Serialize(d, JsonOptions));
}

// Decimal-only expression parser: no code execution, no floating-point money.
public static class AmountMath
{
    public static decimal Evaluate(string text)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length > 160) throw new FormatException("Enter an amount or a short calculation.");
        var p = new Parser(text.Replace(",", "").Replace("×", "*").Replace("÷", "/"));
        var value = p.Expression();
        p.Skip();
        if (!p.Done) throw new FormatException("Use numbers, +, −, *, / and brackets.");
        if (Math.Abs(value) > Ledger.MaxMoney) throw new FormatException("That amount is too large.");
        return decimal.Round(value, 2, MidpointRounding.AwayFromZero);
    }
    private sealed class Parser(string s)
    {
        int pos, depth;
        public bool Done => pos == s.Length;
        public void Skip() { while (pos < s.Length && char.IsWhiteSpace(s[pos])) pos++; }
        bool Eat(char c) { Skip(); if (pos < s.Length && s[pos] == c) { pos++; return true; } return false; }
        public decimal Expression()
        {
            decimal n = Term();
            while (true) { if (Eat('+')) n += Term(); else if (Eat('-') || Eat('−')) n -= Term(); else return n; }
        }
        decimal Term()
        {
            decimal n = Factor();
            while (true) { if (Eat('*')) n *= Factor(); else if (Eat('/')) n /= Factor(); else return n; }
        }
        decimal Factor()
        {
            if (++depth > 24) throw new FormatException("That calculation has too many nested brackets.");
            try
            {
                if (Eat('+')) return Factor();
                if (Eat('-') || Eat('−')) return -Factor();
                if (Eat('(')) { var n = Expression(); if (!Eat(')')) throw new FormatException("Close the bracket."); return n; }
                Skip(); int start = pos;
                while (pos < s.Length && (char.IsAsciiDigit(s[pos]) || s[pos] == '.')) pos++;
                if (start == pos || !decimal.TryParse(s[start..pos], NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var v)) throw new FormatException("Enter a valid number.");
                return v;
            }
            finally { depth--; }
        }
    }
}
