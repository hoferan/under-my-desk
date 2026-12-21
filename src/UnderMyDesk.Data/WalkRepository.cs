using System.Globalization;
using Microsoft.Data.Sqlite;
using UnderMyDesk.Core.Pads;
using UnderMyDesk.Core.Sessions;
using UnderMyDesk.Core.Units;

namespace UnderMyDesk.Data;

public sealed class WalkRepository(string dbPath)
{
    private const string TimeFormat = "yyyy-MM-ddTHH:mm:ss.fffZ";
    private const string WalkColumns = """
        id, started_at, ended_at, elapsed_sec, distance_m, steps, kcal, last_active_at,
        offset_elapsed_sec, offset_distance_m, offset_steps, offset_kcal, end_reason, pad_address
        """;
    private const string InsertSql = """
        INSERT INTO walks (started_at, ended_at, elapsed_sec, distance_m, steps, kcal, last_active_at,
            offset_elapsed_sec, offset_distance_m, offset_steps, offset_kcal, end_reason, pad_address)
        VALUES ($started, $ended, $elapsed, $distance, $steps, $kcal, $lastActive,
            $offsetElapsed, $offsetDistance, $offsetSteps, $offsetKcal, $endReason, $pad);
        SELECT last_insert_rowid();
        """;
    /// <summary>The database version this build writes; <see cref="EnsureCreated"/> migrates older ones.</summary>
    public const int SchemaVersion = 4;

    /// <summary>Added to the database's file name for the copy kept from before version 4 changed the distances.</summary>
    public const string BeforeV4Suffix = ".before-v4";

    private const string MigrateV1ToV2 = """
        ALTER TABLE walks ADD COLUMN last_active_at TEXT NULL;
        ALTER TABLE walks ADD COLUMN offset_elapsed_sec INTEGER NOT NULL DEFAULT 0;
        ALTER TABLE walks ADD COLUMN offset_distance_m REAL NOT NULL DEFAULT 0;
        ALTER TABLE walks ADD COLUMN offset_steps INTEGER NOT NULL DEFAULT 0;
        ALTER TABLE walks ADD COLUMN offset_kcal REAL NOT NULL DEFAULT 0;
        ALTER TABLE walks ADD COLUMN end_reason TEXT NULL;
        """;

    private const string MigrateV2ToV3 = "ALTER TABLE walks ADD COLUMN pad_address INTEGER NULL;";

    /// <summary>Creates the database at the current schema version, or migrates an older one. Safe to call every start.</summary>
    /// <param name="consoleUnitOf">
    /// The unit the console of the pad with that address is set to, and for null the unit of walks saved before
    /// version 3, which have no pad. Up to version 3 the app read every pad's speed and distance as miles. Moving to
    /// version 4 divides them by 1.609344 for pads set to km, after keeping a copy of the database next to it, with
    /// <see cref="BeforeV4Suffix"/> added to its name.
    /// </param>
    public void EnsureCreated(Func<ulong?, DistanceUnit> consoleUnitOf)
    {
        var dir = Path.GetDirectoryName(Path.GetFullPath(dbPath));
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

        using var conn = Open();
        Execute(conn, "PRAGMA journal_mode=WAL;");
        // Version 1 databases never set user_version, so they read 0 like a new file; the walks table tells them apart.
        var version = (long)Scalar(conn, "PRAGMA user_version;")!;
        if (version >= SchemaVersion)
            return;
        var hasWalks = Scalar(conn, "SELECT 1 FROM sqlite_master WHERE type = 'table' AND name = 'walks';") is not null;
        // Outside the transaction, which a backup can't run in.
        if (hasWalks && Scalar(conn, "SELECT 1 FROM walks LIMIT 1;") is not null)
            KeepCopy(conn, dbPath + BeforeV4Suffix);

        using var tx = conn.BeginTransaction();
        if (!hasWalks)
            Execute(conn, LoadSchema());
        else
        {
            if (version < 2)
                Execute(conn, MigrateV1ToV2);
            if (version < 3)
                Execute(conn, MigrateV2ToV3);
            MigrateV3ToV4(conn, consoleUnitOf);
        }
        Execute(conn, $"PRAGMA user_version = {SchemaVersion};");
        tx.Commit();
    }

    // Best effort: the migration runs in a transaction either way, and failing here would leave the database at the
    // old version while the app writes walks read the new way. A copy left by an earlier start stays, since it has
    // the oldest data.
    private static void KeepCopy(SqliteConnection conn, string path)
    {
        if (File.Exists(path))
            return;
        try
        {
            using var copy = new SqliteConnection(
                new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString());
            conn.BackupDatabase(copy);
        }
        catch (Exception ex) when (ex is SqliteException or IOException or UnauthorizedAccessException)
        {
        }
    }

    private static void MigrateV3ToV4(SqliteConnection conn, Func<ulong?, DistanceUnit> consoleUnitOf)
    {
        var pads = new List<long?>();
        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = "SELECT DISTINCT pad_address FROM walks;";
            using var r = cmd.ExecuteReader();
            while (r.Read())
                pads.Add(r.IsDBNull(0) ? null : r.GetInt64(0));
        }
        var factor = ConsoleUnits.Factor(DistanceUnit.Mile, DistanceUnit.Kilometre);
        foreach (var pad in pads)
        {
            if (consoleUnitOf(pad is { } address ? (ulong)address : null) == DistanceUnit.Kilometre)
                ScaleDistances(conn, pad, factor);
        }
    }

    /// <summary>
    /// Multiplies the distances and speeds of every walk of <paramref name="pad"/> and of its samples by
    /// <paramref name="factor"/>, after the pad's console unit changed. Returns how many walks it changed.
    /// </summary>
    public int ScaleDistancesOf(ulong pad, double factor)
    {
        using var conn = Open();
        using var tx = conn.BeginTransaction();
        var walks = ScaleDistances(conn, (long)pad, factor);
        tx.Commit();
        return walks;
    }

    // A null pad scales the walks saved before version 3, which have none.
    private static int ScaleDistances(SqliteConnection conn, long? pad, double factor)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            UPDATE samples SET distance_m = distance_m * $factor, speed_kmh = speed_kmh * $factor
                WHERE walk_id IN (SELECT id FROM walks WHERE pad_address IS $pad);
            UPDATE walks SET distance_m = distance_m * $factor, offset_distance_m = offset_distance_m * $factor
                WHERE pad_address IS $pad;
            SELECT changes();
            """;
        cmd.Parameters.AddWithValue("$factor", factor);
        cmd.Parameters.AddWithValue("$pad", (object?)pad ?? DBNull.Value);
        return Convert.ToInt32(cmd.ExecuteScalar(), CultureInfo.InvariantCulture);
    }

    public long Insert(Walk w)
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = InsertSql;
        BindWalk(cmd, w);
        return (long)cmd.ExecuteScalar()!;
    }

    /// <summary>Inserts the walks in one transaction, so either all of them are saved or none. Returns their ids.</summary>
    public IReadOnlyList<long> InsertAll(IEnumerable<Walk> walks)
    {
        using var conn = Open();
        using var tx = conn.BeginTransaction();
        var ids = new List<long>();
        foreach (var w in walks)
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = InsertSql;
            BindWalk(cmd, w);
            ids.Add((long)cmd.ExecuteScalar()!);
        }
        tx.Commit();
        return ids;
    }

    /// <summary>Deletes every walk of <paramref name="pad"/>, with its samples. Returns how many walks it deleted.</summary>
    public int DeleteWalksOf(ulong pad)
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM walks WHERE pad_address = $pad;";
        cmd.Parameters.AddWithValue("$pad", (long)pad);
        return cmd.ExecuteNonQuery();
    }

    public void Update(Walk w)
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            UPDATE walks SET started_at = $started, ended_at = $ended, elapsed_sec = $elapsed,
                distance_m = $distance, steps = $steps, kcal = $kcal, last_active_at = $lastActive,
                offset_elapsed_sec = $offsetElapsed, offset_distance_m = $offsetDistance, offset_steps = $offsetSteps,
                offset_kcal = $offsetKcal, end_reason = $endReason, pad_address = $pad
            WHERE id = $id;
            """;
        BindWalk(cmd, w);
        cmd.Parameters.AddWithValue("$id", w.Id);
        cmd.ExecuteNonQuery();
    }

    public void AddSample(long walkId, Sample s)
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO samples (walk_id, at, speed_kmh, elapsed_sec, distance_m, steps, kcal)
            VALUES ($walk, $at, $speed, $elapsed, $distance, $steps, $kcal);
            """;
        cmd.Parameters.AddWithValue("$walk", walkId);
        cmd.Parameters.AddWithValue("$at", Format(s.At));
        cmd.Parameters.AddWithValue("$speed", s.SpeedKmh);
        cmd.Parameters.AddWithValue("$elapsed", s.ElapsedSec);
        cmd.Parameters.AddWithValue("$distance", s.DistanceM);
        cmd.Parameters.AddWithValue("$steps", s.Steps);
        cmd.Parameters.AddWithValue("$kcal", s.Kcal);
        cmd.ExecuteNonQuery();
    }

    public Walk? GetOpenWalk()
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = $"SELECT {WalkColumns} FROM walks WHERE ended_at IS NULL ORDER BY started_at DESC LIMIT 1;";
        using var reader = cmd.ExecuteReader();
        return reader.Read() ? ReadWalk(reader) : null;
    }

    /// <summary>
    /// The walk of <paramref name="pad"/> with the latest end time, or null when none has ended. Walks saved before the
    /// pad was recorded count for every pad until the first walk with a pad is saved. From then on each pad only has
    /// its own walks, since the old ones may come from another pad's counters. An address wider than 48 bits belongs
    /// to no Bluetooth pad, so a walk saved with one leaves the old walks as they were.
    /// </summary>
    public Walk? GetLastEndedWalk(ulong pad)
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = $"""
            SELECT {WalkColumns} FROM walks
            WHERE ended_at IS NOT NULL AND (pad_address = $pad
                OR (pad_address IS NULL AND NOT EXISTS (
                    SELECT 1 FROM walks WHERE pad_address BETWEEN 0 AND $maxPad)))
            ORDER BY ended_at DESC, id DESC LIMIT 1;
            """;
        cmd.Parameters.AddWithValue("$pad", (long)pad);
        cmd.Parameters.AddWithValue("$maxPad", 0xFFFF_FFFF_FFFFL);
        using var reader = cmd.ExecuteReader();
        return reader.Read() ? ReadWalk(reader) : null;
    }

    /// <summary>
    /// Ends every open walk except the newest (the one <see cref="GetOpenWalk"/> returns) by timeout, at its last
    /// activity or, for rows without one, at start plus elapsed time. Returns how many walks were ended.
    /// </summary>
    public int CloseOpenWalksExceptNewest()
    {
        using var conn = Open();
        using var tx = conn.BeginTransaction();
        var stale = new List<Walk>();
        using (var select = conn.CreateCommand())
        {
            select.CommandText = $"SELECT {WalkColumns} FROM walks WHERE ended_at IS NULL ORDER BY started_at DESC LIMIT -1 OFFSET 1;";
            using var reader = select.ExecuteReader();
            while (reader.Read()) stale.Add(ReadWalk(reader));
        }
        foreach (var walk in stale)
        {
            using var update = conn.CreateCommand();
            update.CommandText = "UPDATE walks SET ended_at = $ended, end_reason = $reason WHERE id = $id;";
            var endedAt = walk.LastActiveAt ?? walk.StartedAt + TimeSpan.FromSeconds(walk.ElapsedSec);
            update.Parameters.AddWithValue("$ended", Format(endedAt));
            update.Parameters.AddWithValue("$reason", FormatReason(WalkEndReason.Timeout));
            update.Parameters.AddWithValue("$id", walk.Id);
            update.ExecuteNonQuery();
        }
        tx.Commit();
        return stale.Count;
    }

    public IReadOnlyList<Walk> GetWalks(DateTimeOffset fromUtc, DateTimeOffset toUtc)
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = $"SELECT {WalkColumns} FROM walks WHERE started_at >= $from AND started_at < $to ORDER BY started_at;";
        cmd.Parameters.AddWithValue("$from", Format(fromUtc));
        cmd.Parameters.AddWithValue("$to", Format(toUtc));
        using var reader = cmd.ExecuteReader();
        var list = new List<Walk>();
        while (reader.Read()) list.Add(ReadWalk(reader));
        return list;
    }

    public IReadOnlyList<Sample> GetSamples(long walkId, DateTimeOffset sinceUtc)
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT at, speed_kmh, elapsed_sec, distance_m, steps, kcal FROM samples
            WHERE walk_id = $walk AND at >= $since ORDER BY at;
            """;
        cmd.Parameters.AddWithValue("$walk", walkId);
        cmd.Parameters.AddWithValue("$since", Format(sinceUtc));
        using var reader = cmd.ExecuteReader();
        var list = new List<Sample>();
        while (reader.Read())
            list.Add(new Sample(Parse(reader.GetString(0)), reader.GetDouble(1), reader.GetInt32(2),
                reader.GetDouble(3), reader.GetInt32(4), reader.GetDouble(5)));
        return list;
    }

    /// <summary>
    /// Inserts a deleted walk again with its samples, in one transaction. Keeps the walk's id unless a newer walk
    /// took it in the meantime. Returns the id the walk got.
    /// </summary>
    public long Restore(Walk walk, IEnumerable<Sample> samples)
    {
        using var conn = Open();
        using var tx = conn.BeginTransaction();
        using var insert = conn.CreateCommand();
        insert.CommandText = """
            INSERT INTO walks (id, started_at, ended_at, elapsed_sec, distance_m, steps, kcal, last_active_at,
                offset_elapsed_sec, offset_distance_m, offset_steps, offset_kcal, end_reason, pad_address)
            VALUES (CASE WHEN EXISTS (SELECT 1 FROM walks WHERE id = $id) THEN NULL ELSE $id END,
                $started, $ended, $elapsed, $distance, $steps, $kcal, $lastActive,
                $offsetElapsed, $offsetDistance, $offsetSteps, $offsetKcal, $endReason, $pad);
            SELECT last_insert_rowid();
            """;
        BindWalk(insert, walk);
        insert.Parameters.AddWithValue("$id", walk.Id);
        var id = (long)insert.ExecuteScalar()!;
        foreach (var s in samples)
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                INSERT INTO samples (walk_id, at, speed_kmh, elapsed_sec, distance_m, steps, kcal)
                VALUES ($walk, $at, $speed, $elapsed, $distance, $steps, $kcal);
                """;
            cmd.Parameters.AddWithValue("$walk", id);
            cmd.Parameters.AddWithValue("$at", Format(s.At));
            cmd.Parameters.AddWithValue("$speed", s.SpeedKmh);
            cmd.Parameters.AddWithValue("$elapsed", s.ElapsedSec);
            cmd.Parameters.AddWithValue("$distance", s.DistanceM);
            cmd.Parameters.AddWithValue("$steps", s.Steps);
            cmd.Parameters.AddWithValue("$kcal", s.Kcal);
            cmd.ExecuteNonQuery();
        }
        tx.Commit();
        return id;
    }

    public void Delete(long walkId)
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM walks WHERE id = $id;";
        cmd.Parameters.AddWithValue("$id", walkId);
        cmd.ExecuteNonQuery();
    }

    private SqliteConnection Open()
    {
        var conn = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = dbPath, Pooling = false }.ToString());
        conn.Open();
        // Per connection in SQLite; without it ON DELETE CASCADE does nothing.
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "PRAGMA foreign_keys=ON;";
        cmd.ExecuteNonQuery();
        return conn;
    }

    private static void Execute(SqliteConnection conn, string sql)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        cmd.ExecuteNonQuery();
    }

    private static object? Scalar(SqliteConnection conn, string sql)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        return cmd.ExecuteScalar();
    }

    private static string LoadSchema()
    {
        using var stream = typeof(WalkRepository).Assembly.GetManifestResourceStream("UnderMyDesk.Data.Schema.sql")
            ?? throw new InvalidOperationException("Schema.sql resource is missing.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private static void BindWalk(SqliteCommand cmd, Walk w)
    {
        cmd.Parameters.AddWithValue("$started", Format(w.StartedAt));
        cmd.Parameters.AddWithValue("$ended", w.EndedAt is { } e ? Format(e) : DBNull.Value);
        cmd.Parameters.AddWithValue("$elapsed", w.ElapsedSec);
        cmd.Parameters.AddWithValue("$distance", w.DistanceM);
        cmd.Parameters.AddWithValue("$steps", w.Steps);
        cmd.Parameters.AddWithValue("$kcal", w.Kcal);
        cmd.Parameters.AddWithValue("$lastActive", w.LastActiveAt is { } a ? Format(a) : DBNull.Value);
        cmd.Parameters.AddWithValue("$offsetElapsed", w.Offset.ElapsedSec);
        cmd.Parameters.AddWithValue("$offsetDistance", w.Offset.DistanceM);
        cmd.Parameters.AddWithValue("$offsetSteps", w.Offset.Steps);
        cmd.Parameters.AddWithValue("$offsetKcal", w.Offset.Kcal);
        cmd.Parameters.AddWithValue("$endReason", w.EndReason is { } r ? FormatReason(r) : DBNull.Value);
        // Bluetooth addresses are 48 bits, so they fit SQLite's signed 64-bit integer.
        cmd.Parameters.AddWithValue("$pad", w.PadAddress is { } pad ? (long)pad : DBNull.Value);
    }

    private static Walk ReadWalk(SqliteDataReader r) =>
        new(r.GetInt64(0), Parse(r.GetString(1)), r.IsDBNull(2) ? null : Parse(r.GetString(2)),
            r.GetInt32(3), r.GetDouble(4), r.GetInt32(5), r.GetDouble(6),
            r.IsDBNull(7) ? null : Parse(r.GetString(7)),
            new PadCounters(r.GetInt32(8), r.GetDouble(9), r.GetInt32(10), r.GetDouble(11)),
            r.IsDBNull(12) ? null : ParseReason(r.GetString(12)),
            r.IsDBNull(13) ? null : (ulong)r.GetInt64(13));

    private static string FormatReason(WalkEndReason reason) => reason switch
    {
        WalkEndReason.Stopped => "stopped",
        WalkEndReason.Reset => "reset",
        WalkEndReason.Timeout => "timeout",
        _ => throw new ArgumentOutOfRangeException(nameof(reason), reason, null),
    };

    // Unknown text (from a newer version) reads as no reason rather than failing the whole query.
    private static WalkEndReason? ParseReason(string text) => text switch
    {
        "stopped" => WalkEndReason.Stopped,
        "reset" => WalkEndReason.Reset,
        "timeout" => WalkEndReason.Timeout,
        _ => null,
    };

    private static string Format(DateTimeOffset value) =>
        value.UtcDateTime.ToString(TimeFormat, CultureInfo.InvariantCulture);

    private static DateTimeOffset Parse(string text) =>
        DateTimeOffset.ParseExact(text, TimeFormat, CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal);
}
