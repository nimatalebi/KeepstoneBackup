using System.Text.Json;
using NT.KeepstoneBackup.Core.Models;
using NT.KeepstoneBackup.Core.Security;

namespace NT.KeepstoneBackup.Core.Persistence;

/// <summary>Stores job definitions as JSON. Secrets are encrypted with the <see cref="ISecretProtector"/>.</summary>
public sealed class JobRepository(KeepstoneBackupDatabase database, ISecretProtector protector)
{
    public IReadOnlyList<BackupJob> GetAll()
    {
        using var connection = database.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT definition FROM jobs ORDER BY name COLLATE NOCASE";
        using var reader = command.ExecuteReader();

        var jobs = new List<BackupJob>();
        while (reader.Read())
        {
            jobs.Add(Deserialize(reader.GetString(0)));
        }

        return jobs;
    }

    public BackupJob? Get(Guid id)
    {
        using var connection = database.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT definition FROM jobs WHERE id = $id";
        command.Parameters.AddWithValue("$id", id.ToString());
        return command.ExecuteScalar() is string json ? Deserialize(json) : null;
    }

    public void Save(BackupJob job) => SaveMany([job]);

    public void SaveMany(IEnumerable<BackupJob> jobs, string? expectedVersion = null)
    {
        using var connection = database.Open();
        using var transaction = connection.BeginTransaction();
        if (expectedVersion != null && Version(connection, transaction) != expectedVersion)
            throw new InvalidOperationException("Jobs have changed. Refresh and try again.");

        foreach (var job in jobs)
            SaveOne(connection, transaction, job);

        transaction.Commit();
    }

    private void SaveOne(Microsoft.Data.Sqlite.SqliteConnection connection,
        Microsoft.Data.Sqlite.SqliteTransaction transaction, BackupJob job)
    {
        var copy = KeepstoneBackupJson.Clone(job);
        SecretWalker.Transform(copy, protector.Protect);

        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            INSERT INTO jobs (id, name, enabled, definition, updated_at)
            VALUES ($id, $name, $enabled, $definition, $updated)
            ON CONFLICT(id) DO UPDATE SET
                name = excluded.name, enabled = excluded.enabled,
                definition = excluded.definition, updated_at = excluded.updated_at
            """;
        command.Parameters.AddWithValue("$id", job.Id.ToString());
        command.Parameters.AddWithValue("$name", job.Name);
        command.Parameters.AddWithValue("$enabled", job.Enabled ? 1 : 0);
        command.Parameters.AddWithValue("$definition", JsonSerializer.Serialize(copy, KeepstoneBackupJson.Options));
        command.Parameters.AddWithValue("$updated", DateTimeOffset.UtcNow.ToString("O"));
        command.ExecuteNonQuery();
    }

    public void Delete(Guid id)
    {
        using var connection = database.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM jobs WHERE id = $id; DELETE FROM run_requests WHERE job_id = $id;";
        command.Parameters.AddWithValue("$id", id.ToString());
        command.ExecuteNonQuery();
    }

    /// <summary>A cheap value that changes whenever any job is added, changed or removed.</summary>
    public string GetVersionStamp()
    {
        using var connection = database.Open();
        return Version(connection, null);
    }

    private static string Version(Microsoft.Data.Sqlite.SqliteConnection connection,
        Microsoft.Data.Sqlite.SqliteTransaction? transaction)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT COUNT(*) || '|' || IFNULL(MAX(updated_at), '') FROM jobs";
        return (string)command.ExecuteScalar()!;
    }

    private BackupJob Deserialize(string json)
    {
        var job = JsonSerializer.Deserialize<BackupJob>(json, KeepstoneBackupJson.Options)!;
        SecretWalker.Transform(job, protector.Unprotect);
        return job;
    }
}
