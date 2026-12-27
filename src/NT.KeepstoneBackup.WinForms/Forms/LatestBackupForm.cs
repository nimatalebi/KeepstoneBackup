using NT.KeepstoneBackup.Core.Engine;
using NT.KeepstoneBackup.Core.Models;
using NT.KeepstoneBackup.Core.Sources;
using NT.KeepstoneBackup.WinForms.Infrastructure;

namespace NT.KeepstoneBackup.WinForms.Forms;

internal sealed class LatestBackupForm : Form
{
    private readonly CheckedListBox _list = new() { Dock = DockStyle.Fill, CheckOnClick = true, HorizontalScrollbar = true };
    private readonly Label _status = new() { RightToLeft = RightToLeft.No, Dock = DockStyle.Bottom, Height = 50, Padding = new Padding(6), AutoEllipsis = true };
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
        Controls.Add(_status);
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
            var progress = new Progress<string>(text => { if (_active != null) _status.Text = text; });
            try
            {
                var exporter = new LatestBackupExport(services.Destinations, services.Runs);
                await Task.Run(() => exporter.ExportAsync(chosen, save.FileName, progress, cancel.Token));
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
                if (!IsDisposed) { all.Enabled = none.Enabled = _list.Enabled = true; UpdateSelection(); }
            }
        }
    }
}
