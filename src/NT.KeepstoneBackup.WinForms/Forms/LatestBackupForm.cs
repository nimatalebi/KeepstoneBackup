using NT.KeepstoneBackup.Core.Engine;
using NT.KeepstoneBackup.Core.Models;
using NT.KeepstoneBackup.Core.Sources;
using NT.KeepstoneBackup.WinForms.Infrastructure;

namespace NT.KeepstoneBackup.WinForms.Forms;

internal sealed class LatestBackupForm : Form
{
    private readonly CheckedListBox _list = new() { Dock = DockStyle.Fill, CheckOnClick = true, HorizontalScrollbar = true };
    private readonly Label _status = new() { RightToLeft = RightToLeft.No, Dock = DockStyle.Bottom, Height = 50, Padding = new Padding(6), AutoEllipsis = true };
    private readonly ProgressBar _bar = new() { Dock = DockStyle.Fill };
    private readonly Panel _meter = new() { Dock = DockStyle.Bottom, Height = 22, Padding = new Padding(8, 2, 8, 6), Visible = false };
    private readonly Button _export;
    private readonly Button _cancel;
    private CancellationTokenSource? _active;

    public LatestBackupForm(AppServices services, IReadOnlyList<BackupJob> selected, Func<string, bool> confirm)
    {
        Localizer.Attach(this);
        Text = "Export latest backups";
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(640, 450);
        MinimumSize = new Size(510, 355);
        var jobs = services.Jobs.GetAll();
        foreach (var job in jobs)
        {
            var date = services.Runs.LastBackup(job.Id)?.StartedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm");
            _list.Items.Add(job.Name + "    ·    " + (date ?? Localizer.T("No backup")), selected.Any(s => s.Id == job.Id));
        }
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 46, Padding = new Padding(4) };
        _export = new ActionButton { Emphasized = true, Text = "Save ZIP...", Width = 125, Height = 28 };
        _cancel = Ui.Button("Cancel", (_, _) => { if (_active != null) _active.Cancel(); else Close(); }, 95);
        var all = Ui.Button("Select all", (_, _) => SelectJobs(true), 110);
        var none = Ui.Button("Clear selection", (_, _) => SelectJobs(false), 125);
        _export.Click += async (_, _) => await SaveAsync();
        buttons.Controls.AddRange([all, none, _export, _cancel]);
        Controls.Add(_list);
        Controls.Add(new Label { Dock = DockStyle.Top, Height = 65, Padding = new Padding(8),
            Text = "Choose jobs to export. Each folder contains the latest stored backup with its original encryption. No new backup will run." });
        _meter.Controls.Add(_bar);
        Controls.Add(_status);
        Controls.Add(_meter);
        Controls.Add(buttons);
        _list.ItemCheck += (_, _) => BeginInvoke(UpdateSelection);
        FormClosing += (_, e) => { if (_active != null) { _active.Cancel(); e.Cancel = true; } };
        UpdateSelection();

        List<BackupJob> Checked() => _list.CheckedIndices.Cast<int>().Select(i => jobs[i]).ToList();
        void SelectJobs(bool value)
        {
            for (int i = 0; i < jobs.Count; i++) _list.SetItemChecked(i, value);
        }
        void UpdateSelection()
        {
            if (_active != null || IsDisposed) return;
            var chosen = Checked();
            _export.Enabled = chosen.Count > 0;
            _status.Text = chosen.Count == 0 ? Localizer.T("Select at least one job.") : LatestBackupExport.SuggestedName(chosen, DateTime.Today);
        }
        async Task SaveAsync()
        {
            var chosen = Checked();
            if (chosen.Any(j => j.Source.Kind == SourceKind.SqlServer && j.Source.SqlServer.BackupType != SqlBackupType.Full)
                && !Dialogs.Confirm(this, "SQL differential and log backups need earlier SQL backups to restore. Only the selected jobs' latest backups will be exported. Continue?")) return;
            using var save = new SaveFileDialog { OverwritePrompt = false, Filter = "ZIP (*.zip)|*.zip", FileName = LatestBackupExport.SuggestedName(chosen, DateTime.Today) };
            if (save.ShowDialog(this) != DialogResult.OK) return;
            if (File.Exists(save.FileName)) { Dialogs.Error(this, "Choose a new file name."); return; }
            if (!confirm(Localizer.T("Export latest backups"))) return;
            using var cancel = new CancellationTokenSource();
            _active = cancel;
            all.Enabled = none.Enabled = _list.Enabled = _export.Enabled = false;
            ShowProgress(new(1, chosen.Count, chosen[0].Name, ExportPhase.Preparing));
            var progress = new Progress<ExportProgress>(value =>
            {
                if (_active == cancel && !cancel.IsCancellationRequested) ShowProgress(value);
            });
            try
            {
                var exporter = new LatestBackupExport(services.Destinations, services.Runs);
                await Task.Run(() => exporter.ExportAsync(chosen, save.FileName, null, cancel.Token, progress));
                ShowProgress(new(chosen.Count, chosen.Count, chosen[^1].Name, ExportPhase.Saved));
                services.Audit.Add("backup.export", Path.GetFileName(save.FileName), string.Join(", ", chosen.Select(j => j.Name)));
                Dialogs.Info(this, Localizer.T("ZIP saved") + Environment.NewLine + save.FileName);
                _active = null;
                Close();
            }
            catch (OperationCanceledException) { _status.Text = Localizer.T("Cancelled"); }
            catch (Exception ex) { Dialogs.Error(this, ex.Message); }
            finally
            {
                _active = null;
                if (!IsDisposed)
                {
                    _meter.Visible = false;
                    all.Enabled = none.Enabled = _list.Enabled = true;
                    UpdateSelection();
                    if (cancel.IsCancellationRequested) _status.Text = Localizer.T("Cancelled");
                }
            }
        }
    }

    internal void ShowProgress(ExportProgress value)
    {
        string phase = value.Phase switch
        {
            ExportPhase.Downloading => ManagerStyle.T("Downloading", "دریافت فایل"),
            ExportPhase.Verifying => ManagerStyle.T("Verifying backup", "بررسی صحت بکاپ"),
            ExportPhase.WritingZip => ManagerStyle.T("Writing ZIP", "نوشتن در ZIP"),
            ExportPhase.Finalizing => ManagerStyle.T("Finalizing ZIP", "نهایی‌سازی ZIP"),
            ExportPhase.Saved => Localizer.T("ZIP saved"),
            _ => ManagerStyle.T("Preparing", "آماده‌سازی"),
        };
        bool saved = value.Phase == ExportPhase.Saved;
        bool measurable = value.TotalBytes > 0;
        int percent = saved ? 100 : measurable ? (int)Math.Clamp(100d * value.Bytes / value.TotalBytes, 0, 99) : 0;
        _meter.Visible = true;
        _bar.Style = saved || measurable ? ProgressBarStyle.Continuous : ProgressBarStyle.Marquee;
        _bar.Value = percent;
        string amount = measurable ? $"  {percent}%   ·   {SizeText(value.Bytes)} / {SizeText(value.TotalBytes)}" : "";
        _status.Text = $"{value.JobNumber}/{value.JobCount}   {value.JobName}{Environment.NewLine}{phase}{amount}   {value.FileName}";
    }

    private static string SizeText(long bytes) => bytes switch
    {
        >= 1073741824 => $"{bytes / 1073741824d:0.##} GiB",
        >= 1048576 => $"{bytes / 1048576d:0.##} MiB",
        >= 1024 => $"{bytes / 1024d:0.##} KiB",
        _ => $"{bytes} B",
    };
}
