using System.IO.Compression;
using NT.KeepstoneBackup.Core.Dedup;
using NT.KeepstoneBackup.Core.Destinations;
using NT.KeepstoneBackup.Core.Models;
using NT.KeepstoneBackup.Core.Persistence;
using NT.KeepstoneBackup.Core.Processing;
using NT.KeepstoneBackup.Core.Security;

namespace NT.KeepstoneBackup.Core.Engine;

public sealed class LatestBackupExport(IDestinationFactory factory, RunRepository runs)
{
    private static string ShortName(BackupJob job)
    {
        var name = job.Name.Split(" - ", 2).Last();
        var clean = new string(name.Where(c => char.IsLetterOrDigit(c) || c == '-').Take(18).ToArray());
        return clean.Length == 0 ? job.Id.ToString("N")[..8] : clean;
    }

    public static string SuggestedName(IReadOnlyList<BackupJob> jobs, DateTime date) =>
        date.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) + "_" +
        string.Join("_", jobs.Take(7).Select(ShortName)) + (jobs.Count > 7 ? $"_+{jobs.Count - 7}" : "") + ".zip";

    public async Task ExportAsync(IReadOnlyList<BackupJob> jobs, string output, IProgress<string>? progress, CancellationToken ct)
    {
        if (jobs.Count == 0) throw new ArgumentException("Select at least one job.");
        var temporary = output + "." + Guid.NewGuid().ToString("N") + ".partial";
        try
        {
            await using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            using (var zip = new ZipArchive(stream, ZipArchiveMode.Create))
            {
                for (int i = 0; i < jobs.Count; i++)
                {
                    ct.ThrowIfCancellationRequested();
                    var job = jobs[i];
                    progress?.Report($"{i + 1}/{jobs.Count}   {job.Name}");
                    var folder = Directory.CreateTempSubdirectory("ks-export-");
                    try
                    {
                        await StageAsync(job, folder.FullName, progress, ct);
                        foreach (var file in folder.EnumerateFiles())
                        {
                            var entry = zip.CreateEntry($"{i + 1:00}-{ShortName(job)}/{file.Name}", CompressionLevel.NoCompression);
                            await using var input = file.OpenRead();
                            await using var dest = entry.Open();
                            await input.CopyToAsync(dest, ct);
                        }
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        throw new IOException($"{job.Name}: {ex.Message}", ex);
                    }
                    finally { folder.Delete(true); }
                }
            }
            ct.ThrowIfCancellationRequested();
            File.Move(temporary, output);
        }
        finally { File.Delete(temporary); }
    }

    private async Task StageAsync(BackupJob job, string folder, IProgress<string>? progress, CancellationToken ct)
    {
        var run = runs.LastBackup(job.Id) ?? throw new InvalidOperationException("No successful backup in history.");
        var name = run.FileName!;
        var prefix = BackupNaming.PrefixOf(name);
        if (prefix == null || prefix != Slug.From(prefix, "") || name.Any(char.IsControl))
            throw new InvalidDataException("Invalid archive name.");

        var errors = new List<string>();
        foreach (var d in job.Destinations.Where(d => d.Enabled && DestinationCapabilities.CanRestore(d.Kind)))
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                await using var target = factory.Create(d);
                var names = (await target.ListAsync(ct)).Select(f => f.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
                if (DedupEngine.IsSnapshot(name))
                {
                    var path = Path.Combine(folder, name);
                    await target.DownloadAsync(name, path, null, ct);
                    var secret = job.Processing.Encrypt ? EncryptionSecret.Resolve(job.Processing) : null;
                    var snapshot = await DedupSnapshot.ReadAsync(path, DedupEngine.KeyCache(secret), ct);
                    foreach (var pack in snapshot.Packs)
                    {
                        if (!DedupEngine.IsPack(prefix, pack) || pack.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('-' or '_' or '.')))
                            throw new InvalidDataException("Invalid pack name.");
                        await target.DownloadAsync(pack, Path.Combine(folder, pack), null, ct);
                    }
                    return;
                }

                var archives = BackupNaming.ParseBackups(prefix, names)
                    .Where(b => !DedupEngine.IsSnapshot(b.Name) && BackupNaming.PrefixOf(b.Name) == prefix && !b.Name.Any(char.IsControl)).ToList();
                var chain = BackupNaming.ChainOf(archives, name);
                if (BackupNaming.IsIncremental(name))
                {
                    var members = chain.Select(b => b.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
                    foreach (var previous in runs.BackupHistory(job.Id).Where(r => r.StartedAt <= run.StartedAt))
                    {
                        if (previous.FileName == chain[0].Name) break;
                        if (!members.Contains(previous.FileName!))
                            throw new InvalidDataException("A backup required by the incremental chain is missing.");
                        if (!BackupNaming.IsIncremental(previous.FileName!)) break;
                    }
                }
                foreach (var item in chain)
                {
                    var path = await RestoreService.DownloadBackupAsync(target, names, item.Name, d.Name, folder, progress, ct);
                    var hash = await Checksum.Sha256Async(path, ct);
                    var sidecar = path + Checksum.SidecarExtension;
                    if (File.Exists(sidecar))
                    {
                        var expected = (await File.ReadAllTextAsync(sidecar, ct)).Trim().Split(' ')[0];
                        if (!hash.Equals(expected, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("SHA-256 mismatch.");
                    }
                    if (item.Name.Equals(name, StringComparison.OrdinalIgnoreCase) && run.Sha256 is { Length: > 0 } known &&
                        !hash.Equals(known, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("SHA-256 mismatch.");
                    await Checksum.WriteSidecarAsync(path, hash, ct);
                }
                return;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                errors.Add($"{d.Name}: {ex.Message}");
                foreach (var file in Directory.EnumerateFiles(folder)) File.Delete(file);
            }
        }
        throw new IOException(errors.Count == 0 ? "No readable destination." : string.Join(Environment.NewLine, errors));
    }
}
