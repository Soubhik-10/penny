using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace Penny;

internal sealed class CashFlowChart(BudgetData data, DateTime month) : FrameworkElement
{
    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        if (ActualWidth < 50) return;
        var values = Enumerable.Range(0, 6).Select(i =>
        {
            var date = month.AddMonths(i - 5); var entries = Ledger.InMonth(data, date);
            return (date, income: entries.Where(e => e.Kind == EntryKind.Income).Sum(e => e.Amount), expense: entries.Where(e => e.Kind == EntryKind.Expense).Sum(e => e.Amount));
        }).ToList();
        decimal max = Math.Max(1, values.Max(v => Math.Max(v.income, v.expense)));
        double plotHeight = Math.Max(20, ActualHeight - 38), baseline = plotHeight + 4;
        for (int i = 0; i < 4; i++)
        {
            double y = 4 + i * plotHeight / 3;
            dc.DrawLine(new Pen(UI.Brush(UI.Line), 1) { DashStyle = DashStyles.Dash }, new(0, y), new(ActualWidth, y));
        }
        double slot = ActualWidth / 6;
        for (int i = 0; i < values.Count; i++)
        {
            var v = values[i]; double center = slot * (i + .5), width = Math.Min(16, slot / 4);
            double incomeHeight = Math.Max(v.income == 0 ? 2 : 4, (double)(v.income / max) * (plotHeight - 10));
            double expenseHeight = Math.Max(v.expense == 0 ? 2 : 4, (double)(v.expense / max) * (plotHeight - 10));
            dc.DrawRoundedRectangle(UI.Brush(v.income == 0 ? "#E4EFEA" : UI.Green), null, new Rect(center - width - 3, baseline - incomeHeight, width, incomeHeight), 3, 3);
            dc.DrawRoundedRectangle(UI.Brush(v.expense == 0 ? "#F4E7EA" : "#D9909E"), null, new Rect(center + 3, baseline - expenseHeight, width, expenseHeight), 3, 3);
            var text = new FormattedText(v.date.ToString("MMM"), CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 10.5, UI.Brush(UI.Muted), VisualTreeHelper.GetDpi(this).PixelsPerDip);
            dc.DrawText(text, new(center - text.Width / 2, baseline + 12));
        }
        ToolTip = string.Join("\n", values.Select(v => $"{v.date:MMM yyyy}: income {UI.Money(data, v.income)}, spending {UI.Money(data, v.expense)}"));
    }
}
