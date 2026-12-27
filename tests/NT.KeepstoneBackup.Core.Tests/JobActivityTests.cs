using NT.KeepstoneBackup.Core.Models;
using NT.KeepstoneBackup.Core.Monitoring;

namespace NT.KeepstoneBackup.Core.Tests;

public class JobActivityTests
{
    [Fact]
    public void Latest_local_run_wins_and_drills_do_not_count()
    {
        var now = new DateTimeOffset(DateTime.Today.AddHours(12));
        var jobs = Enumerable.Range(0, 5).Select(_ => new BackupJob()).ToArray();
        BackupRun Run(int index, int hours, RunStatus status, RunTrigger trigger = RunTrigger.Manual) =>
            new() { JobId = jobs[index].Id, StartedAt = now.AddHours(hours), Status = status, Trigger = trigger };
        var days = JobActivity.Week(jobs, [
            Run(0,-1,RunStatus.Succeeded), Run(0,-2,RunStatus.Failed),
            Run(1,-12,RunStatus.Interrupted), Run(1,0,RunStatus.Succeeded,RunTrigger.RestoreDrill),
            Run(2,-13,RunStatus.Succeeded), Run(3,0,RunStatus.Running), Run(4,0,RunStatus.PartiallySucceeded)
        ], now);
        Assert.Equal(7, days.Length);
        Assert.Equal(1, days[^2].Count(DailyState.Success));
        Assert.All(Enum.GetValues<DailyState>(), state => Assert.Equal(1, days[^1].Count(state)));
        Assert.Equal(5, days[0].Count(DailyState.Idle));
    }
}
