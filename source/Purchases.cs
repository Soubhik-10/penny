using System.IO;
using System.Windows;
using System.Windows.Controls;
using static Penny.UI;

namespace Penny;

internal sealed class PurchaseEditor
{
    public Expander Panel { get; }
    private readonly BudgetData data;
    private readonly Action<bool, decimal?> changed;
    private readonly StackPanel rows = new();
    private readonly ComboBox picker = new() { MinWidth = 200 };
    private readonly List<(PurchaseLine original, TextBox name, TextBox quantity, TextBox price, TextBlock total, StackPanel panel)> inputs = [];
    private List<PurchasePreset> available = [];
    public bool HasItems => inputs.Count > 0;
    public void Recalculate() => UpdateTotal();
    public PurchaseEditor(BudgetData data, IEnumerable<PurchaseLine> initial, Action<bool, decimal?> changed)
    {
        this.data = data; this.changed = changed;
        var add = Button("＋ Add", () =>
        {
            if (picker.SelectedIndex < 0) return;
            var preset = available[picker.SelectedIndex];
            var existing = inputs.FindIndex(i => i.original.PresetId == preset.Id);
            if (existing >= 0) inputs[existing].quantity.Text = Number(AmountMath.Evaluate(inputs[existing].quantity.Text) + 1);
            else Add(preset.Line());
        });
        var selection = new DockPanel(); DockPanel.SetDock(add, Dock.Right); selection.Children.Add(add); selection.Children.Add(picker); picker.Margin = new(0, 0, 8, 0);
        var custom = Quiet("＋ Custom item", () => Add(new() { Name = "", UnitPrice = 1 })); custom.HorizontalAlignment = HorizontalAlignment.Left;
        var content = Stack(Gap(10), Text("Choose a saved purchase, or add your own item. Prices here apply to this purchase.", 11, Muted), Gap(9), selection, Gap(10), rows, custom, Gap(10));
        Panel = new Expander { Header = "Item breakdown & frequent purchases", Content = content, Margin = new(0, 0, 0, 15), Foreground = Brush(Ink), FontSize = 12 };
        foreach (var line in initial) Add(line.Copy());
        Panel.IsExpanded = inputs.Count > 0; UpdateTotal();
    }
    public void SetCategory(string? categoryId)
    {
        available = data.Presets.Where(p => p.CategoryId == categoryId && p.RecurringRuleId == null).ToList();
        picker.ItemsSource = available.Select(p => p.Name + " · " + (p.Price.HasValue ? Money(data, p.Price.Value) : "enter price")).ToList(); picker.SelectedIndex = available.Count > 0 ? 0 : -1;
        picker.IsEnabled = available.Count > 0;
    }
    private void Add(PurchaseLine line)
    {
        if (inputs.Count >= 100) throw new InvalidDataException("Use up to 100 items per purchase.");
        var name = new TextBox { Text = line.Name, MaxLength = 100, Padding = new(8, 6, 8, 6) }; Name(name, "Purchase item name");
        var qty = new TextBox { Text = Number(line.Quantity), Width = 50, Padding = new(7, 5, 7, 5) }; Name(qty, "Item quantity");
        var price = new TextBox { Text = line.UnitPrice > 0 ? Number(line.UnitPrice) : "", Width = 90, Padding = new(7, 5, 7, 5) }; Name(price, "Item unit price");
        var total = Text(line.UnitPrice > 0 ? Money(data, line.Total) : "Enter price", 12, Ink, FontWeights.SemiBold);
        var panel = new StackPanel { Margin = new(0, 0, 0, 12) };
        var remove = Quiet("×", () => { inputs.RemoveAll(i => ReferenceEquals(i.panel, panel)); rows.Children.Remove(panel); UpdateTotal(); });
        panel.Children.Add(Between(name, remove)); panel.Children.Add(Gap(6)); panel.Children.Add(Row(Text("Qty", 11, Muted), Space(6), qty, Space(9), Text("×", 11, Muted), Space(9), price, Space(10), Text("=", 11, Muted), Space(10), total));
        inputs.Add((line, name, qty, price, total, panel)); rows.Children.Add(panel);
        qty.TextChanged += (_, _) => UpdateTotal(); price.TextChanged += (_, _) => UpdateTotal(); name.TextChanged += (_, _) => UpdateTotal();
        UpdateTotal();
    }
    public List<PurchaseLine> Read()
    {
        var result = inputs.Select(i => new PurchaseLine { PresetId = i.original.PresetId, Name = i.name.Text.Trim(), Quantity = AmountMath.Evaluate(i.quantity.Text), UnitPrice = AmountMath.Evaluate(i.price.Text) }).ToList();
        if (result.Any(i => i.Name.Length == 0 || i.Quantity <= 0 || i.UnitPrice <= 0)) throw new InvalidDataException("Each purchase item needs a name, positive quantity and price.");
        return result;
    }
    private void UpdateTotal()
    {
        try
        {
            var values = Read(); for (int i = 0; i < values.Count; i++) inputs[i].total.Text = Money(data, values[i].Total);
            changed(inputs.Count > 0, inputs.Count == 0 ? null : values.Sum(i => i.Total));
        }
        catch { changed(inputs.Count > 0, null); }
    }
}

public partial class MainWindow
{
    private void QuickPurchase(PurchasePreset preset)
    {
        if (preset.RecurringRuleId != null) { EntryDialog(rule: Data.Rules.Single(r => r.Id == preset.RecurringRuleId)); return; }
        EntryDialog(initialCategory: preset.CategoryId, initialItems: [preset.Line()]);
    }
    private UIElement FrequentPurchases()
    {
        var wrap = new WrapPanel();
        foreach (var p in Data.Presets.Take(12))
        {
            var c = Data.Categories.First(c => c.Id == p.CategoryId);
            var content = Stack(Text((p.RecurringRuleId != null ? "↻ " : c.Icon + " ") + p.Name, 12, Readable(c.Color), FontWeights.SemiBold), Gap(4), Text((p.Price.HasValue ? Money(Data, p.Price.Value) : "Enter price") + (p.RecurringRuleId != null ? " · on repeat" : " · quick add"), 10.5, Muted));
            var button = Button("", () => QuickPurchase(p)); button.Content = content; button.HorizontalContentAlignment = HorizontalAlignment.Left; button.Margin = new(0, 0, 9, 9); button.ToolTip = p.RecurringRuleId != null ? "Manage this recurring purchase" : "Add this purchase at its saved price"; wrap.Children.Add(button);
        }
        var panel = Stack(Between(Text("Frequent purchases", 16, Ink, FontWeights.SemiBold), Quiet("Manage  →", () => Navigate("Categories"))), Gap(12), wrap);
        foreach (var group in Data.Presets.Where(p => p.RecurringRuleId == null && p.Price.HasValue).GroupBy(p => p.CategoryId).Where(g => g.Count() > 1))
        {
            var category = Data.Categories.Single(c => c.Id == group.Key); var lines = group.Select(p => p.Line()).ToList();
            var button = Quiet($"＋  {category.Name} bundle · {Money(Data, lines.Sum(i => i.Total))}", () => EntryDialog(initialCategory: category.Id, initialItems: lines)); button.HorizontalAlignment = HorizontalAlignment.Left; panel.Children.Add(button);
        }
        return Card(panel, padding: 18);
    }
    private void PresetDialog(PurchasePreset? preset = null)
    {
        FormWindow f = null!; TextBox name = null!, priceInput = null!; ComboBox category = null!; Func<decimal> price = null!;
        f = new(this, preset == null ? "Save a frequent purchase" : "Edit frequent purchase", "Keep a favourite item and its usual price ready to select.", "Save purchase", () =>
        {
            var n = name.Text.Trim(); decimal? value = string.IsNullOrWhiteSpace(priceInput.Text) ? null : price(); var c = category.SelectedItem as Category;
            if (n.Length == 0 || (value.HasValue && value.Value <= 0) || c == null) throw new InvalidDataException("Add an item name, expense category and a positive price if known.");
            if (preset?.RecurringRuleId != null && value == null) throw new InvalidDataException("A recurring purchase needs a price.");
            Commit(() =>
            {
                var p = preset == null ? new PurchasePreset() : Data.Presets.Single(p => p.Id == preset.Id);
                p.Name = n; p.Price = value; p.CategoryId = c.Id;
                if (preset == null) Data.Presets.Add(p);
                if (p.RecurringRuleId != null)
                {
                    var rule = Data.Rules.Single(r => r.Id == p.RecurringRuleId); rule.CategoryId = c.Id;
                    if (rule.Items.Count == 0) rule.Amount = value!.Value;
                    else
                    {
                        var matches = rule.Items.Where(i => i.PresetId == p.Id).ToList();
                        if (matches.Count == 0) throw new InvalidDataException("This schedule has a different item breakdown. Update its price under Recurring.");
                        foreach (var item in matches) { item.UnitPrice = value!.Value; item.Name = n; }
                        rule.Amount = rule.Items.Sum(i => i.Total);
                    }
                }
            }, "Frequent purchase saved");
        });
        name = f.Input("Item name", preset?.Name ?? ""); name.MaxLength = 100;
        category = f.Select("Expense category", Data.Categories.Where(c => !c.IsIncome), Data.Categories.FirstOrDefault(c => c.Id == preset?.CategoryId));
        var priceField = f.Amount("Usual unit price (optional)", preset?.Price); price = priceField.value; priceInput = priceField.field;
        f.Hint("Leave the price blank to enter it each time you record this purchase.");
        f.Hint(preset?.RecurringRuleId != null ? "This item is linked to a recurring schedule. Changing its price updates future scheduled purchases; previous entries keep their original prices." : "Selecting this item fills in its saved price. You can change quantities or prices for an individual purchase."); f.ShowDialog();
    }
}
