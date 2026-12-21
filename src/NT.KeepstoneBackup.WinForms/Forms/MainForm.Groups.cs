using NT.KeepstoneBackup.Core;
using NT.KeepstoneBackup.Core.Configuration;
using NT.KeepstoneBackup.Core.Engine;
using NT.KeepstoneBackup.Core.Ipc;
using NT.KeepstoneBackup.Core.Models;
using NT.KeepstoneBackup.Core.Monitoring;
using NT.KeepstoneBackup.Core.Security;
using NT.KeepstoneBackup.WinForms.Infrastructure;

namespace NT.KeepstoneBackup.WinForms.Forms;

internal sealed partial class MainForm
{
    private readonly HashSet<Guid> _collapsed = [];
    private readonly ToolStripDropDownButton _groupMenu = new("Group");
    private string _jobVersion = "";

    private Guid? SelectedGroup => _jobs.SelectedItems.Count == 1 && _jobs.SelectedItems[0].Tag is Guid id ? id : null;
    private List<BackupJob> Members(Guid id) => _jobList.Where(j => j.GroupId == id).OrderBy(j => j.Group!.Position).ToList();
    private List<BackupJob> Targets => SelectedGroup is Guid id ? Members(id) :
        _jobs.SelectedItems.Cast<ListViewItem>().Select(row => row.Tag).OfType<BackupJob>().ToList();

    private void ToggleGroup(Guid id)
    {
        if (!_collapsed.Add(id)) _collapsed.Remove(id);
        RefreshJobs();
    }

    private bool CommitJobs(IReadOnlyList<BackupJob> jobs, string version)
    {
        try
        {
            _services.Jobs.SaveMany(jobs, version);
        }
        catch (Exception ex)
        {
            Dialogs.Error(this, ex.Message);
            RefreshJobs();
            return false;
        }
        try
        {
            foreach (var job in jobs)
            {
                var old = _jobList.FirstOrDefault(x => x.Id == job.Id);
                _services.Audit.Add(old == null ? "job.create" : "job.update", job.Name, AuditDiff.Describe(old, job));
            }
        }
        catch (Exception ex)
        {
            Dialogs.Error(this, Localizer.T("Saved, but the audit log could not be updated.") + " " + ex.Message);
        }
        RefreshJobs();
        return true;
    }

    private void EditMany(List<BackupJob> jobs, bool groupMode)
    {
        if (jobs.Count == 0) return;
        var version = _jobVersion;
        var sample = groupMode ? JobGroups.Defaults(jobs[0]) : jobs[0];
        using var form = new JobEditorForm(sample, _services.Destinations, _jobList, jobs, groupMode);
        if (form.ShowDialog(this) == DialogResult.OK && CommitJobs(form.ResultJobs, version))
            ShowNotice(Localizer.F("Updated {0} jobs", jobs.Count));
    }

    private void PopulateGroups(ToolStripItemCollection items)
    {
        items.Clear();
        var targets = Targets;
        if (targets.Count == 0) return;
        var version = _jobVersion;
        var copies = targets.Select(KeepstoneBackupJson.Clone).ToList();
        var id = SelectedGroup ?? SelectedJob?.GroupId;
        void Add(string label, Action action) => items.Add(Localizer.T(label), null, (_, _) => action());
        if (id is Guid groupId)
        {
            var members = Members(groupId);
            Add("Edit group", () => EditMany(Members(groupId), true));
            Add("Rename group", () => NameGroup(members, true, version));
            if (DatabaseMembersForm.Supports(members))
                Add("Manage databases", () => ManageDatabases(members, version));
            Add("Group history", () =>
            {
                _tabs.SelectedTab = _historyPage;
                RefreshHistory();
                _historyFilter.SelectedItem = _historyFilter.Items.OfType<JobFilterItem>().FirstOrDefault(i => i.Id == groupId);
            });
            Add("Retry failed", async () => await RunMany(members, true));
            items.Add(new ToolStripSeparator());
        }

        if (SelectedGroup == null)
        {
            Add("Create group from selected", () => NameGroup(targets, false, version));
            var move = new ToolStripMenuItem(Localizer.T("Move to group"));
            foreach (var other in _jobList.Where(j => j.Group != null).DistinctBy(j => j.GroupId))
            {
                var group = other.Group!;
                if (targets.All(j => j.GroupId == group.Id)) continue;
                move.DropDownItems.Add(group.Name, null, (_, _) =>
                {
                    var next = Members(group.Id).Max(j => j.Group!.Position) + 1;
                    foreach (var j in copies.Where(j => j.GroupId != group.Id))
                        JobGroups.Join(j, group, next++, false);
                    CommitJobs(copies, version);
                });
            }
            if (move.DropDownItems.Count > 0) items.Add(move);
        }

        var overrides = copies.Where(j => j.Group != null).SelectMany(j => j.Group!.Overrides).Distinct().ToList();
        if (overrides.Count > 0)
            Add("Reset to group defaults", () =>
            {
                using var review = new FieldReviewForm(copies, overrides, [], false);
                if (review.ShowDialog(this) != DialogResult.OK) return;
                foreach (var job in copies.Where(j => j.Group != null))
                    JobGroups.Reset(job, review.Selected.Intersect(job.Group!.Overrides));
                SaveValidated(copies, version);
            });
        if (copies.Any(j => j.Group != null))
            Add("Remove from group", () =>
            {
                if (!Dialogs.Confirm(this, "Keep these jobs and their settings as independent jobs?")) return;
                foreach (var j in copies) j.Group = null;
                CommitJobs(copies, version);
            });

        foreach (var enabled in new[] { true, false })
            Add(enabled ? "Enable selected" : "Disable selected", () =>
            {
                foreach (var j in copies) j.Enabled = enabled;
                CommitJobs(copies, version);
            });
    }

    private void SaveValidated(List<BackupJob> jobs, string version)
    {
        var errors = jobs.SelectMany(j => BackupJobRunner.GetValidationErrors(j).Select(x => $"{j.Name}: {x}")).Take(6).ToList();
        if (errors.Count > 0) Dialogs.Error(this, string.Join(Environment.NewLine, errors));
        else CommitJobs(jobs, version);
    }

    private void NameGroup(List<BackupJob> jobs, bool rename, string version)
    {
        var name = Microsoft.VisualBasic.Interaction.InputBox(
            Localizer.T("Group name") + Environment.NewLine + Localizer.T("Existing job settings will be kept."),
            Localizer.T(rename ? "Rename group" : "Create group from selected"), rename ? jobs[0].Group!.Name : "").Trim();
        if (name.Length == 0) return;
        if (_jobList.Any(j => j.Group != null && (!rename || j.GroupId != jobs[0].GroupId) &&
            string.Equals(j.Group.Name, name, StringComparison.OrdinalIgnoreCase)))
        {
            Dialogs.Error(this, "This group name is already in use.");
            return;
        }
        var copies = jobs.Select(KeepstoneBackupJson.Clone).ToList();
        if (rename)
            foreach (var j in copies) j.Group!.Name = name;
        else
        {
            copies = JobGroups.InScheduleOrder(copies);
            JobGroups.Create(copies, name);
        }
        CommitJobs(copies, version);
    }

    private async Task RunMany(List<BackupJob> jobs, bool failedOnly)
    {
        var count = 0;
        var errors = new List<string>();
        foreach (var job in jobs)
        {
            var last = _services.Runs.GetLast(job.Id);
            if (StateOf(job, last) is JobState.Running or JobState.Paused or JobState.Disabled) continue;
            if (failedOnly && last?.Status is not (RunStatus.Failed or RunStatus.Interrupted or RunStatus.PartiallySucceeded)) continue;
            try
            {
                await ServiceRequests.SendAsync(_services.Runs, "run", job.Id);
                count++;
                _services.Audit.Add("job.run", job.Name);
            }
            catch (Exception ex) { errors.Add($"{job.Name}: {ex.Message}"); }
        }
        RefreshJobs();
        ShowNotice(Localizer.F("Queued or started {0} jobs", count));
        if (errors.Count > 0) Dialogs.Error(this, string.Join(Environment.NewLine, errors));
    }

    private void ManageDatabases(List<BackupJob> members, string version)
    {
        using var form = new DatabaseMembersForm(members);
        if (form.ShowDialog(this) != DialogResult.OK) return;
        var changes = form.Changes;
        if (changes.Where(j => j.Group != null).Select(j => j.FilePrefix).Distinct(StringComparer.OrdinalIgnoreCase).Count()
            != changes.Count(j => j.Group != null) || changes.Any(j => _jobList.Any(old => old.Id != j.Id && string.Equals(old.FilePrefix, j.FilePrefix, StringComparison.OrdinalIgnoreCase)) &&
            !_jobList.Any(old => old.Id == j.Id)))
        {
            Dialogs.Error(this, "A job already uses this backup name.");
            return;
        }
        SaveValidated(changes, version);
    }
}
