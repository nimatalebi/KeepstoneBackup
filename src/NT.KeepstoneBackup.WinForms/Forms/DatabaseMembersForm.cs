using NT.KeepstoneBackup.Core;
using NT.KeepstoneBackup.Core.Configuration;
using NT.KeepstoneBackup.Core.Models;
using NT.KeepstoneBackup.WinForms.Infrastructure;

namespace NT.KeepstoneBackup.WinForms.Forms;

internal sealed class DatabaseMembersForm : Form
{
    private readonly CheckedListBox _names = new() { Dock = DockStyle.Fill, CheckOnClick = true };
    private readonly List<BackupJob> _members;
    private readonly Button _refresh;
    private readonly Button _save;
    public List<BackupJob> Changes { get; } = [];

    private static string? Database(BackupJob j) => j.Source.Kind == SourceKind.MongoDb ?
        j.Source.MongoDb.Database : j.Source.SqlServer.Databases is [var name] ? name : null;

    public static bool Supports(List<BackupJob> jobs) =>
        JobGroups.Fields(jobs).Contains(JobField.Connection) &&
        jobs.All(j => j.Group!.SourceKind == j.Source.Kind && !string.IsNullOrWhiteSpace(Database(j)) &&
            !string.IsNullOrWhiteSpace(j.Group.Connection) && JobGroups.Connection(j) == jobs[0].Group!.Connection) &&
        jobs.Select(Database).Distinct().Count() == jobs.Count;

    public DatabaseMembersForm(List<BackupJob> members)
    {
        Localizer.Attach(this);
        _members = members;
        Text = Localizer.T("Manage databases") + " · " + members[0].Group!.Name;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(540, 450);
        foreach (var job in members) _names.Items.Add(Database(job)!, true);
        _refresh = Ui.Button("Refresh databases", async (_, _) => await LoadNames(), 175);
        _save = Ui.Button("Save", (_, _) => Apply(), 100);
        var cancel = new ActionButton { DialogResult = DialogResult.Cancel, Text = "Cancel", Width = 100, Height = 28 };
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 45 };
        buttons.Controls.AddRange([_refresh, _save, cancel]);
        Controls.Add(_names);
        Controls.Add(buttons);
        Controls.Add(new Label { Dock = DockStyle.Top, Height = 62, Padding = new Padding(6),
            Text = "Refresh to find new databases. Unchecked jobs leave the group and keep their schedule, history and backups." });
        CancelButton = cancel;
    }

    private async Task LoadNames()
    {
        _refresh.Enabled = _save.Enabled = false;
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            var group = _members[0].Group!;
            var names = group.SourceKind == SourceKind.MongoDb
                ? await Task.Run(() => ServerDiscovery.MongoDbDatabasesAsync(group.Connection!, timeout.Token))
                : await Task.Run(() => ServerDiscovery.SqlServerDatabasesAsync(group.Connection!, timeout.Token));
            if (IsDisposed) return;
            foreach (var name in names)
            {
                if (group.SourceKind == SourceKind.SqlServer && name is "master" or "model" or "msdb" or "tempdb") continue;
                if (!_names.Items.Contains(name)) _names.Items.Add(name, false);
            }
        }
        catch (Exception ex) { if (!IsDisposed) Dialogs.Error(this, ex.Message); }
        finally { if (!IsDisposed) _refresh.Enabled = _save.Enabled = true; }
    }

    private void Apply()
    {
        var selected = _names.CheckedItems.Cast<string>().ToList();
        var group = _members[0].Group!;
        Changes.Clear();
        foreach (var job in _members.Where(j => !selected.Contains(Database(j)!)))
        {
            var detached = KeepstoneBackupJson.Clone(job);
            detached.Group = null;
            Changes.Add(detached);
        }
        var added = selected.Except(_members.Select(Database)).ToList();
        if (added.Count > 0)
        {
            var next = _members.Max(j => j.Group!.Position) + 1;
            var jobs = BatchJobs.Create(new BatchOptions
            {
                Kind = group.SourceKind == SourceKind.MongoDb ? BatchKind.MongoDbDatabases : BatchKind.SqlServerDatabases,
                ConnectionString = group.Connection,
                Items = added.Select(n => new BatchItem(n!, n!)).ToList()
            });
            foreach (var job in jobs)
            {
                JobGroups.Join(job, group, next++, true);
                Changes.Add(job);
            }
        }
        DialogResult = Changes.Count > 0 ? DialogResult.OK : DialogResult.Cancel;
    }
}
