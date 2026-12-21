namespace NT.KeepstoneBackup.Core.Models;

/// <summary>Embedded membership. Effective job settings remain readable by older runners.</summary>
public sealed class JobGroup
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public int Position { get; set; }
    public int StaggerMinutes { get; set; }
    public HashSet<JobField> Overrides { get; set; } = [];

    public ScheduleDefinition Schedule { get; set; } = new();
    public List<DestinationDefinition> Destinations { get; set; } = [];
    public RetentionPolicy Retention { get; set; } = new();
    public RetryPolicy Retry { get; set; } = new();
    public ProcessingOptions Processing { get; set; } = new();
    public NotificationOptions Notifications { get; set; } = new();
    public SourceKind SourceKind { get; set; }
    [Secret] public string? Connection { get; set; }
}

public enum JobField
{
    Schedule, UploadWindow, CatchUpMissedRuns, Destinations, Compression, Encryption, VerifyArchive, SplitSizeMb, Deduplicate,
    KeepLast, KeepDays, KeepDaily, KeepWeekly, KeepMonthly, KeepYearly,
    MaxAttempts, InitialDelaySeconds, BackoffMultiplier,
    OnSuccess, OnFailure, EmailTo, AlertIfNoSuccessForHours, HealthCheckUrl, Connection
}
