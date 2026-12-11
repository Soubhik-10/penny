using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Windows;

namespace Penny;

public partial class App : Application
{
    private Mutex? instanceMutex;
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        bool demo = e.Args.Contains("--demo");
        var overridePath = e.Args.FirstOrDefault(a => a.StartsWith("--data-dir="))?[11..];
        string defaultDirectory = !demo && File.Exists(Path.Combine(AppContext.BaseDirectory, "installed.flag"))
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Penny", "Data")
            : Path.Combine(AppContext.BaseDirectory, demo ? "PreviewData" : "Data");
        string directory = overridePath ?? defaultDirectory;
        directory = Path.GetFullPath(directory);
        string key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(directory.ToUpperInvariant())))[..20];
        instanceMutex = new Mutex(true, "Local\\PennyBudget-" + key, out bool created);
        if (!created)
        {
            MessageBox.Show("Penny is already open for this data folder. Switch to the existing window.", "Penny");
            Shutdown(); return;
        }
        var store = new Store(directory);
        BudgetData data;
        try
        {
            data = store.Load();
            if (demo && !File.Exists(store.FilePath)) data = DemoData.Create();
            Ledger.PostDue(data, DateTime.Today);
            store.Save(data);
        }
        catch (Exception ex)
        {
            string backup = store.FilePath + ".bak";
            if (File.Exists(backup) && MessageBox.Show("Penny couldn't open the ledger. Your file has been left in place.\n\n" + ex.Message + "\n\nRestore the last automatic backup?", "Penny · recover data", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes)
            {
                try
                {
                    data = Store.Parse(File.ReadAllText(backup));
                    if (File.Exists(store.FilePath)) File.Copy(store.FilePath, store.FilePath + ".unreadable-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"), true);
                    store.Save(data);
                }
                catch (Exception recovery) { MessageBox.Show(recovery.Message, "Recovery failed"); Shutdown(); return; }
            }
            else { MessageBox.Show("Penny couldn't start.\n\n" + ex.Message + "\n\nCheck that the data folder is writable.", "Penny"); Shutdown(); return; }
        }
        DispatcherUnhandledException += (_, args) =>
        {
            MessageBox.Show("That action couldn't be completed.\n\n" + args.Exception.Message, "Penny", MessageBoxButton.OK, MessageBoxImage.Warning);
            args.Handled = true;
        };
        ThemeManager.Apply(data.Theme);
        MainWindow = new MainWindow(store, data, demo);
        MainWindow.Show();
        var previewPath = e.Args.FirstOrDefault(a => a.StartsWith("--screenshots="))?[14..];
        if (previewPath != null && demo && overridePath != null)
        {
            Dispatcher.BeginInvoke(() =>
            {
                try { ((MainWindow)MainWindow).RenderPreviews(previewPath); }
                catch (Exception error) { Directory.CreateDirectory(previewPath); File.WriteAllText(Path.Combine(previewPath, "ui-error.txt"), error.ToString()); }
                Shutdown();
            }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        }
    }
    protected override void OnExit(ExitEventArgs e) { instanceMutex?.Dispose(); base.OnExit(e); }
}

internal static class DemoData
{
    public static BudgetData Create()
    {
        var d = BudgetData.New(); d.UserName = "Alex";
        var start = Ledger.MonthStart(DateTime.Today);
        d.TrackingStartDate = start.AddMonths(-1);
        d.Accounts[0].Name = "Everyday account"; d.Accounts[0].Bank = "Primary bank"; d.Accounts[0].OpeningBalance = 18450;
        d.Accounts[1].Bank = "Second bank"; d.Accounts[1].OpeningBalance = 35000;
        foreach (var a in d.Accounts) a.OpeningDate = start.AddMonths(-1);
        void Add(string title, decimal amount, int day, string category, EntryKind kind = EntryKind.Expense, int account = 0)
        {
            d.Entries.Add(new() { Title = title, Amount = amount, Date = start.AddDays(Math.Min(day - 1, DateTime.Today.Day - 1)),
                CategoryId = d.Categories.First(c => c.Name == category).Id, AccountId = d.Accounts[account].Id, Kind = kind });
        }
        Add("Monthly salary", 85000, 1, "Salary", EntryKind.Income);
        Add("Apartment rent", 18000, 2, "Rent & bills"); Add("Weekly groceries", 2460, 3, "Groceries");
        Add("Pet food restock", 1850, 6, "Pet food"); Add("Steam winter picks", 1299, 7, "Steam purchases");
        Add("Coffee & a catch-up", 480, 8, "Eating out"); Add("Internet", 899, 9, "Subscriptions");
        d.Entries.Add(new() { Title = "Monthly savings", Amount = 15000, Date = start.AddDays(Math.Min(3, DateTime.Today.Day - 1)), Kind = EntryKind.Transfer, AccountId = d.Accounts[0].Id, ToAccountId = d.Accounts[1].Id });
        foreach (var c in d.Categories.Where(c => !c.IsIncome)) d.Budgets[Ledger.BudgetKey(start, c.Id)] = c.Name switch { "Rent & bills" => 20000, "Groceries" => 8000, "Pet food" => 3000, "Steam purchases" => 2500, "Eating out" => 4000, _ => 2000 };
        d.Rules.Add(new() { Title = "Monthly salary", Amount = 85000, Kind = EntryKind.Income, AccountId = d.Accounts[0].Id, CategoryId = d.Categories.First(c => c.Name == "Salary").Id, StartDate = start.AddMonths(1), Frequency = Frequency.Monthly });
        d.Rules.Add(new() { Title = "Pet food delivery", Amount = 1850, Kind = EntryKind.Expense, AccountId = d.Accounts[0].Id, CategoryId = d.Categories.First(c => c.Name == "Pet food").Id, StartDate = DateTime.Today.AddDays(4) });
        d.Goals.Add(new() { Name = "Emergency fund", Target = 150000, Saved = 50000, DueDate = DateTime.Today.AddMonths(8), Color = "#279684" });
        d.Goals.Add(new() { Name = "Next adventure", Target = 60000, Saved = 18000, DueDate = DateTime.Today.AddMonths(5), Color = "#7864D9" });
        return d;
    }
}
