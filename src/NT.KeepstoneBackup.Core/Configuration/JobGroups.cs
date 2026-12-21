using System.Text.Json;
using NT.KeepstoneBackup.Core.Models;
using static NT.KeepstoneBackup.Core.KeepstoneBackupJson;

namespace NT.KeepstoneBackup.Core.Configuration;

public static class JobGroups
{
    public static IEnumerable<JobField> Fields(IEnumerable<BackupJob> jobs)
    {
        var kinds = jobs.Select(j => j.Source.Kind).Distinct().ToList();
        return Enum.GetValues<JobField>().Where(f => f != JobField.Connection ||
            kinds is [SourceKind.MongoDb] or [SourceKind.SqlServer]);
    }

    public static string? Connection(BackupJob job) => job.Source.Kind switch
    {
        SourceKind.SqlServer => job.Source.SqlServer.ConnectionString,
        SourceKind.MongoDb => job.Source.MongoDb.ConnectionString,
        _ => null
    };

    private static void SetConnection(BackupJob target, string? value)
    {
        if (target.Source.Kind == SourceKind.SqlServer) target.Source.SqlServer.ConnectionString = value;
        if (target.Source.Kind == SourceKind.MongoDb) target.Source.MongoDb.ConnectionString = value;
    }

    private static void Copy(BackupJob source, BackupJob target, JobField field)
    {
        switch (field)
        {
            case JobField.Connection:
                if (source.Source.Kind == target.Source.Kind) SetConnection(target, Connection(source));
                break;
            case JobField.Schedule:
                target.Schedule.Kind = source.Schedule.Kind;
                target.Schedule.TimeOfDay = source.Schedule.TimeOfDay;
                target.Schedule.DaysOfWeek = [.. source.Schedule.DaysOfWeek];
                target.Schedule.TimeZoneId = source.Schedule.TimeZoneId;
                target.Schedule.CronExpression = source.Schedule.CronExpression;
                break;
            case JobField.UploadWindow: target.Schedule.UploadWindow = source.Schedule.UploadWindow; break;
            case JobField.CatchUpMissedRuns: target.Schedule.CatchUpMissedRuns = source.Schedule.CatchUpMissedRuns; break;
            case JobField.Destinations: target.Destinations = Clone(source.Destinations); break;
            case JobField.Encryption:
                var p = source.Processing;
                target.Processing.Encrypt = p.Encrypt;
                target.Processing.EncryptionMode = p.EncryptionMode;
                target.Processing.EncryptionPassword = p.EncryptionPassword;
                target.Processing.EncryptionKeyFile = p.EncryptionKeyFile;
                target.Processing.PublicKeyPem = p.PublicKeyPem;
                target.Processing.RecoveryInfoConfirmed = p.RecoveryInfoConfirmed;
                break;
            case JobField.Compression: target.Processing.Compression = source.Processing.Compression; break;
            case JobField.VerifyArchive: target.Processing.VerifyArchive = source.Processing.VerifyArchive; break;
            case JobField.SplitSizeMb: target.Processing.SplitSizeMb = source.Processing.SplitSizeMb; break;
            case JobField.Deduplicate: target.Processing.Deduplicate = source.Processing.Deduplicate; break;
            case JobField.KeepLast: target.Retention.KeepLast = source.Retention.KeepLast; break;
            case JobField.KeepDays: target.Retention.KeepDays = source.Retention.KeepDays; break;
            case JobField.KeepDaily: target.Retention.KeepDaily = source.Retention.KeepDaily; break;
            case JobField.KeepWeekly: target.Retention.KeepWeekly = source.Retention.KeepWeekly; break;
            case JobField.KeepMonthly: target.Retention.KeepMonthly = source.Retention.KeepMonthly; break;
            case JobField.KeepYearly: target.Retention.KeepYearly = source.Retention.KeepYearly; break;
            case JobField.MaxAttempts: target.Retry.MaxAttempts = source.Retry.MaxAttempts; break;
            case JobField.InitialDelaySeconds: target.Retry.InitialDelaySeconds = source.Retry.InitialDelaySeconds; break;
            case JobField.BackoffMultiplier: target.Retry.BackoffMultiplier = source.Retry.BackoffMultiplier; break;
            case JobField.OnSuccess: target.Notifications.OnSuccess = source.Notifications.OnSuccess; break;
            case JobField.OnFailure: target.Notifications.OnFailure = source.Notifications.OnFailure; break;
            case JobField.EmailTo: target.Notifications.EmailTo = source.Notifications.EmailTo; break;
            case JobField.AlertIfNoSuccessForHours: target.Notifications.AlertIfNoSuccessForHours = source.Notifications.AlertIfNoSuccessForHours; break;
            case JobField.HealthCheckUrl: target.Notifications.HealthCheckUrl = source.Notifications.HealthCheckUrl; break;
            default: throw new ArgumentOutOfRangeException(nameof(field));
        }
    }

    // Compare only the explicitly supported fields. Never include a database name or job identity.
    private static string Value(BackupJob job, JobField field)
    {
        object? value = field switch
        {
            JobField.Connection => Connection(job),
            JobField.Schedule => new object?[] { job.Schedule.Kind, job.Schedule.TimeOfDay, job.Schedule.DaysOfWeek,
                job.Schedule.TimeZoneId, job.Schedule.CronExpression },
            JobField.UploadWindow => job.Schedule.UploadWindow,
            JobField.CatchUpMissedRuns => job.Schedule.CatchUpMissedRuns,
            JobField.Destinations => job.Destinations,
            JobField.Encryption => new object?[] { job.Processing.Encrypt, job.Processing.EncryptionMode,
                job.Processing.EncryptionPassword, job.Processing.EncryptionKeyFile,
                job.Processing.PublicKeyPem, job.Processing.RecoveryInfoConfirmed },
            JobField.Compression => job.Processing.Compression,
            JobField.VerifyArchive => job.Processing.VerifyArchive,
            JobField.SplitSizeMb => job.Processing.SplitSizeMb,
            JobField.Deduplicate => job.Processing.Deduplicate,
            JobField.KeepLast => job.Retention.KeepLast,
            JobField.KeepDays => job.Retention.KeepDays,
            JobField.KeepDaily => job.Retention.KeepDaily,
            JobField.KeepWeekly => job.Retention.KeepWeekly,
            JobField.KeepMonthly => job.Retention.KeepMonthly,
            JobField.KeepYearly => job.Retention.KeepYearly,
            JobField.MaxAttempts => job.Retry.MaxAttempts,
            JobField.InitialDelaySeconds => job.Retry.InitialDelaySeconds,
            JobField.BackoffMultiplier => job.Retry.BackoffMultiplier,
            JobField.OnSuccess => job.Notifications.OnSuccess,
            JobField.OnFailure => job.Notifications.OnFailure,
            JobField.EmailTo => job.Notifications.EmailTo,
            JobField.AlertIfNoSuccessForHours => job.Notifications.AlertIfNoSuccessForHours,
            JobField.HealthCheckUrl => job.Notifications.HealthCheckUrl,
            _ => throw new ArgumentOutOfRangeException(nameof(field))
        };
        return JsonSerializer.Serialize(value, Options);
    }

    public static bool Different(BackupJob a, BackupJob b, JobField field) => Value(a, field) != Value(b, field);

    private static void Store(JobGroup group, BackupJob defaults)
    {
        group.Schedule = Clone(defaults.Schedule);
        group.Destinations = Clone(defaults.Destinations);
        group.Processing = Clone(defaults.Processing);
        group.Retention = Clone(defaults.Retention);
        group.Notifications = Clone(defaults.Notifications);
        group.Retry = Clone(defaults.Retry);
        group.SourceKind = defaults.Source.Kind;
        group.Connection = Connection(defaults);
    }

    public static BackupJob Defaults(BackupJob job, bool stagger = false)
    {
        var g = job.Group!;
        var result = Clone(job);
        result.Group = null;
        result.Schedule = Clone(g.Schedule);
        result.Destinations = Clone(g.Destinations);
        result.Processing = Clone(g.Processing);
        result.Retention = Clone(g.Retention);
        result.Retry = Clone(g.Retry);
        result.Notifications = Clone(g.Notifications);
        if (g.SourceKind == job.Source.Kind) SetConnection(result, g.Connection);
        if (stagger) Offset(result.Schedule, (long)g.Position * g.StaggerMinutes);
        return result;
    }

    private static void Offset(ScheduleDefinition schedule, long minutes)
    {
        if (schedule.Kind is not (ScheduleKind.Daily or ScheduleKind.Weekly)) return;
        var start = schedule.TimeOfDay + TimeSpan.FromMinutes(minutes);
        schedule.TimeOfDay = start - TimeSpan.FromDays(start.Days);
        // Preserve the selected weekdays, matching the original batch wizard.
    }

    // Rotate at the largest gap, so 23:45, 00:00, 00:15 remains a consecutive batch.
    public static List<BackupJob> InScheduleOrder(IEnumerable<BackupJob> jobs)
    {
        var sorted = jobs.OrderBy(j => j.Schedule.TimeOfDay).ToList();
        if (sorted.Count < 2) return sorted;
        var start = Enumerable.Range(0, sorted.Count).MaxBy(i =>
            (sorted[i].Schedule.TimeOfDay - sorted[(i + sorted.Count - 1) % sorted.Count].Schedule.TimeOfDay)
            .TotalMinutes + (i == 0 ? 1440 : 0));
        return sorted.Skip(start).Concat(sorted.Take(start)).ToList();
    }

    public static void Create(IReadOnlyList<BackupJob> jobs, string name, int? stagger = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (jobs.Count == 0) throw new ArgumentException("Select at least one job.", nameof(jobs));
        var first = jobs[0];
        var defaults = Clone(first);
        // Existing jobs keep their exact values. A minority difference becomes an override.
        if (stagger == null)
        {
            foreach (var field in Fields(jobs).Where(f => f != JobField.Schedule))
                Copy(jobs.GroupBy(j => Value(j, field)).MaxBy(g => g.Count())!.First(), defaults, field);
        }
        var interval = jobs.Zip(jobs.Skip(1), (a, b) =>
                (1440 + (int)(b.Schedule.TimeOfDay - a.Schedule.TimeOfDay).TotalMinutes) % 1440)
            .GroupBy(minutes => minutes).OrderByDescending(g => g.Count()).Select(g => g.Key).FirstOrDefault();
        var group = new JobGroup { Name = name.Trim(), StaggerMinutes = stagger ?? interval };
        Store(group, defaults);
        var shared = Fields(jobs).ToArray();
        for (var i = 0; i < jobs.Count; i++)
        {
            var job = jobs[i];
            job.Group = Clone(group);
            job.Group.Position = i;
            if (!shared.Contains(JobField.Connection))
            {
                job.Group.SourceKind = job.Source.Kind;
                job.Group.Connection = Connection(job);
            }
            if (stagger == null) Track(job, shared);
        }
    }

    public static void Track(BackupJob job, IEnumerable<JobField> fields)
    {
        if (job.Group is not { } group) return;
        var defaults = Defaults(job, true);
        foreach (var field in fields)
        {
            if (Different(defaults, job, field)) group.Overrides.Add(field);
            else group.Overrides.Remove(field);
        }
    }

    public static void Join(BackupJob job, JobGroup group, int position, bool inherit)
    {
        job.Group = Clone(group);
        job.Group.Position = position;
        job.Group.Overrides.Clear();
        if (job.Source.Kind != group.SourceKind)
        {
            job.Group.SourceKind = job.Source.Kind;
            job.Group.Connection = Connection(job);
        }
        var fields = Fields([job]);
        if (inherit) Reset(job, fields);
        else Track(job, fields);
    }

    public static void Reset(BackupJob job, IEnumerable<JobField> fields)
    {
        var defaults = Defaults(job, true);
        foreach (var field in fields.ToArray())
        {
            Copy(defaults, job, field);
            job.Group!.Overrides.Remove(field);
        }
    }

    public static void Apply(IReadOnlyList<BackupJob> jobs, BackupJob edited,
        IReadOnlyCollection<JobField> fields, bool groupEdit, int stagger)
    {
        if (jobs.Count == 0 || stagger < 0 || (groupEdit && (jobs[0].Group == null || jobs.Any(j => j.GroupId != jobs[0].GroupId))))
            throw new ArgumentException("Invalid group or schedule.");
        if (fields.Contains(JobField.Connection) && (jobs.Any(j => j.Source.Kind != edited.Source.Kind)
            || !Fields(jobs).Contains(JobField.Connection)))
            throw new ArgumentException("Select jobs using the same database engine.");
        var index = 0;
        foreach (var job in jobs)
        {
            if (groupEdit)
            {
                var group = job.Group!;
                var defaults = Defaults(job);
                foreach (var field in fields) Copy(edited, defaults, field);
                Store(group, defaults);
                if (fields.Contains(JobField.Schedule))
                {
                    group.StaggerMinutes = stagger;
                    group.Position = index;
                }
                Reset(job, fields.Except(group.Overrides));
            }
            else
            {
                foreach (var field in fields) Copy(edited, job, field);
                if (fields.Contains(JobField.Schedule)) Offset(job.Schedule, (long)index * stagger);
                Track(job, fields);
            }
            index++;
        }
    }
}
