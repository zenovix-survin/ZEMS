
using System.Text.Json;
using Biometric.ClientAgent.Models;
using Microsoft.Data.Sqlite;

namespace Biometric.ClientAgent.Storage;

/// <summary>
/// Durable local queue for completed activity intervals.
/// Records are deleted only after the API confirms successful processing.
/// </summary>
public sealed class ActivityQueueStore
{
    private readonly string _connectionString;

    private static readonly JsonSerializerOptions JsonOptions =
        new(JsonSerializerDefaults.Web);

    public ActivityQueueStore(string databasePath)
    {
        var directory = Path.GetDirectoryName(databasePath);

        if (!string.IsNullOrWhiteSpace(directory))
            Directory.CreateDirectory(directory);

        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = databasePath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Cache = SqliteCacheMode.Shared,
            Pooling = true
        }.ToString();

        InitializeDatabase();
    }

    private SqliteConnection OpenConnection()
    {
        var connection = new SqliteConnection(_connectionString);
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = """
            PRAGMA busy_timeout = 5000;
            PRAGMA synchronous = FULL;
            """;
        command.ExecuteNonQuery();

        return connection;
    }

    private void InitializeDatabase()
    {
        using var connection = OpenConnection();

        using var command = connection.CreateCommand();
        command.CommandText = """
            PRAGMA journal_mode = WAL;

            CREATE TABLE IF NOT EXISTS ActivityQueue
            (
                ClientEventId TEXT NOT NULL PRIMARY KEY,
                PayloadJson TEXT NOT NULL,
                EnqueuedAtUtc TEXT NOT NULL
            );

            CREATE INDEX IF NOT EXISTS IX_ActivityQueue_EnqueuedAtUtc
            ON ActivityQueue(EnqueuedAtUtc);

             CREATE TABLE IF NOT EXISTS ActivityQueueRejected
            (
                ClientEventId TEXT NOT NULL PRIMARY KEY,
                PayloadJson TEXT NOT NULL,
                ErrorMessage TEXT,
                RejectedAtUtc TEXT NOT NULL
            );

            """;

        command.ExecuteNonQuery();
    }

    /// <summary>
    /// Saves an activity interval durably before returning.
    /// </summary>
    public void Enqueue(CompletedActivityInterval activity)
    {
        var json = JsonSerializer.Serialize(activity, JsonOptions);

        using var connection = OpenConnection();
        using var command = connection.CreateCommand();

        command.CommandText = """
            INSERT OR IGNORE INTO ActivityQueue
                (ClientEventId, PayloadJson, EnqueuedAtUtc)
            VALUES
                ($id, $payload, $created);
            """;

        command.Parameters.AddWithValue(
            "$id", activity.ClientEventId.ToString());

        command.Parameters.AddWithValue("$payload", json);

        command.Parameters.AddWithValue(
            "$created", DateTime.UtcNow.ToString("O"));

        command.ExecuteNonQuery();
    }

    /// <summary>
    /// Reads pending activities without removing them.
    /// </summary>
    public List<CompletedActivityInterval> GetBatch(int batchSize)
    {
        if (batchSize <= 0)
            return new List<CompletedActivityInterval>();

        var result = new List<CompletedActivityInterval>();

        using var connection = OpenConnection();
        using var command = connection.CreateCommand();

        command.CommandText = """
            SELECT PayloadJson
            FROM ActivityQueue
            ORDER BY rowid
            LIMIT $limit;
            """;

        command.Parameters.AddWithValue("$limit", batchSize);

        using var reader = command.ExecuteReader();

        while (reader.Read())
        {
            var json = reader.GetString(0);

            var activity =
                JsonSerializer.Deserialize<CompletedActivityInterval>(
                    json, JsonOptions);

            if (activity != null)
                result.Add(activity);
        }

        return result;
    }

    /// <summary>
    /// Removes only the records confirmed by the API.
    /// </summary>
    public void Delete(IEnumerable<Guid> eventIds)
    {
        var ids = eventIds.Distinct().ToList();

        if (ids.Count == 0)
            return;

        using var connection = OpenConnection();
        using var transaction = connection.BeginTransaction();

        foreach (var id in ids)
        {
            using var command = connection.CreateCommand();
            command.Transaction = transaction;

            command.CommandText = """
                DELETE FROM ActivityQueue
                WHERE ClientEventId = $id;
                """;

            command.Parameters.AddWithValue("$id", id.ToString());
            command.ExecuteNonQuery();
        }

        transaction.Commit();
    }

    /// <summary>
    /// Moves rejected records from the pending queue to a local
    /// rejected queue, retaining their original payload and reason.
    /// </summary>
    public void Reject(
        IEnumerable<(Guid ClientEventId, string? ErrorMessage)> rejectedItems)
    {
        var items = rejectedItems.ToList();

        if (items.Count == 0)
            return;

        using var connection = OpenConnection();
        using var transaction = connection.BeginTransaction();

        foreach (var item in items)
        {
            using var command = connection.CreateCommand();
            command.Transaction = transaction;

            command.CommandText = """
            INSERT OR REPLACE INTO ActivityQueueRejected
                (ClientEventId, PayloadJson, ErrorMessage, RejectedAtUtc)
            SELECT
                ClientEventId,
                PayloadJson,
                $error,
                $rejectedAt
            FROM ActivityQueue
            WHERE ClientEventId = $id;

            DELETE FROM ActivityQueue
            WHERE ClientEventId = $id;
            """;

            command.Parameters.AddWithValue(
                "$id", item.ClientEventId.ToString());

            command.Parameters.AddWithValue(
                "$error", (object?)item.ErrorMessage ?? DBNull.Value);

            command.Parameters.AddWithValue(
                "$rejectedAt", DateTime.UtcNow.ToString("O"));

            command.ExecuteNonQuery();
        }

        transaction.Commit();
    }
}
