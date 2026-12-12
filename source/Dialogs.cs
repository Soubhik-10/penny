using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using static Penny.UI;

namespace Penny;

internal sealed class FormWindow : Window
{
    public StackPanel Body { get; } = new();
    private readonly TextBlock error = Text("", 12, Red);
    public FormWindow(Window owner, string title, string subtitle, string saveLabel, Action save, bool readOnly = false)
    {
        Style = (Style)Application.Current.FindResource(typeof(Window));
        Owner = owner; Title = "Penny · " + title; Width = 540; SizeToContent = SizeToContent.Height;
        MaxHeight = Math.Max(520, Math.Min(SystemParameters.WorkArea.Height - 70, owner.ActualHeight - 60)); MinHeight = 300;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false;
        var root = new DockPanel { Margin = new(28) };
        var heading = Stack(Text(title, 25, Ink, FontWeights.SemiBold), Gap(6), Text(subtitle, 12, Muted), Gap(22));
        DockPanel.SetDock(heading, Dock.Top); root.Children.Add(heading);
        error.Visibility = Visibility.Collapsed; error.Margin = new(0, 10, 0, 12);
        var submit = Button(saveLabel, () =>
        {
            try { save(); DialogResult = true; }
            catch (Exception ex) { error.Text = ex.Message; error.Visibility = Visibility.Visible; }
        }, true);
        submit.IsDefault = true;
        var cancel = Button(readOnly ? "Close" : "Cancel", () => DialogResult = false); cancel.IsCancel = true;
        var buttons = readOnly ? Row(cancel) : Row(cancel, Space(10), submit); buttons.HorizontalAlignment = HorizontalAlignment.Right;
        var footer = Stack(error, Gap(18), buttons);
        DockPanel.SetDock(footer, Dock.Bottom); root.Children.Add(footer);
        root.Children.Add(new ScrollViewer { Content = Body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled });
        Content = root;
    }
    public TextBox Input(string label, string value = "", bool multiline = false)
    {
        var t = new TextBox { Text = value, MaxLength = multiline ? 4000 : 160 };
        if (multiline) { t.AcceptsReturn = true; t.TextWrapping = TextWrapping.Wrap; t.Height = 75; t.VerticalScrollBarVisibility = ScrollBarVisibility.Auto; }
        AddField(label, t); return t;
    }
    public (TextBox field, Func<decimal> value) Amount(string label, decimal? initial = null)
    {
        var t = Input(label, initial.HasValue ? Number(initial.Value) : "");
        var hint = Text("Try 799 * 2 or (1200 + 450) / 2", 11, Muted); hint.Margin = new(0, -7, 0, 13);
        t.TextChanged += (_, _) =>
        {
            try { hint.Text = "= " + AmountMath.Evaluate(t.Text).ToString("N2") + "  ·  calculated automatically"; hint.Foreground = Brush(Green); }
            catch { hint.Text = string.IsNullOrWhiteSpace(t.Text) ? t.IsReadOnly ? "Enter the item prices below to calculate the total" : "Try 799 * 2 or (1200 + 450) / 2" : "Finish the calculation to see the amount"; hint.Foreground = Brush(Muted); }
        };
        Body.Children.Add(hint); return (t, () => AmountMath.Evaluate(t.Text));
    }
    public ComboBox Select<T>(string label, IEnumerable<T> items, T? selected = default)
    {
        var list = items.ToList();
        var c = new ComboBox { ItemsSource = list, SelectedItem = selected };
        if (c.SelectedIndex < 0 && list.Count > 0) c.SelectedIndex = 0;
        AddField(label, c); return c;
    }
    public DatePicker Date(string label, DateTime date)
    {
        var p = new DatePicker { SelectedDate = date.Date }; AddField(label, p); return p;
    }
    public StackPanel AddField(string label, UIElement input)
    {
        Name(input, label);
        var l = Text(label, 12, "#626279", FontWeights.SemiBold);
        var panel = Stack(l, Gap(7), input, Gap(14)); Body.Children.Add(panel); return panel;
    }
    public void Hint(string text) { var t = Text(text, 12, Muted); t.Margin = new(0, 4, 0, 12); Body.Children.Add(t); }
}

public partial class MainWindow
{
    private void EntryDialog(Entry? existing = null, EntryKind initialKind = EntryKind.Expense, string? initialCategory = null, RecurringRule? rule = null, bool schedule = false, DateTime? initialDate = null, IEnumerable<PurchaseLine>? initialItems = null)
    {
        bool isRule = schedule || rule != null;
        string titleText = isRule ? rule == null ? "New recurring item" : "Edit recurring item" : existing == null ? "Add a transaction" : "Edit transaction";
        FormWindow f = null!;
        ComboBox kind = null!, account = null!, recipient = null!, category = null!, frequency = null!;
        TextBox title = null!, notes = null!;
        Func<decimal> amount = null!;
        DatePicker date = null!, end = null!;
        CheckBox repeat = null!, hasEnd = null!;
        var customInputs = new Dictionary<string, TextBox>();
        PurchaseEditor purchases = null!;
        var startItems = (rule?.Items ?? existing?.Items ?? initialItems?.ToList() ?? []).Select(i => i.Copy()).ToList();
        f = new(this, titleText, isRule ? "Automatically added to your ledger when due. No bank payments are made." : "Choose an account. Penny handles the balance maths.", isRule ? "Save schedule" : "Save transaction", () =>
        {
            var k = (EntryKind)kind.SelectedItem;
            if (rule != null && k != EntryKind.Expense && Data.Presets.Any(p => p.RecurringRuleId == rule.Id)) throw new InvalidDataException("This schedule is linked to a frequent expense. Keep it as an expense or remove the schedule first.");
            var a = (BankAccount?)account.SelectedItem ?? throw new InvalidDataException("Choose an account.");
            var selectedDate = date.SelectedDate ?? throw new InvalidDataException("Choose a valid date.");
            var itemValues = k == EntryKind.Expense ? purchases.Read() : [];
            decimal value = itemValues.Count > 0 ? itemValues.Sum(i => i.Total) : amount();
            var entry = new Entry { Id = existing?.Id ?? Guid.NewGuid().ToString("N"), Title = title.Text.Trim(), Kind = k, Amount = value,
                Date = selectedDate.Date, AccountId = a.Id, ToAccountId = k == EntryKind.Transfer ? ((BankAccount?)recipient.SelectedItem)?.Id : null,
                CategoryId = k is EntryKind.Expense or EntryKind.Income ? ((Category?)category.SelectedItem)?.Id : null,
                Notes = notes.Text.Trim(), CreatedAt = existing?.CreatedAt ?? DateTime.Now, RuleId = existing?.RuleId, ConfirmedByUser = true,
                Fields = customInputs.Where(x => Data.CustomColumns.Any(c => c.Id == x.Key && (c.CategoryId == null || c.CategoryId == ((Category?)category.SelectedItem)?.Id))).ToDictionary(x => x.Key, x => x.Value.Text.Trim()), Items = itemValues };
            Ledger.ValidateEntry(Data, entry);
            if (isRule || repeat.IsChecked == true)
            {
                if (k == EntryKind.Adjustment) throw new InvalidDataException("Balance corrections cannot repeat.");
                var endDate = hasEnd.IsChecked == true ? end.SelectedDate ?? throw new InvalidDataException("Choose an end date.") : (DateTime?)null;
                if (endDate != null && endDate < selectedDate) throw new InvalidDataException("The end date must be on or after the start date.");
                Commit(() =>
                {
                    var r = new RecurringRule { Id = rule?.Id ?? Guid.NewGuid().ToString("N"), Title = entry.Title, Kind = k, Amount = value, AccountId = a.Id,
                        ToAccountId = entry.ToAccountId, CategoryId = entry.CategoryId, StartDate = selectedDate.Date,
                        EndDate = endDate, Frequency = (Frequency)frequency.SelectedItem, Enabled = rule?.Enabled ?? true, Notes = entry.Notes, Fields = entry.Fields, Items = entry.Items };
                    if (rule != null) Data.Rules.RemoveAll(x => x.Id == rule.Id);
                    Data.Rules.Add(r);
                    foreach (var p in Data.Presets.Where(p => p.RecurringRuleId == r.Id)) { p.CategoryId = r.CategoryId!; p.Price = r.Items.FirstOrDefault(i => i.PresetId == p.Id)?.UnitPrice ?? r.Amount; }
                    Ledger.PostDue(Data, DateTime.Today);
                }, "Recurring schedule saved");
            }
            else Commit(() =>
            {
                if (existing != null) Data.Entries.RemoveAll(e => e.Id == existing.Id);
                Data.Entries.Add(entry);
            }, existing == null ? "Transaction added" : "Transaction updated");
        });
        var kinds = existing?.Kind == EntryKind.Adjustment ? Enum.GetValues<EntryKind>() : [EntryKind.Expense, EntryKind.Income, EntryKind.Transfer];
        kind = f.Select("Type", kinds, rule?.Kind ?? existing?.Kind ?? initialKind);
        title = f.Input("Title", rule?.Title ?? existing?.Title ?? (initialKind == EntryKind.Transfer ? "Account transfer" : startItems.Count == 1 ? startItems[0].Name : initialCategory != null ? Data.Categories.FirstOrDefault(c => c.Id == initialCategory)?.Name ?? "" : "")); title.MaxLength = 120;
        var am = f.Amount("Amount · numbers or a calculation", rule?.Amount ?? existing?.Amount ?? (startItems.Count > 0 && startItems.All(i => i.UnitPrice > 0) ? startItems.Sum(i => i.Total) : null)); amount = am.value;
        account = f.Select("Bank account", Data.Accounts, Data.Accounts.FirstOrDefault(a => a.Id == (rule?.AccountId ?? existing?.AccountId)) ?? (initialKind == EntryKind.Income ? Data.Accounts.FirstOrDefault(a => a.IsSalaryAccount) : null) ?? Data.Accounts[0]);
        recipient = new ComboBox { ItemsSource = Data.Accounts, SelectedItem = Data.Accounts.FirstOrDefault(a => a.Id == (rule?.ToAccountId ?? existing?.ToAccountId)) ?? Data.Accounts[1] };
        var recipientPanel = f.AddField("To account", recipient);
        account.SelectionChanged += (_, _) =>
        {
            if (account.SelectedItem is BankAccount source && recipient.SelectedItem is BankAccount destination && source.Id == destination.Id)
                recipient.SelectedItem = Data.Accounts.First(a => a.Id != source.Id);
        };
        category = new ComboBox(); var categoryPanel = f.AddField("Category", category);
        var fieldPanels = new List<(CustomColumn column, StackPanel panel)>();
        foreach (var column in Data.CustomColumns)
        {
            var input = f.Input(column.Name + (column.IsRequired ? " (required)" : " (optional)"), rule?.Fields.GetValueOrDefault(column.Id) ?? existing?.Fields.GetValueOrDefault(column.Id) ?? "");
            input.MaxLength = 250; customInputs[column.Id] = input;
            var field = (StackPanel)input.Parent; f.Body.Children.Remove(field);
            var group = Stack(field);
            if (column.Suggestions.Count > 0)
            {
                var choices = new WrapPanel { Margin = new(0, -5, 0, 14) };
                foreach (var choice in column.Suggestions) { var b = Button(choice, () => { input.Text = choice; input.Focus(); }); b.Padding = new(12, 6, 12, 6); b.Margin = new(0, 0, 7, 0); b.FontSize = 11; choices.Children.Add(b); }
                group.Children.Add(choices);
            }
            fieldPanels.Add((column, group)); f.Body.Children.Add(group);
        }
        void RefreshFields()
        {
            foreach (var field in fieldPanels) field.panel.Visibility = (EntryKind)kind.SelectedItem is EntryKind.Income or EntryKind.Expense && (field.column.CategoryId == null || field.column.CategoryId == (category.SelectedItem as Category)?.Id) ? Visibility.Visible : Visibility.Collapsed;
        }
        void RefreshKind()
        {
            var k = (EntryKind)kind.SelectedItem;
            var selectedId = (category.SelectedItem as Category)?.Id ?? rule?.CategoryId ?? existing?.CategoryId ?? initialCategory;
            var available = Data.Categories.Where(c => c.IsIncome == (k == EntryKind.Income)).ToList();
            category.ItemsSource = available; category.SelectedItem = available.FirstOrDefault(c => c.Id == selectedId) ?? available.FirstOrDefault();
            categoryPanel.Visibility = k is EntryKind.Expense or EntryKind.Income ? Visibility.Visible : Visibility.Collapsed;
            recipientPanel.Visibility = k == EntryKind.Transfer ? Visibility.Visible : Visibility.Collapsed;
            if (purchases != null) { purchases.Panel.Visibility = k == EntryKind.Expense ? Visibility.Visible : Visibility.Collapsed; am.field.IsReadOnly = k == EntryKind.Expense && purchases.HasItems; if (k == EntryKind.Expense) purchases.Recalculate(); }
            RefreshFields();
        }
        kind.SelectionChanged += (_, _) => RefreshKind(); RefreshKind();
        purchases = new PurchaseEditor(Data, startItems, (hasItems, total) => { am.field.IsReadOnly = hasItems && (EntryKind)kind.SelectedItem == EntryKind.Expense; if (total != null) am.field.Text = Number(total.Value); else if (hasItems) am.field.Text = ""; });
        category.SelectionChanged += (_, _) => { purchases.SetCategory((category.SelectedItem as Category)?.Id); RefreshFields(); if (existing == null && rule == null && string.IsNullOrWhiteSpace(title.Text)) title.Text = (category.SelectedItem as Category)?.Name ?? ""; };
        purchases.SetCategory((category.SelectedItem as Category)?.Id); purchases.Panel.Visibility = (EntryKind)kind.SelectedItem == EntryKind.Expense ? Visibility.Visible : Visibility.Collapsed; f.Body.Children.Add(purchases.Panel);
        date = f.Date(rule != null ? "Next occurrence · posted entries stay unchanged" : isRule ? "First occurrence" : "Date", rule?.NextDate ?? existing?.Date ?? initialDate ?? DateTime.Today);
        notes = f.Input("Notes (optional)", rule?.Notes ?? existing?.Notes ?? "", true);
        repeat = new CheckBox { Content = "Repeat automatically", IsChecked = isRule, Margin = new(0, 2, 0, 14), Foreground = Brush(Ink) };
        if (!isRule && existing == null) f.Body.Children.Add(repeat);
        var recurrencePanel = new StackPanel();
        int start = f.Body.Children.Count;
        frequency = f.Select("Repeat", Enum.GetValues<Frequency>(), rule?.Frequency ?? Frequency.Monthly);
        hasEnd = new CheckBox { Content = "Stop after a date", IsChecked = rule?.EndDate != null, Margin = new(0, 0, 0, 10) }; f.Body.Children.Add(hasEnd);
        end = f.Date("Last allowed occurrence", rule?.EndDate ?? DateTime.Today.AddYears(1));
        end.IsEnabled = hasEnd.IsChecked == true;
        hasEnd.Checked += (_, _) => end.IsEnabled = true; hasEnd.Unchecked += (_, _) => end.IsEnabled = false;
        while (f.Body.Children.Count > start) { var child = f.Body.Children[start]; f.Body.Children.RemoveAt(start); recurrencePanel.Children.Add(child); }
        f.Body.Children.Add(recurrencePanel);
        void RepeatVisibility() => recurrencePanel.Visibility = isRule || (existing == null && repeat.IsChecked == true) ? Visibility.Visible : Visibility.Collapsed;
        repeat.Checked += (_, _) => RepeatVisibility(); repeat.Unchecked += (_, _) => RepeatVisibility(); RepeatVisibility();
        f.Hint("Future-dated entries stay scheduled until their date. Amounts round to two decimal places.");
        f.Loaded += (_, _) => title.Focus(); f.ShowDialog();
    }

    private void AccountDialog(BankAccount account)
    {
        FormWindow f = null!; TextBox name = null!, bank = null!; Func<decimal> opening = null!; DatePicker date = null!; CheckBox salary = null!;
        f = new(this, "Account details", "The opening balance is your balance before entries on that date.", "Save account", () =>
        {
            var n = name.Text.Trim(); if (n.Length == 0 || n.Length > 60) throw new InvalidDataException("Enter an account name (up to 60 characters).");
            var day = date.SelectedDate ?? throw new InvalidDataException("Choose an opening date.");
            var related = Data.Entries.Where(e => e.AccountId == account.Id || e.ToAccountId == account.Id).ToList();
            if (related.Any(e => e.Date.Date < day.Date) || Data.Rules.Any(r => (r.AccountId == account.Id || r.ToAccountId == account.Id) && r.StartDate.Date < day.Date))
                throw new InvalidDataException("Keep the opening date on or before this account's earliest transaction or schedule.");
            var value = opening();
            Commit(() => { var a = Data.Accounts.Single(x => x.Id == account.Id); a.Name = n; a.Bank = bank.Text.Trim(); a.OpeningBalance = value; a.OpeningDate = day.Date; a.IsSalaryAccount = salary.IsChecked == true; }, "Account updated");
        });
        name = f.Input("Account name", account.Name); name.MaxLength = 60;
        bank = f.Input("Bank name / label (optional)", account.Bank); bank.MaxLength = 60;
        opening = f.Amount("Opening / prior balance", account.OpeningBalance).value;
        date = f.Date("Opening balance date", account.OpeningDate);
        salary = new CheckBox { Content = "This is my salary account", IsChecked = account.IsSalaryAccount, Margin = new(0, 0, 0, 12) }; f.Body.Children.Add(salary);
        f.Hint("Use Reconcile balance for a later correction. Changing this starting amount recalculates the account's entire history.");
        f.ShowDialog();
    }

    private void ReconcileDialog(BankAccount account)
    {
        FormWindow f = null!; Func<decimal> actual = null!; DatePicker date = null!; TextBox note = null!;
        f = new(this, "Reconcile balance", "Enter the actual end-of-day balance shown by your bank.", "Update balance", () =>
        {
            var day = date.SelectedDate ?? throw new InvalidDataException("Choose a date.");
            if (day.Date > DateTime.Today) throw new InvalidDataException("Choose today or an earlier date.");
            if (day.Date < account.OpeningDate.Date) throw new InvalidDataException("Choose a date on or after the opening balance date.");
            var difference = actual() - Ledger.Balance(Data, account, day);
            if (difference == 0) return;
            Commit(() => Data.Entries.Add(new() { Kind = EntryKind.Adjustment, Title = "Balance correction", Amount = difference, AccountId = account.Id, Date = day.Date, Notes = note.Text.Trim() }), "Balance reconciled");
        });
        f.Hint($"{account.Name} · recorded balance today: {Money(Data, Ledger.Balance(Data, account, DateTime.Today))}");
        actual = f.Amount("Actual bank balance", Ledger.Balance(Data, account, DateTime.Today)).value;
        date = f.Date("Balance as of", DateTime.Today); note = f.Input("Reason / note (optional)", "", true);
        f.Hint("Penny records only the difference as a correction. Your opening balance and income / spending totals stay intact. Add this day's transactions first.");
        f.ShowDialog();
    }

    private void CategoryDialog(Category? category = null)
    {
        FormWindow f = null!; TextBox name = null!, icon = null!; ComboBox type = null!, color = null!;
        string[] colors = ["#7864D9", "#279684", "#6689C8", "#D5A14C", "#C28168", "#A578CC", "#CD7991", "#4C9DA6", "#9397AB"];
        f = new(this, category == null ? "Add a category" : "Edit category", "Set the name, type, icon and colour.", "Save category", () =>
        {
            var n = name.Text.Trim(); var i = icon.Text.Trim();
            if (n.Length == 0 || n.Length > 50) throw new InvalidDataException("Use a category name up to 50 characters.");
            if (i.Length == 0 || i.Length > 8) throw new InvalidDataException("Use one short symbol or emoji.");
            bool income = type.SelectedIndex == 1;
            if (category != null && category.IsIncome != income && (Data.Entries.Any(e => e.CategoryId == category.Id) || Data.Rules.Any(r => r.CategoryId == category.Id) || Data.Presets.Any(p => p.CategoryId == category.Id) || Data.Budgets.Keys.Any(k => k.EndsWith("|" + category.Id))))
                throw new InvalidDataException("This category is in use. Keep its type or create a new category.");
            Commit(() =>
            {
                var c = category == null ? new Category() : Data.Categories.Single(x => x.Id == category.Id);
                c.Name = n; c.Icon = i; c.IsIncome = income; c.Color = (string)color.SelectedValue;
                if (category == null) Data.Categories.Add(c);
            }, "Category saved");
        });
        name = f.Input("Category name", category?.Name ?? ""); name.MaxLength = 50;
        icon = f.Input("Icon / emoji", category?.Icon ?? "✦"); icon.MaxLength = 8;
        f.Hint("Try 🐾  🎮  ☕  🛒  💼  ✦  ⌂  ↻");
        type = f.Select("Type", new[] { "Expense", "Income" }, category?.IsIncome == true ? "Income" : "Expense");
        color = f.Select("Accent colour", colors, category?.Color ?? colors[0]);
        var swatches = Row(); foreach (string c in colors) { var b = Button("●", () => color.SelectedItem = c); b.Foreground = Brush(c); b.Padding = new(9, 3, 9, 3); b.Margin = new(0, 0, 4, 0); swatches.Children.Add(b); } f.Body.Children.Add(swatches);
        f.ShowDialog();
    }

    private void BudgetDialog(Category category)
    {
        FormWindow f = null!; Func<decimal> value = null!;
        f = new(this, "Set monthly budget", $"{category.Icon}  {category.Name} · {month:MMMM yyyy}", "Save budget", () =>
        {
            var amount = value(); if (amount < 0) throw new InvalidDataException("The budget must be zero or positive.");
            Commit(() => Data.Budgets[Ledger.BudgetKey(month, category.Id)] = amount, "Monthly budget saved");
        });
        value = f.Amount("Spending limit", Ledger.Budget(Data, month, category.Id)).value;
        f.Hint("This limit applies to the selected month and covers both bank accounts. Zero removes the limit."); f.ShowDialog();
    }

    private void GoalDialog(Goal? goal = null)
    {
        FormWindow f = null!; TextBox name = null!; Func<decimal> target = null!, saved = null!; DatePicker date = null!;
        f = new(this, goal == null ? "Add savings goal" : "Update savings goal", "Planning only · bank balances are unaffected.", "Save goal", () =>
        {
            var n = name.Text.Trim(); var t = target(); var s = saved();
            if (n.Length == 0 || n.Length > 80 || t <= 0 || s < 0) throw new InvalidDataException("Add a name, a positive target and a non-negative saved amount.");
            var day = date.SelectedDate ?? throw new InvalidDataException("Choose a target date.");
            Commit(() =>
            {
                var g = goal == null ? new Goal() : Data.Goals.Single(x => x.Id == goal.Id);
                g.Name = n; g.Target = t; g.Saved = s; g.DueDate = day.Date;
                if (goal == null) Data.Goals.Add(g);
            }, "Savings goal updated");
        });
        name = f.Input("Goal name", goal?.Name ?? ""); name.MaxLength = 80;
        target = f.Amount("Target amount", goal?.Target).value; saved = f.Amount("Amount saved so far", goal?.Saved ?? 0).value;
        date = f.Date("Target date", goal?.DueDate ?? DateTime.Today.AddMonths(6)); f.ShowDialog();
    }

    private void ColumnsDialog()
    {
        FormWindow f = null!; TextBox newName = null!;
        var selected = new Dictionary<string, CheckBox>(); var names = new Dictionary<string, TextBox>();
        var balances = new CheckBox { Content = "Balance before and after (table and CSV)", IsChecked = !Data.HideBalanceChanges, Margin = new(0, 0, 0, 13) };
        f = new(this, "Transaction columns", "Choose visible columns. Title, amount and actions stay visible.", "Save columns", () =>
        {
            var newLabel = newName.Text.Trim();
            var updatedNames = names.ToDictionary(x => x.Key, x => x.Value.Text.Trim());
            if (updatedNames.Values.Any(string.IsNullOrWhiteSpace)) throw new InvalidDataException("Give each custom column a name.");
            var allNames = updatedNames.Values.Concat(newLabel.Length > 0 ? new[] { newLabel } : []).ToList();
            if (allNames.Select(n => n.ToUpperInvariant()).Distinct().Count() != allNames.Count) throw new InvalidDataException("Use a different name for each custom column.");
            if (newLabel.Length > 0 && Data.CustomColumns.Count >= 20) throw new InvalidDataException("You can have up to 20 custom columns.");
            Commit(() =>
            {
                Data.VisibleColumns = selected.Where(x => x.Value.IsChecked == true).Select(x => x.Key).ToList();
                Data.HideBalanceChanges = balances.IsChecked != true;
                foreach (var c in Data.CustomColumns) c.Name = updatedNames[c.Id];
                if (newLabel.Length > 0)
                {
                    var column = new CustomColumn { Name = newLabel }; Data.CustomColumns.Add(column); Data.VisibleColumns.Add("custom:" + column.Id);
                }
            }, "Transaction columns updated");
        });
        foreach (string key in new[] { "Date", "Category", "Account", "Notes" })
        {
            var check = new CheckBox { Content = key, IsChecked = Data.VisibleColumns.Contains(key), Margin = new(0, 0, 0, 13) };
            selected[key] = check; f.Body.Children.Add(check);
        }
        f.Body.Children.Add(balances);
        if (Data.CustomColumns.Count > 0) { f.Body.Children.Add(Divider()); f.Hint("Custom columns · uncheck to hide, edit the name to rename."); }
        foreach (var c in Data.CustomColumns)
        {
            var check = new CheckBox { IsChecked = Data.VisibleColumns.Contains("custom:" + c.Id), VerticalAlignment = VerticalAlignment.Center, Margin = new(0, 0, 12, 0) };
            Name(check, "Show " + c.Name); selected["custom:" + c.Id] = check;
            var input = new TextBox { Text = c.Name, MaxLength = 40 }; Name(input, "Column name: " + c.Name); names[c.Id] = input;
            var row = new DockPanel { Margin = new(0, 0, 0, 12) }; DockPanel.SetDock(check, Dock.Left); row.Children.Add(check); row.Children.Add(input); f.Body.Children.Add(row);
        }
        f.Body.Children.Add(Gap(12)); newName = f.Input("Add a custom column (optional)"); newName.MaxLength = 40;
        f.Hint("Examples: Merchant, Payment method, Who it's for. Custom fields appear in the transaction form and CSV exports. Scroll the table sideways to see extra columns.");
        f.ShowDialog();
    }
}
