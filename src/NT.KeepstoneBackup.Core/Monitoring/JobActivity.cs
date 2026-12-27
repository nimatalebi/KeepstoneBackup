using NT.KeepstoneBackup.Core.Models;

namespace NT.KeepstoneBackup.Core.Monitoring;

public enum DailyState { Success, Failed, Attention, Running, Idle }

public sealed record JobActivity(DateTime Date, IReadOnlyDictionary<Guid, RunStatus> Latest, int Total)
{
    public DailyState State(Guid id) => !Latest.TryGetValue(id, out var status) ? DailyState.Idle : status switch
    {
        RunStatus.Succeeded => DailyState.Success,
        RunStatus.Failed or RunStatus.Interrupted => DailyState.Failed,
        RunStatus.Running => DailyState.Running,
        _ => DailyState.Attention
    };

    public int Count(DailyState state) => state == DailyState.Idle ? Total - Latest.Count : Latest.Keys.Count(id => State(id) == state);

    public static JobActivity[] Week(IEnumerable<BackupJob> jobs, IEnumerable<BackupRun> runs, DateTimeOffset now)
    {
        var ids = jobs.Select(j => j.Id).ToHashSet();
        var today = now.LocalDateTime.Date;
        var days = runs.Where(r => ids.Contains(r.JobId) && r.Trigger != RunTrigger.RestoreDrill && r.StartedAt <= now)
            .ToLookup(r => r.StartedAt.LocalDateTime.Date);
        return Enumerable.Range(-6, 7).Select(offset =>
        {
            var date = today.AddDays(offset);
            var latest = days[date].GroupBy(r => r.JobId).ToDictionary(g => g.Key, g => g.MaxBy(r => r.StartedAt)!.Status);
            return new JobActivity(date, latest, ids.Count);
        }).ToArray();
    }
}
