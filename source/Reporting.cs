using System.IO;

namespace Penny;

public sealed record PurchaseStatistics(string Name, decimal Quantity, decimal Total);

public sealed class CategoryStatistics(Category category, List<Entry> entries, decimal periodTotal)
{
    public Category Category { get; } = category;
    public IReadOnlyList<Entry> Entries { get; } = entries;
    public int Count => Entries.Count;
    public decimal Total => Entries.Sum(e => e.Amount);
    public decimal Share => periodTotal == 0 ? 0 : Total / periodTotal * 100;
    public decimal Average => Count == 0 ? 0 : Total / Count;
    public decimal Largest => Count == 0 ? 0 : Entries.Max(e => e.Amount);
    public decimal Smallest => Count == 0 ? 0 : Entries.Min(e => e.Amount);
    public List<PurchaseStatistics> Items() => Entries.SelectMany(e => e.Items)
        .GroupBy(i => i.PresetId == null ? "name:" + i.Name.ToUpperInvariant() : "preset:" + i.PresetId)
        .Select(g => new PurchaseStatistics(g.First().Name, g.Sum(i => i.Quantity), g.Sum(i => i.Total)))
        .OrderByDescending(i => i.Total).ThenBy(i => i.Name).ToList();
}

public sealed class PeriodStatistics
{
    public DateTime From { get; init; }
    public DateTime To { get; init; }
    public DateTime EffectiveFrom { get; init; }
    public DateTime EffectiveTo { get; init; }
    public string? AccountId { get; init; }
    public IReadOnlyList<Entry> Entries { get; init; } = [];
    public int Days => EffectiveTo < EffectiveFrom ? 0 : (EffectiveTo - EffectiveFrom).Days + 1;
    public decimal Income => Entries.Where(e => e.Kind == EntryKind.Income).Sum(e => e.Amount);
    public decimal Expenses => Entries.Where(e => e.Kind == EntryKind.Expense).Sum(e => e.Amount);
    public decimal Net => Income - Expenses;
    public int ExpenseCount => Entries.Count(e => e.Kind == EntryKind.Expense);
    public int IncomeCount => Entries.Count(e => e.Kind == EntryKind.Income);
    public decimal DailyExpense => Days == 0 ? 0 : Expenses / Days;

    public List<CategoryStatistics> Categories(BudgetData data, EntryKind kind, bool includeUnused = false)
    {
        if (kind is not (EntryKind.Expense or EntryKind.Income)) throw new InvalidDataException("Choose income or expenses for a category summary.");
        var groups = Entries.Where(e => e.Kind == kind).GroupBy(e => e.CategoryId!).ToDictionary(g => g.Key, g => g.ToList());
        decimal total = kind == EntryKind.Income ? Income : Expenses;
        return data.Categories.Where(c => c.IsIncome == (kind == EntryKind.Income))
            .Select(c => new CategoryStatistics(c, groups.GetValueOrDefault(c.Id) ?? [], total))
            .Where(c => includeUnused || c.Count > 0)
            .OrderByDescending(c => c.Total).ThenBy(c => c.Category.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }
}

public static class Reporting
{
    public static PeriodStatistics Create(BudgetData data, DateTime from, DateTime to, string? accountId = null, DateTime? today = null)
    {
        from = from.Date; to = to.Date;
        if (from > to) throw new InvalidDataException("The start date must be on or before the end date.");
        if (from.Year < 1900 || to.Year > 2200) throw new InvalidDataException("Choose report dates between 1900 and 2200.");
        if (accountId != null && !data.Accounts.Any(a => a.Id == accountId)) throw new InvalidDataException("Choose an existing account.");
        var first = from > data.TrackingStartDate.Date ? from : data.TrackingStartDate.Date;
        var last = to < (today ?? DateTime.Today).Date ? to : (today ?? DateTime.Today).Date;
        return new()
        {
            From = from, To = to, EffectiveFrom = first, EffectiveTo = last, AccountId = accountId,
            Entries = data.Entries.Where(e => e.Date.Date >= first && e.Date.Date <= last &&
                e.Kind is EntryKind.Income or EntryKind.Expense && (accountId == null || e.AccountId == accountId))
                .OrderByDescending(e => e.Date).ThenByDescending(e => e.CreatedAt).ToList()
        };
    }
}
