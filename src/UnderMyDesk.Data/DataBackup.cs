using System.IO.Compression;
using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace UnderMyDesk.Data;

/// <summary>A backup that passed <see cref="DataBackup.Inspect"/>.</summary>
public sealed record BackupInfo(DateTimeOffset CreatedAt);

/// <summary>A backup that can't be made or restored. The message is meant for the user.</summary>
public sealed class BackupException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>
/// A backup is a zip with a consistent copy of the database and the settings file. Restoring keeps the replaced
/// files next to the new ones, with <see cref="BeforeRestoreSuffix"/> added to their names.
/// </summary>
public static class DataBackup
{
    public const string DbEntry = "undermydesk.db";
    public const string SettingsEntry = "settings.json";
    public const string BeforeRestoreSuffix = ".before-restore";

    public const string NotABackup = "This file isn't an Under My Desk backup.";
    public const string Damaged = "This backup is damaged, so it can't be restored.";
    public const string FromNewerVersion = "This backup comes from a newer version of Under My Desk. Update the app, then restore it.";
    public const string Unreadable = "Couldn't read this file. Check that it isn't open in another app.";
    public const string NotReplaced = "Couldn't replace the data files, so nothing was restored.";

    /// <summary>"UnderMyDesk-backup-2026-12-04.zip"</summary>
    public static string DefaultFileName(DateOnly day) => $"UnderMyDesk-backup-{day:yyyy-MM-dd}.zip";

    /// <summary>
    /// Writes a backup to <paramref name="zipPath"/>. The database is copied with SQLite's online backup, so walks
    /// being saved meanwhile can't leave a half-written copy. A missing settings file is stored as empty settings.
    /// </summary>
    public static void Create(string dbPath, string settingsPath, string zipPath, DateTimeOffset now)
    {
        if (!File.Exists(dbPath))
            throw new FileNotFoundException("The database doesn't exist.", dbPath);
        var dbCopy = TempFile();
        var partial = zipPath + ".partial";
        try
        {
            using (var source = Open(dbPath, SqliteOpenMode.ReadWrite))
            using (var copy = Open(dbCopy, SqliteOpenMode.ReadWriteCreate))
            {
                source.BackupDatabase(copy);
                // One self-contained file, without a -wal next to it.
                Execute(copy, "PRAGMA journal_mode=DELETE;");
            }
            using (var zip = ZipFile.Open(partial, ZipArchiveMode.Create))
            {
                // The database entry's time is the backup's date.
                using (var stream = NewEntry(zip, DbEntry, now))
                using (var file = File.OpenRead(dbCopy))
                    file.CopyTo(stream);
                using (var stream = NewEntry(zip, SettingsEntry, now))
                {
                    if (File.Exists(settingsPath))
                    {
                        using var file = File.OpenRead(settingsPath);
                        file.CopyTo(stream);
                    }
                    else
                        stream.Write("{}"u8);
                }
            }
            File.Move(partial, zipPath, overwrite: true);
        }
        finally
        {
            Delete(dbCopy);
            Delete(partial);
        }
    }

    static Stream NewEntry(ZipArchive zip, string name, DateTimeOffset time)
    {
        var entry = zip.CreateEntry(name, CompressionLevel.Optimal);
        entry.LastWriteTime = time;
        return entry.Open();
    }

    /// <summary>
    /// Checks that <paramref name="zipPath"/> is a backup this version can restore: a zip with both files, a database
    /// that opens and isn't from a newer version, and settings that are JSON. Throws <see cref="BackupException"/>.
    /// </summary>
    public static BackupInfo Inspect(string zipPath)
    {
        var db = TempFile();
        try
        {
            return Extract(zipPath, db, null);
        }
        finally
        {
            Delete(db);
        }
    }

    /// <summary>
    /// Replaces the database and the settings file with the backup's. The old files, a -wal and -shm included, are
    /// kept with <see cref="BeforeRestoreSuffix"/>. Call only while nothing has the database open. On failure every
    /// file is put back and a <see cref="BackupException"/> is thrown.
    /// </summary>
    public static BackupInfo Restore(string zipPath, string dbPath, string settingsPath)
    {
        var newDb = dbPath + ".restoring";
        var newSettings = settingsPath + ".restoring";
        var kept = new List<string>();
        var placed = new List<string>();
        try
        {
            var info = Extract(zipPath, newDb, newSettings);
            try
            {
                // A -wal left next to the restored database would be applied to it, so it goes too.
                foreach (var path in new[] { dbPath, dbPath + "-wal", dbPath + "-shm", settingsPath })
                {
                    if (!File.Exists(path))
                        continue;
                    File.Move(path, path + BeforeRestoreSuffix, overwrite: true);
                    kept.Add(path);
                }
                File.Move(newDb, dbPath);
                placed.Add(dbPath);
                File.Move(newSettings, settingsPath);
                placed.Add(settingsPath);
                return info;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                PutBack(placed, kept);
                throw new BackupException(NotReplaced, ex);
            }
        }
        finally
        {
            Delete(newDb);
            Delete(newSettings);
        }
    }

    static void PutBack(List<string> placed, List<string> kept)
    {
        foreach (var path in placed)
            Delete(path);
        foreach (var path in Enumerable.Reverse(kept))
        {
            try
            {
                File.Move(path + BeforeRestoreSuffix, path, overwrite: true);
            }
            catch (Exception)
            {
                // The file stays under its .before-restore name, where the user can still find it.
            }
        }
    }

    /// <summary>Validates the backup, writing its database to <paramref name="dbPath"/> and, when given, its settings.</summary>
    static BackupInfo Extract(string zipPath, string dbPath, string? settingsPath)
    {
        ZipArchive zip;
        try
        {
            zip = ZipFile.OpenRead(zipPath);
        }
        catch (InvalidDataException ex)
        {
            throw new BackupException(NotABackup, ex);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new BackupException(Unreadable, ex);
        }
        using (zip)
        {
            if (zip.GetEntry(DbEntry) is not { } db || zip.GetEntry(SettingsEntry) is not { } settings)
                throw new BackupException(NotABackup);
            try
            {
                db.ExtractToFile(dbPath, overwrite: true);
                using (var stream = settings.Open())
                    JsonDocument.Parse(stream).Dispose();
                if (settingsPath is not null)
                    settings.ExtractToFile(settingsPath, overwrite: true);
            }
            catch (Exception ex) when (ex is InvalidDataException or JsonException)
            {
                throw new BackupException(Damaged, ex);
            }
            CheckDatabase(dbPath);
            return new BackupInfo(db.LastWriteTime);
        }
    }

    static void CheckDatabase(string path)
    {
        long version;
        try
        {
            using var conn = Open(path, SqliteOpenMode.ReadOnly);
            if (Scalar(conn, "PRAGMA quick_check;") as string != "ok"
                || Scalar(conn, "SELECT 1 FROM sqlite_master WHERE type = 'table' AND name = 'walks';") is null)
                throw new BackupException(Damaged);
            version = (long)Scalar(conn, "PRAGMA user_version;")!;
        }
        catch (SqliteException ex)
        {
            throw new BackupException(Damaged, ex);
        }
        if (version > WalkRepository.SchemaVersion)
            throw new BackupException(FromNewerVersion);
    }

    static SqliteConnection Open(string path, SqliteOpenMode mode)
    {
        var conn = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = path,
            Mode = mode,
            Pooling = false,
        }.ToString());
        conn.Open();
        return conn;
    }

    static void Execute(SqliteConnection conn, string sql)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        cmd.ExecuteNonQuery();
    }

    static object? Scalar(SqliteConnection conn, string sql)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        return cmd.ExecuteScalar();
    }

    static string TempFile() => Path.Combine(Path.GetTempPath(), $"undermydesk-backup-{Guid.NewGuid():N}.db");

    static void Delete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception)
        {
            // A temporary file; Windows cleans the temp folder up eventually.
        }
    }
}
