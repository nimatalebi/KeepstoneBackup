using NT.KeepstoneBackup.Core.Configuration;
using NT.KeepstoneBackup.Core.Models;
using NT.KeepstoneBackup.WinForms.Infrastructure;

namespace NT.KeepstoneBackup.WinForms.Forms;

internal sealed class FieldReviewForm : Form
{
    private readonly CheckedListBox _list = new() { Dock = DockStyle.Fill, CheckOnClick = true, HorizontalScrollbar = true };
    private readonly List<JobField> _fields;
    public JobField[] Selected => _list.CheckedIndices.Cast<int>().Select(i => _fields[i]).ToArray();

    public FieldReviewForm(IReadOnlyList<BackupJob> targets, IEnumerable<JobField> fields,
        HashSet<JobField> changed, bool groupMode, BackupJob? edited = null, int spacing = 0)
    {
        Localizer.Attach(this);
        Text = edited == null ? "Reset to group defaults" : Localizer.F("Review changes · {0} jobs", targets.Count);
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(625, 490);
        MinimumSize = new Size(490, 235);
        var apply = new ActionButton { Width = 145, Height = 32, Enabled = false, Text = "Apply", DialogResult = DialogResult.OK };
        var cancel = new ActionButton { Width = 100, Height = 32, Text = "Cancel", DialogResult = DialogResult.Cancel };
        var footer = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 48, FlowDirection = FlowDirection.RightToLeft };
        footer.Controls.AddRange([cancel, apply]);
        Controls.Add(_list);
        Controls.Add(footer);
        Controls.Add(new Label { Dock = DockStyle.Top, Height = 64, Padding = new Padding(6),
            Text = Localizer.T("Only checked fields will change.") + Environment.NewLine +
                string.Join(", ", targets.Take(5).Select(j => j.Name)) + (targets.Count > 5 ? " …" : "") });
        AcceptButton = apply;
        CancelButton = cancel;
        _list.ItemCheck += (_, e) => apply.Enabled = _list.CheckedItems.Count + (e.NewValue == CheckState.Checked ? 1 : -1) > 0;
        _fields = fields.OrderByDescending(changed.Contains).ToList();
        void AddField(JobField field)
        {
            var label = LabelFor(field);
            if (edited != null)
            {
                label += "   " + Localizer.T(Describe(edited, field, spacing));
                var count = targets.Count(j => j.Group?.Overrides.Contains(field) == true);
                if (groupMode && count > 0) label += "   · " + Localizer.F("{0} overrides kept", count);
                if (!groupMode && targets.Skip(1).Any(j => JobGroups.Different(j, targets[0], field)))
                    label += "   · " + Localizer.T("Mixed values");
            }
            _list.Items.Add(label, changed.Contains(field));
        }

        var compact = changed.Count > 0 && changed.Count < _fields.Count;
        foreach (var field in _fields.Take(compact ? changed.Count : _fields.Count)) AddField(field);
        if (compact)
        {
            ClientSize = new Size(625, Math.Min(490, 170 + changed.Count * 24));
            var showAll = new ActionButton { Width = 175, Height = 32, Text = "Show all fields" };
            showAll.Click += (_, _) =>
            {
                foreach (var field in _fields.Skip(changed.Count)) AddField(field);
                showAll.Visible = false;
                Height = Math.Max(Height, 520);
            };
            footer.Controls.Add(showAll);
        }
    }

    internal static string LabelFor(JobField field) =>
        Localizer.T(System.Text.RegularExpressions.Regex.Replace(field.ToString(), "([a-z])([A-Z])", "$1 $2"));

    private static string Describe(BackupJob j, JobField field, int spacing) => field switch
    {
        JobField.Schedule => j.Schedule.Kind is ScheduleKind.Daily or ScheduleKind.Weekly
            ? $"{j.Schedule.Kind} {j.Schedule.TimeOfDay:hh\\:mm} (+{spacing} min)" : $"{j.Schedule.Kind} {j.Schedule.CronExpression}",
        JobField.UploadWindow => j.Schedule.UploadWindow ?? "—",
        JobField.CatchUpMissedRuns => j.Schedule.CatchUpMissedRuns.ToString(),
        JobField.Destinations => string.Join(", ", j.Destinations.Select(d => d.Name)),
        JobField.Connection or JobField.HealthCheckUrl => "••••",
        JobField.Encryption => j.Processing.Encrypt ? j.Processing.EncryptionMode.ToString() : Localizer.T("Off"),
        JobField.Compression => j.Processing.Compression.ToString(),
        JobField.VerifyArchive => j.Processing.VerifyArchive.ToString(),
        JobField.Deduplicate => j.Processing.Deduplicate.ToString(),
        JobField.SplitSizeMb => j.Processing.SplitSizeMb.ToString(),
        JobField.KeepDays => j.Retention.KeepDays.ToString(),
        JobField.KeepLast => j.Retention.KeepLast.ToString(),
        JobField.KeepDaily => j.Retention.KeepDaily.ToString(),
        JobField.KeepWeekly => j.Retention.KeepWeekly.ToString(),
        JobField.KeepMonthly => j.Retention.KeepMonthly.ToString(),
        JobField.KeepYearly => j.Retention.KeepYearly.ToString(),
        JobField.MaxAttempts => j.Retry.MaxAttempts.ToString(),
        JobField.InitialDelaySeconds => j.Retry.InitialDelaySeconds.ToString(),
        JobField.BackoffMultiplier => j.Retry.BackoffMultiplier.ToString(),
        JobField.OnFailure => j.Notifications.OnFailure.ToString(),
        JobField.OnSuccess => j.Notifications.OnSuccess.ToString(),
        JobField.EmailTo => j.Notifications.EmailTo ?? "—",
        JobField.AlertIfNoSuccessForHours => j.Notifications.AlertIfNoSuccessForHours.ToString(),
        _ => ""
    };
}
