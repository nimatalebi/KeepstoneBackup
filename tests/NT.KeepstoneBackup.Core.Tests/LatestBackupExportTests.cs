using System.IO.Compression;
using NT.KeepstoneBackup.Core.Destinations;
using NT.KeepstoneBackup.Core.Engine;
using NT.KeepstoneBackup.Core.Models;
using NT.KeepstoneBackup.Core.Persistence;
using NT.KeepstoneBackup.Core.Processing;

namespace NT.KeepstoneBackup.Core.Tests;

public class LatestBackupExportTests : IDisposable
{
    private readonly TempDirectory _temp = new();
    private readonly RunRepository _runs;
    private readonly LatestBackupExport _export;
    private readonly BackupJob[] _jobs;
    private readonly DateTimeOffset _time = DateTimeOffset.UtcNow;

    public LatestBackupExportTests()
    {
        _runs = new RunRepository(new KeepstoneBackupDatabase(_temp.Combine("test.db")));
        _export = new LatestBackupExport(new DestinationFactory(), _runs);
        _jobs = Enumerable.Range(1, 5).Select(i => new BackupJob
        {
            Name = $"SQL Server - db{i}",
            Destinations = [new DestinationDefinition { LocalFolder = { Path = _temp.Combine("source") } }]
        }).ToArray();
        Directory.CreateDirectory(_temp.Combine("source"));
    }

    private string Add(int i, int minute, bool incremental = false, RunTrigger trigger = RunTrigger.Manual, RunStatus status = RunStatus.Succeeded)
    {
        var job = _jobs[i];
        var run = new BackupRun { JobId = job.Id, JobName = job.Name, StartedAt = _time.AddMinutes(minute), Trigger = trigger };
        _runs.Insert(run);
        run.FileName = BackupNaming.CreateFileName(job.FilePrefix, run.StartedAt, true, incremental: incremental);
        run.Status = status;
        var path = Path.Combine(job.Destinations[0].LocalFolder.Path, run.FileName);
        File.WriteAllBytes(path, new byte[2500 + minute]);
        _runs.Complete(run);
        return path;
    }

    private sealed class Recorder : IProgress<ExportProgress>
    {
        public List<ExportProgress> Values { get; } = [];
        public void Report(ExportProgress value) => Values.Add(value);
    }

    [Fact]
    public async Task Exports_only_selected_latest_and_ignores_failed_runs_and_drills()
    {
        foreach (var i in Enumerable.Range(0, 5)) Add(i, 0);
        var latest = Add(1, 1);
        Add(1, 2, trigger: RunTrigger.RestoreDrill);
        Add(1, 3, status: RunStatus.Failed);
        BackupJob[] chosen = [_jobs[1], _jobs[4]];
        var name = LatestBackupExport.SuggestedName(chosen, new DateTime(2026, 12, 21));
        Assert.Equal("2026-12-21_db2_db5.zip", name);
        var output = _temp.Combine(name);
        var progress = new Recorder();
        await _export.ExportAsync(chosen, output, null, default, progress);
        Assert.Equal(ExportPhase.Saved, progress.Values.Last().Phase);
        foreach (int number in new[] { 1, 2 })
        {
            var events = progress.Values.Where(v => v.JobNumber == number).ToList();
            Assert.Contains(events, v => v.Phase == ExportPhase.Downloading && v.TotalBytes > 0);
            Assert.Contains(events, v => v.Phase == ExportPhase.WritingZip && v.Bytes > 0 && v.Bytes <= v.TotalBytes);
        }
        using var zip = ZipFile.OpenRead(output);
        Assert.Equal(4, zip.Entries.Count);
        Assert.Equal(2501, zip.GetEntry("01-db2/" + Path.GetFileName(latest))!.Length);
        Assert.Contains(zip.Entries, e => e.FullName.StartsWith("02-db5/"));
    }

    [Fact]
    public async Task Joins_split_files_and_includes_incremental_base()
    {
        var full = Add(0, 0);
        var inc = Add(0, 1, true);
        var manifest = await ChunkedArchive.SplitAsync(full, 1024, await Checksum.Sha256Async(full, default), default);
        File.WriteAllText(full + ChunkManifest.Extension, manifest.ToJson());
        File.Delete(full);
        var output = _temp.Combine("files.zip");
        await _export.ExportAsync([_jobs[0]], output, null, default);
        using var zip = ZipFile.OpenRead(output);
        Assert.Equal(2500, zip.GetEntry("01-db1/" + Path.GetFileName(full))!.Length);
        Assert.Equal(2501, zip.GetEntry("01-db1/" + Path.GetFileName(inc))!.Length);
    }

    [Fact]
    public async Task Missing_or_corrupt_latest_does_not_replace_output_or_fall_back_to_old_backup()
    {
        Add(0, 0);
        Add(1, 0);
        var latest = Add(1, 1);
        var output = _temp.Combine("out.zip");
        File.WriteAllText(latest + ".sha256", "invalid");
        await Assert.ThrowsAsync<IOException>(() => _export.ExportAsync(_jobs[..2], output, null, default));
        Assert.False(File.Exists(output));
        File.Delete(latest);
        await Assert.ThrowsAsync<IOException>(() => _export.ExportAsync(_jobs[..2], output, null, default));
        Assert.False(File.Exists(output));
        File.WriteAllText(output, "previous");
        await Assert.ThrowsAsync<IOException>(() => _export.ExportAsync([_jobs[0]], output, null, default));
        Assert.Equal("previous", File.ReadAllText(output));
        Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(output)!, "*.partial"));
    }

    [Fact]
    public async Task Missing_intermediate_incremental_aborts_export()
    {
        Add(0, 0);
        File.Delete(Add(0, 1, true));
        Add(0, 2, true);
        var output = _temp.Combine("missing.zip");
        await Assert.ThrowsAsync<IOException>(() => _export.ExportAsync([_jobs[0]], output, null, default));
        Assert.False(File.Exists(output));
    }

    public void Dispose() => _temp.Dispose();
}
