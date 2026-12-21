using System.Text.Json;
using NT.KeepstoneBackup.Core.Configuration;
using NT.KeepstoneBackup.Core.Models;
using NT.KeepstoneBackup.Core.Persistence;
using NT.KeepstoneBackup.Core.Security;

namespace NT.KeepstoneBackup.Core.Tests;

public class JobGroupTests
{
    private static List<BackupJob> Five() => BatchJobs.Create(new BatchOptions
    {
        Kind = BatchKind.SqlServerDatabases, ConnectionString = "Server=private-host",
        Items = Enumerable.Range(1, 5).Select(i => new BatchItem($"db{i}", $"db{i}")).ToList(),
        FirstStart = TimeSpan.FromHours(2), StaggerMinutes = 15,
        Destinations = [new DestinationDefinition { Name = "NAS" }],
        EncryptionPassword = "private-password", RecoveryInfoConfirmed = true
    }).ToList();

    [Fact]
    public void Five_databases_preserve_individual_values_and_support_reset()
    {
        var jobs = Five();
        var ids = jobs.Select(j => j.Id).ToArray();
        Assert.Single(jobs.Select(j => j.GroupId).Distinct());
        jobs[0].Retention.KeepDays = 90;
        JobGroups.Track(jobs[0], [JobField.KeepDays]);
        var edit = JobGroups.Defaults(jobs[0]);
        edit.Retention.KeepDays = 45;
        edit.Schedule.TimeOfDay = TimeSpan.FromHours(1);
        edit.Source.SqlServer.ConnectionString = "Server=new";
        JobGroups.Apply(jobs, edit, [JobField.Schedule, JobField.KeepDays, JobField.Connection], true, 15);
        for (int i = 0; i < jobs.Count; i++)
        {
            Assert.Equal(ids[i], jobs[i].Id);
            Assert.Equal($"db{i + 1}", Assert.Single(jobs[i].Source.SqlServer.Databases));
            Assert.Equal("Server=new", JobGroups.Connection(jobs[i]));
            Assert.Equal(i == 0 ? 90 : 45, jobs[i].Retention.KeepDays);
            Assert.Equal(TimeSpan.FromMinutes(60 + 15 * i), jobs[i].Schedule.TimeOfDay);
        }
        JobGroups.Reset(jobs[0], [JobField.KeepDays]);
        Assert.Equal(45, jobs[0].Retention.KeepDays);
        Assert.Empty(jobs[0].Group!.Overrides);
        var added = new BackupJob { Source = { Kind = SourceKind.SqlServer } };
        JobGroups.Join(added, jobs[0].Group!, 5, true);
        Assert.Equal(TimeSpan.FromMinutes(135), added.Schedule.TimeOfDay);
        Assert.Equal(45, added.Retention.KeepDays);
        Assert.Equal("private-password", added.Processing.EncryptionPassword);
        Assert.NotSame(jobs[0].Destinations[0], added.Destinations[0]);
    }

    [Fact]
    public void Old_jobs_can_be_grouped_without_changing_effective_settings()
    {
        var jobs = Five();
        foreach (var job in jobs) job.Group = null;
        jobs[0].Retention.KeepDays = 90;
        var json = JsonSerializer.Serialize(jobs, KeepstoneBackupJson.Options);
        Assert.DoesNotContain("\"group\"", json);
        jobs = JsonSerializer.Deserialize<List<BackupJob>>(json, KeepstoneBackupJson.Options)!;
        Assert.All(jobs, j => Assert.Null(j.Group));
        JobGroups.Create(jobs, "Existing");
        Assert.Contains(JobField.KeepDays, jobs[0].Group!.Overrides);
        Assert.All(jobs.Skip(1), j => Assert.Empty(j.Group!.Overrides));
        foreach (var job in jobs) job.Group = null;
        Assert.Equal(json, JsonSerializer.Serialize(jobs, KeepstoneBackupJson.Options));
    }

    [Fact]
    public void Bulk_changes_only_checked_fields_and_group_edits_respect_them()
    {
        var jobs = Five();
        jobs[1].Notifications.EmailTo = "old@example.org";
        var edited = new BackupJob { Notifications = { OnFailure = false } };
        JobGroups.Apply(jobs.Take(2).ToList(), edited, [JobField.OnFailure], false, 0);
        Assert.False(jobs[1].Notifications.OnFailure);
        Assert.True(jobs[2].Notifications.OnFailure);
        Assert.Equal("old@example.org", jobs[1].Notifications.EmailTo);
        Assert.Equal(TimeSpan.FromMinutes(135), jobs[1].Schedule.TimeOfDay);
        Assert.Equal("private-password", jobs[1].Processing.EncryptionPassword);
        edited.Notifications.OnFailure = true;
        JobGroups.Apply(jobs, edited, [JobField.OnFailure], true, 0);
        Assert.False(jobs[1].Notifications.OnFailure);
    }

    [Fact]
    public void Protected_defaults_round_trip_and_are_removed_from_plain_exports()
    {
        var jobs = Five();
        var json = ConfigurationPorter.Export(jobs, null, null);
        Assert.DoesNotContain("private-host", json);
        Assert.DoesNotContain("private-password", json);
        var encrypted = ConfigurationPorter.Export(jobs, null, "passphrase");
        Assert.DoesNotContain("private-host", encrypted);
        var restored = ConfigurationPorter.Import(encrypted, "passphrase").Jobs[0];
        Assert.Equal(jobs[0].GroupId, restored.GroupId);
        Assert.Equal("private-password", restored.Group!.Processing.EncryptionPassword);
        Assert.Equal("Server=private-host", restored.Group.Connection);
    }

    [Fact]
    public void Group_history_includes_previous_runs_and_excludes_other_jobs()
    {
        using var temp = new TempDirectory();
        var db = new KeepstoneBackupDatabase(temp.Combine("history.db"));
        var runs = new RunRepository(db);
        var jobs = Five();
        foreach (var job in jobs)
            runs.Insert(new BackupRun { JobId = job.Id, JobName = job.Name, StartedAt = DateTimeOffset.UtcNow });
        Assert.Equal(2, runs.GetRecentForJobs(jobs.Take(2).Select(j => j.Id)).Count);
        Assert.Empty(runs.GetRecentForJobs([]));
    }

    [Fact]
    public void Moving_keeps_custom_settings_and_reset_restores_the_stagger_across_midnight()
    {
        var jobs = Five();
        var edited = JobGroups.Defaults(jobs[0]);
        edited.Schedule.TimeOfDay = new TimeSpan(23, 45, 0);
        JobGroups.Apply(jobs, edited, [JobField.Schedule], true, 15);
        Assert.Equal(jobs, JobGroups.InScheduleOrder(jobs.AsEnumerable().Reverse()));
        var moved = new BackupJob { Schedule = { TimeOfDay = TimeSpan.FromHours(5) } };
        JobGroups.Join(moved, jobs[0].Group!, 5, false);
        Assert.Equal(TimeSpan.FromHours(5), moved.Schedule.TimeOfDay);
        Assert.Null(moved.Group!.Connection);
        JobGroups.Reset(moved, [JobField.Schedule]);
        Assert.Equal(TimeSpan.FromHours(1), moved.Schedule.TimeOfDay);
        Assert.Throws<ArgumentException>(() => JobGroups.Apply([jobs[0], moved], edited, [JobField.Connection], false, 0));
    }

    private sealed class TestProtector : ISecretProtector
    {
        public string? Protect(string? value) => value == "fail" ? throw new InvalidOperationException() : value;
        public string? Unprotect(string? value) => value;
    }

    [Fact]
    public void Failed_batch_and_stale_edits_do_not_overwrite_jobs()
    {
        using var temp = new TempDirectory();
        var repo = new JobRepository(new KeepstoneBackupDatabase(temp.Combine("test.db")), new TestProtector());
        var jobs = Five();
        repo.SaveMany(jobs);
        var version = repo.GetVersionStamp();
        jobs[0].Enabled = false;
        jobs[4].Processing.EncryptionPassword = "fail";
        Assert.Throws<InvalidOperationException>(() => repo.SaveMany(jobs, version));
        Assert.True(repo.Get(jobs[0].Id)!.Enabled);
        repo.Save(new BackupJob());
        Assert.Throws<InvalidOperationException>(() => repo.SaveMany([jobs[0]], version));
        Assert.True(repo.Get(jobs[0].Id)!.Enabled);
    }
}
