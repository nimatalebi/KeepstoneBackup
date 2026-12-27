using NT.KeepstoneBackup.Core.Models;
using NT.KeepstoneBackup.Core.Scheduling;

namespace NT.KeepstoneBackup.WinForms.Infrastructure;

internal static class ManagerStyle
{
    internal static bool Dark => SystemColors.Window.GetBrightness() < .5f;
    internal static Color Canvas => Dark ? Color.FromArgb(25,33,46) : Color.FromArgb(242,246,251);
    internal static Color Tint => Dark ? Color.FromArgb(36,61,87) : Color.FromArgb(222,235,255);
    internal static Color Accent => Dark ? Color.FromArgb(155,201,255) : Color.FromArgb(26,83,166);
    internal static Color Primary => Color.FromArgb(26,88,181);
    internal static Color Ink => Dark ? Color.WhiteSmoke : Color.FromArgb(29,48,74);
    internal static string T(string en, string fa) => Localizer.IsPersian ? fa : en;

    internal static string ScheduleText(ScheduleDefinition schedule)
    {
        if (!Localizer.IsPersian) return ScheduleCalculator.Describe(schedule);
        string[] days = ["یکشنبه", "دوشنبه", "سه‌شنبه", "چهارشنبه", "پنجشنبه", "جمعه", "شنبه"];
        var time = schedule.TimeOfDay.ToString(@"hh\:mm");
        return schedule.Kind switch
        {
            ScheduleKind.Daily => $"هر روز ساعت {time}",
            ScheduleKind.Weekly => string.Join("، ", schedule.DaysOfWeek.Order().Select(d => days[(int)d])) + " • " + time,
            ScheduleKind.Manual => "دستی",
            _ => ScheduleCalculator.Describe(schedule)
        };
    }

    internal static void FormGrid(TableLayoutPanel grid)
    {
        grid.BackColor = SystemColors.Window;
        grid.Padding = new Padding(18, 12, 18, 12);
        foreach (Control c in grid.Controls)
        {
            if (c is Label heading && heading.Font.Bold)
            {
                heading.ForeColor = Accent;
                heading.Font = new Font("Segoe UI", 11, FontStyle.Bold);
                heading.Padding = new Padding(0, 9, 0, 5);
            }
            if (c is TextBox or ComboBox or NumericUpDown) c.Margin = new Padding(3, 5, 3, 6);
        }
    }

    internal static void Style(Button b, bool primary = false)
    {
        b.FlatStyle = FlatStyle.Flat;
        b.FlatAppearance.BorderSize = 0;
        b.Cursor = Cursors.Hand;
        b.BackColor = primary ? Primary : SystemColors.Window;
        b.ForeColor = primary ? Color.White : Ink;
        b.FlatAppearance.MouseOverBackColor = primary ? Color.FromArgb(20,69,148) : Tint;
        b.UseVisualStyleBackColor = false;
    }

    internal static void Select(Button b, bool active)
    {
        b.BackColor = active ? Tint : SystemColors.Window;
        b.ForeColor = active ? Accent : Ink;
    }
}
