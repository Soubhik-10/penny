using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using static Penny.UI;

namespace Penny;

public partial class MainWindow
{
    private UIElement TodayStatus()
    {
        bool filled = Ledger.HasFilledDay(Data, DateTime.Today);
        var row = Row(Pill(filled ? "Today: complete" : "Today: no entry", filled ? Green : Red, filled ? "#E9F5F0" : "#FBEFF1"));
        if (!filled) { row.Children.Add(Space(10)); row.Children.Add(Button("No expenses / check in", () => CheckIn(DateTime.Today))); }
        return row;
    }
    private void CheckIn(DateTime day) => Commit(() => Ledger.CheckIn(Data, day), "Day marked complete");
    private UIElement TrackingSettings()
    {
        var start = new DatePicker { SelectedDate = Data.TrackingStartDate }; Name(start, "Tracking start date");
        var save = Button("Save start date", () =>
        {
            var selected = start.SelectedDate ?? throw new InvalidDataException("Choose a start date.");
            if (selected.Date > DateTime.Today) throw new InvalidDataException("Choose today or an earlier start date.");
            if (Data.Entries.Any(e => e.Date.Date < selected.Date) || Data.Rules.Any(r => r.StartDate.Date < selected.Date)) throw new InvalidDataException("The start date must be on or before your earliest entry or schedule.");
            Commit(() => { Data.TrackingStartDate = selected.Date; Data.CheckedDays.RemoveAll(d => DateTime.ParseExact(d, "yyyy-MM-dd", CultureInfo.InvariantCulture) < selected.Date); }, "Tracking start date saved");
        });
        var controls = new DockPanel(); DockPanel.SetDock(save, Dock.Right); controls.Children.Add(save); start.Margin = new(0, 0, 12, 0); controls.Children.Add(start);
        return Card(Stack(Text("Tracking & daily check-in", 17, Ink, FontWeights.SemiBold), Gap(12), Label("Tracking start date"), Gap(7), controls, Gap(14),
            Text("A manual entry or a day marked complete counts as a filled day. Automatic recurring entries alone do not. Use the calendar to check in on days with no transactions.", 12, Muted), Gap(13), TodayStatus()));
    }
}
