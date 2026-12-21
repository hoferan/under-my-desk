using FluentAssertions;
using Microsoft.Data.Sqlite;
using UnderMyDesk.Core.Sessions;
using UnderMyDesk.Core.Units;
using UnderMyDesk.Data;

namespace UnderMyDesk.Data.Tests;

public sealed class WalkRepositoryTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "undermydesk-tests-" + Guid.NewGuid().ToString("N"));
    private string DbPath => Path.Combine(_dir, "sub", "undermydesk.db");

    private WalkRepository CreateRepo()
    {
        var repo = new WalkRepository(DbPath);
        repo.EnsureCreated(Km);
        return repo;
    }

    private static readonly Func<ulong?, DistanceUnit> Km = _ => DistanceUnit.Kilometre;

    // Keeps the stored distances as they are, for tests about the schema.
    private static readonly Func<ulong?, DistanceUnit> Miles = _ => DistanceUnit.Mile;

    private static DateTimeOffset T(int day, int hour = 8) => new(2026, 12, day, hour, 30, 15, 123, TimeSpan.Zero);

    private static Walk NewWalk(DateTimeOffset start, DateTimeOffset? end = null) =>
        new(0, start, end, 1800, 2345.5, 3100, 98.7);

    [Fact]
    public void Insert_then_GetWalks_roundtrips_all_fields()
    {
        var repo = CreateRepo();
        var walk = NewWalk(T(3), T(3, 9));

        var id = repo.Insert(walk);
        var result = repo.GetWalks(T(3).AddHours(-1), T(3).AddHours(5));

        id.Should().BeGreaterThan(0);
        result.Should().ContainSingle().Which.Should().Be(walk with { Id = id });
        result[0].StartedAt.Offset.Should().Be(TimeSpan.Zero);
    }

    [Fact]
    public void Insert_stores_non_utc_offsets_as_the_same_instant()
    {
        var repo = CreateRepo();
        var local = new DateTimeOffset(2026, 12, 3, 9, 30, 0, TimeSpan.FromHours(1));

        repo.Insert(NewWalk(local));
        var result = repo.GetWalks(local.AddHours(-1), local.AddHours(1));

        result.Should().ContainSingle().Which.StartedAt.Should().Be(local);
    }

    [Fact]
    public void Update_changes_all_columns_of_the_walk()
    {
        var repo = CreateRepo();
        var id = repo.Insert(NewWalk(T(3)));
        var updated = new Walk(id, T(3), T(3, 9), 3600, 5000.25, 6500, 200.5);

        repo.Update(updated);

        repo.GetWalks(T(3).AddHours(-1), T(3).AddHours(1)).Should().ContainSingle().Which.Should().Be(updated);
    }

    [Fact]
    public void GetOpenWalk_returns_unfinished_walk()
    {
        var repo = CreateRepo();
        repo.GetOpenWalk().Should().BeNull();
        repo.Insert(NewWalk(T(1), T(1, 9)));
        repo.GetOpenWalk().Should().BeNull();

        var id = repo.Insert(NewWalk(T(2)));

        repo.GetOpenWalk().Should().Be(NewWalk(T(2)) with { Id = id });
    }

    [Fact]
    public void Delete_removes_walk_and_its_samples()
    {
        var repo = CreateRepo();
        var id = repo.Insert(NewWalk(T(3)));
        var other = repo.Insert(NewWalk(T(4)));
        repo.AddSample(id, new Sample(T(3), 3.5, 10, 5, 10, 0.5));
        repo.AddSample(other, new Sample(T(4), 3.5, 10, 5, 10, 0.5));

        repo.Delete(id);

        repo.GetWalks(T(1), T(10)).Should().ContainSingle().Which.Id.Should().Be(other);
        repo.GetSamples(id, T(1)).Should().BeEmpty();
        repo.GetSamples(other, T(1)).Should().HaveCount(1);
    }

    [Fact]
    public void Restore_brings_back_a_deleted_walk_with_its_id_and_samples()
    {
        var repo = CreateRepo();
        var walk = FullWalk(T(3), T(3, 9), WalkEndReason.Stopped);
        var id = repo.Insert(walk);
        var s1 = new Sample(T(3), 3.2, 10, 8.9, 12, 0.4);
        var s2 = new Sample(T(3).AddSeconds(10), 3.4, 20, 18.1, 25, 0.9);
        repo.AddSample(id, s1);
        repo.AddSample(id, s2);
        var samples = repo.GetSamples(id, DateTimeOffset.MinValue);
        repo.Delete(id);

        var restored = repo.Restore(walk with { Id = id }, samples);

        restored.Should().Be(id);
        repo.GetWalks(T(1), T(10)).Should().ContainSingle().Which.Should().Be(walk with { Id = id });
        repo.GetSamples(id, DateTimeOffset.MinValue).Should().Equal(s1, s2);
    }

    [Fact]
    public void Restore_takes_a_new_id_when_the_old_one_is_in_use()
    {
        var repo = CreateRepo();
        var walk = NewWalk(T(3), T(3, 9));
        var id = repo.Insert(walk);
        repo.Delete(id);
        var newer = repo.Insert(NewWalk(T(4)));
        newer.Should().Be(id, "SQLite reuses the highest rowid after a delete");

        var restored = repo.Restore(walk with { Id = id }, [new Sample(T(3), 3.2, 10, 8.9, 12, 0.4)]);

        restored.Should().NotBe(id);
        repo.GetWalks(T(1), T(10)).Select(w => w.Id).Should().BeEquivalentTo([id, restored]);
        repo.GetSamples(restored, T(1)).Should().ContainSingle();
        repo.GetSamples(id, T(1)).Should().BeEmpty();
    }

    [Fact]
    public void EnsureCreated_creates_missing_folder_and_is_idempotent()
    {
        Directory.Exists(Path.GetDirectoryName(DbPath)).Should().BeFalse();
        var repo = new WalkRepository(DbPath);

        repo.EnsureCreated(Km);
        var id = repo.Insert(NewWalk(T(3)));
        repo.EnsureCreated(Km);

        File.Exists(DbPath).Should().BeTrue();
        repo.GetWalks(T(1), T(10)).Should().ContainSingle().Which.Id.Should().Be(id);
    }

    [Fact]
    public void GetWalks_filters_by_start_time_range()
    {
        var repo = CreateRepo();
        repo.Insert(NewWalk(T(2, 23)));
        var inside1 = repo.Insert(NewWalk(T(3, 0).AddMilliseconds(-123).AddSeconds(-15).AddMinutes(-30)));
        var inside2 = repo.Insert(NewWalk(T(3, 20)));
        repo.Insert(NewWalk(T(4, 0).AddMilliseconds(-123).AddSeconds(-15).AddMinutes(-30)));

        var from = new DateTimeOffset(2026, 12, 3, 0, 0, 0, TimeSpan.Zero);
        var to = new DateTimeOffset(2026, 12, 4, 0, 0, 0, TimeSpan.Zero);
        var result = repo.GetWalks(from, to);

        result.Select(w => w.Id).Should().Equal(inside1, inside2);
    }

    [Fact]
    public void AddSample_then_GetSamples_filters_by_since()
    {
        var repo = CreateRepo();
        var id = repo.Insert(NewWalk(T(3)));
        var s1 = new Sample(T(3), 3.2, 10, 8.9, 12, 0.4);
        var s2 = new Sample(T(3).AddSeconds(10), 3.4, 20, 18.1, 25, 0.9);
        var s3 = new Sample(T(3).AddSeconds(20), 3.6, 30, 27.5, 38, 1.4);
        repo.AddSample(id, s3);
        repo.AddSample(id, s1);
        repo.AddSample(id, s2);

        repo.GetSamples(id, s2.At).Should().Equal(s2, s3);
    }

    private static Walk FullWalk(DateTimeOffset start, DateTimeOffset? end, WalkEndReason? reason) =>
        new(0, start, end, 1800, 2345.5, 3100, 98.7, start.AddMinutes(29),
            new PadCounters(120, 160.93, 250, 7.5), reason);

    private long UserVersion()
    {
        using var conn = new SqliteConnection($"Data Source={DbPath};Pooling=False");
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "PRAGMA user_version;";
        return (long)cmd.ExecuteScalar()!;
    }

    private void CreateVersion1Database(DateTimeOffset start)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(DbPath)!);
        using var conn = new SqliteConnection($"Data Source={DbPath};Pooling=False");
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            PRAGMA journal_mode=WAL;
            CREATE TABLE IF NOT EXISTS walks (
                id          INTEGER PRIMARY KEY,
                started_at  TEXT NOT NULL,
                ended_at    TEXT NULL,
                elapsed_sec INTEGER,
                distance_m  REAL,
                steps       INTEGER,
                kcal        REAL
            );
            CREATE TABLE IF NOT EXISTS samples (
                walk_id     INTEGER REFERENCES walks(id) ON DELETE CASCADE,
                at          TEXT,
                speed_kmh   REAL,
                elapsed_sec INTEGER,
                distance_m  REAL,
                steps       INTEGER,
                kcal        REAL
            );
            CREATE INDEX IF NOT EXISTS ix_walks_started_at ON walks(started_at);
            CREATE INDEX IF NOT EXISTS ix_samples_walk_at ON samples(walk_id, at);
            INSERT INTO walks (started_at, ended_at, elapsed_sec, distance_m, steps, kcal)
            VALUES ($start, NULL, 1800, 2345.5, 3100, 98.7);
            INSERT INTO samples (walk_id, at, speed_kmh, elapsed_sec, distance_m, steps, kcal)
            VALUES (1, $start, 3.5, 10, 5, 10, 0.5);
            """;
        cmd.Parameters.AddWithValue("$start", start.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ss.fffZ"));
        cmd.ExecuteNonQuery();
    }

    // As version 2 of the schema created it, with one open walk and one sample.
    private void CreateVersion2Database(DateTimeOffset start)
    {
        CreateVersion1Database(start);
        using var conn = new SqliteConnection($"Data Source={DbPath};Pooling=False");
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            ALTER TABLE walks ADD COLUMN last_active_at TEXT NULL;
            ALTER TABLE walks ADD COLUMN offset_elapsed_sec INTEGER NOT NULL DEFAULT 0;
            ALTER TABLE walks ADD COLUMN offset_distance_m REAL NOT NULL DEFAULT 0;
            ALTER TABLE walks ADD COLUMN offset_steps INTEGER NOT NULL DEFAULT 0;
            ALTER TABLE walks ADD COLUMN offset_kcal REAL NOT NULL DEFAULT 0;
            ALTER TABLE walks ADD COLUMN end_reason TEXT NULL;
            UPDATE walks SET ended_at = $end, end_reason = 'timeout';
            PRAGMA user_version = 2;
            """;
        cmd.Parameters.AddWithValue("$end", start.AddMinutes(30).UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ss.fffZ"));
        cmd.ExecuteNonQuery();
    }

    [Fact]
    public void EnsureCreated_creates_a_version_4_database_without_a_copy_of_it()
    {
        CreateRepo();

        UserVersion().Should().Be(4);
        File.Exists(DbPath + WalkRepository.BeforeV4Suffix).Should().BeFalse();
    }

    [Fact]
    public void EnsureCreated_migrates_a_version_2_database_and_keeps_its_walks()
    {
        CreateVersion2Database(T(3));
        var repo = new WalkRepository(DbPath);

        repo.EnsureCreated(Miles);
        repo.EnsureCreated(Miles);

        UserVersion().Should().Be(4);
        var old = NewWalk(T(3), T(3).AddMinutes(30)) with { Id = 1, EndReason = WalkEndReason.Timeout };
        repo.GetWalks(T(3).AddHours(-1), T(3).AddHours(1)).Should().ContainSingle().Which.Should().Be(old);
        repo.GetSamples(1, T(1)).Should().ContainSingle();
        repo.GetLastEndedWalk(0x545000274406).Should().Be(old, "a walk from before v3 counts for every pad");
        var full = FullWalk(T(4), T(4, 9), WalkEndReason.Stopped) with { PadAddress = 0x545000274406 };
        var id = repo.Insert(full);
        repo.GetWalks(T(4).AddHours(-1), T(4).AddHours(1)).Should().ContainSingle().Which.Should().Be(full with { Id = id });
    }

    // As version 3 of the schema created it: the walk from version 2 without a pad, and walks of pads 1 and 2, each
    // with a sample. Distances and speeds were decoded as if every console showed miles.
    private void CreateVersion3Database()
    {
        CreateVersion2Database(T(3));
        using var conn = new SqliteConnection($"Data Source={DbPath};Pooling=False");
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            ALTER TABLE walks ADD COLUMN pad_address INTEGER NULL;
            INSERT INTO walks (id, started_at, ended_at, elapsed_sec, distance_m, steps, kcal, offset_distance_m, pad_address)
            VALUES (2, '2026-12-04T08:30:15.123Z', '2026-12-04T09:30:15.123Z', 2876, 2703.69792, 3281, 114, 160.9344, 1),
                   (3, '2026-12-05T08:30:15.123Z', '2026-12-05T09:30:15.123Z', 1800, 1609.344, 2000, 70, 0, 2);
            INSERT INTO samples (walk_id, at, speed_kmh, elapsed_sec, distance_m, steps, kcal)
            VALUES (2, '2026-12-04T08:40:15.123Z', 4.02336, 600, 563.2704, 700, 24),
                   (3, '2026-12-05T08:40:15.123Z', 4.02336, 600, 563.2704, 700, 24);
            PRAGMA user_version = 3;
            """;
        cmd.ExecuteNonQuery();
    }

    private static readonly Func<ulong?, DistanceUnit> KmExceptPad2 =
        pad => pad == 2 ? DistanceUnit.Mile : DistanceUnit.Kilometre;

    [Fact]
    public void Migrating_to_version_4_divides_distance_and_speed_of_walks_from_pads_set_to_km()
    {
        CreateVersion3Database();
        var repo = new WalkRepository(DbPath);

        repo.EnsureCreated(KmExceptPad2);

        UserVersion().Should().Be(4);
        var walks = repo.GetWalks(T(1), T(6)).ToDictionary(w => w.Id);
        walks[1].DistanceM.Should().BeApproximately(2345.5 / 1.609344, 0.001, "a walk without a pad takes the unit for null");
        walks[2].DistanceM.Should().BeApproximately(1680, 0.001);
        walks[2].Offset.DistanceM.Should().BeApproximately(100, 0.001);
        walks[2].ElapsedSec.Should().Be(2876);
        walks[2].Steps.Should().Be(3281);
        walks[2].Kcal.Should().Be(114);
        var sample = repo.GetSamples(2, T(1)).Should().ContainSingle().Subject;
        sample.SpeedKmh.Should().BeApproximately(2.5, 0.0001);
        sample.DistanceM.Should().BeApproximately(350, 0.001);
        sample.Steps.Should().Be(700);
        repo.GetSamples(1, T(1)).Should().ContainSingle().Which.SpeedKmh.Should().BeApproximately(3.5 / 1.609344, 0.0001);
    }

    [Fact]
    public void Migrating_to_version_4_leaves_walks_from_pads_set_to_miles_alone()
    {
        CreateVersion3Database();
        var repo = new WalkRepository(DbPath);

        repo.EnsureCreated(KmExceptPad2);

        repo.GetWalks(T(5), T(6)).Should().ContainSingle().Which.DistanceM.Should().Be(1609.344);
        repo.GetSamples(3, T(1)).Should().ContainSingle().Which.SpeedKmh.Should().Be(4.02336);
    }

    [Fact]
    public void Migrating_to_version_4_runs_once()
    {
        CreateVersion3Database();
        var repo = new WalkRepository(DbPath);

        repo.EnsureCreated(Km);
        repo.EnsureCreated(Km);

        repo.GetWalks(T(4), T(5)).Should().ContainSingle().Which.DistanceM.Should().BeApproximately(1680, 0.001);
    }

    [Fact]
    public void Migrating_to_version_4_first_keeps_a_copy_of_the_database_as_it_was()
    {
        CreateVersion3Database();
        var repo = new WalkRepository(DbPath);

        repo.EnsureCreated(Km);

        var copyPath = DbPath + WalkRepository.BeforeV4Suffix;
        new WalkRepository(copyPath).GetWalks(T(4), T(5)).Should().ContainSingle().Which.DistanceM.Should().Be(2703.69792);
        using var conn = new SqliteConnection($"Data Source={copyPath};Pooling=False");
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "PRAGMA user_version;";
        ((long)cmd.ExecuteScalar()!).Should().Be(3);
    }

    [Fact]
    public void Migrating_to_version_4_keeps_a_copy_that_is_already_there()
    {
        CreateVersion3Database();
        File.WriteAllText(DbPath + WalkRepository.BeforeV4Suffix, "older copy");
        var repo = new WalkRepository(DbPath);

        repo.EnsureCreated(Km);

        UserVersion().Should().Be(4);
        repo.GetWalks(T(4), T(5)).Should().ContainSingle().Which.DistanceM.Should().BeApproximately(1680, 0.001);
        File.ReadAllText(DbPath + WalkRepository.BeforeV4Suffix).Should().Be("older copy");
    }

    [Fact]
    public void ScaleDistancesOf_scales_only_that_pads_walks_and_samples()
    {
        CreateVersion3Database();
        var repo = new WalkRepository(DbPath);
        repo.EnsureCreated(Miles);

        repo.ScaleDistancesOf(1, 0.5).Should().Be(1);

        var walks = repo.GetWalks(T(1), T(6)).ToDictionary(w => w.Id);
        walks[1].DistanceM.Should().Be(2345.5, "a walk without a pad");
        walks[2].DistanceM.Should().BeApproximately(1351.84896, 0.0001);
        walks[2].Offset.DistanceM.Should().BeApproximately(80.4672, 0.0001);
        walks[3].DistanceM.Should().Be(1609.344);
        var sample = repo.GetSamples(2, T(1)).Single();
        sample.SpeedKmh.Should().BeApproximately(2.01168, 0.00001);
        sample.DistanceM.Should().BeApproximately(281.6352, 0.0001);
        repo.GetSamples(3, T(1)).Single().SpeedKmh.Should().Be(4.02336);
        repo.ScaleDistancesOf(99, 0.5).Should().Be(0);
    }

    [Fact]
    public void Insert_Update_and_Restore_roundtrip_the_pad_address()
    {
        var repo = CreateRepo();
        const ulong pad = 0xFFFF_FFFF_FFFF;
        var walk = FullWalk(T(3), null, null) with { PadAddress = pad };
        var id = repo.Insert(walk);
        repo.GetOpenWalk().Should().Be(walk with { Id = id });

        repo.Update(walk with { Id = id, PadAddress = null });
        repo.GetOpenWalk()!.PadAddress.Should().BeNull();

        repo.Delete(id);
        repo.Restore(walk with { Id = id }, []);
        repo.GetOpenWalk()!.PadAddress.Should().Be(pad);
    }

    [Fact]
    public void GetLastEndedWalk_takes_the_pads_own_walks()
    {
        const ulong home = 0x545000274406;
        const ulong office = 0x112233445566;
        var repo = CreateRepo();
        repo.GetLastEndedWalk(home).Should().BeNull();
        var homeWalk = FullWalk(T(2), T(2, 9), WalkEndReason.Timeout) with { PadAddress = home };
        var homeId = repo.Insert(homeWalk);

        repo.GetLastEndedWalk(home).Should().Be(homeWalk with { Id = homeId });
        repo.GetLastEndedWalk(office).Should().BeNull();

        var officeWalk = FullWalk(T(3), T(3, 9), WalkEndReason.Stopped) with { PadAddress = office };
        var officeId = repo.Insert(officeWalk);
        repo.GetLastEndedWalk(office).Should().Be(officeWalk with { Id = officeId });
        repo.GetLastEndedWalk(home).Should().Be(homeWalk with { Id = homeId });
    }

    [Fact]
    public void GetLastEndedWalk_falls_back_to_walks_without_a_pad_until_one_has_a_pad()
    {
        const ulong home = 0x545000274406;
        const ulong office = 0x112233445566;
        var repo = CreateRepo();
        var legacy = FullWalk(T(1), T(1, 9), WalkEndReason.Timeout);
        var legacyId = repo.Insert(legacy);

        repo.GetLastEndedWalk(home).Should().Be(legacy with { Id = legacyId });
        repo.GetLastEndedWalk(office).Should().Be(legacy with { Id = legacyId });

        // Even an open walk with a pad ends the fallback.
        repo.Insert(FullWalk(T(2), null, null) with { PadAddress = home });
        repo.GetLastEndedWalk(office).Should().BeNull();
        repo.GetLastEndedWalk(home).Should().BeNull();
    }

    [Fact]
    public void GetLastEndedWalk_keeps_the_fallback_while_only_made_up_addresses_are_saved()
    {
        const ulong home = 0x545000274406;
        var repo = CreateRepo();
        var legacy = FullWalk(T(1), T(1, 9), WalkEndReason.Timeout);
        var legacyId = repo.Insert(legacy);

        // 49 bits and more: no Bluetooth pad has such an address.
        repo.Insert(FullWalk(T(2), T(2, 9), WalkEndReason.Stopped) with { PadAddress = 0x7E57_0000_0000_0000 });
        repo.Insert(FullWalk(T(2, 10), T(2, 11), WalkEndReason.Stopped) with { PadAddress = 0x1_0000_0000_0000 });

        repo.GetLastEndedWalk(home).Should().Be(legacy with { Id = legacyId });
    }

    [Fact]
    public void InsertAll_writes_every_walk_in_one_go()
    {
        var repo = CreateRepo();
        var walks = new[] { NewWalk(T(1), T(1, 9)), NewWalk(T(2), T(2, 9)), NewWalk(T(3), T(3, 9)) };

        var ids = repo.InsertAll(walks);

        ids.Should().HaveCount(3).And.OnlyHaveUniqueItems();
        repo.GetWalks(T(1).AddDays(-1), T(4)).Should().Equal(walks.Zip(ids, (w, id) => w with { Id = id }));
    }

    [Fact]
    public void InsertAll_writes_nothing_when_a_walk_fails()
    {
        var repo = CreateRepo();
        static IEnumerable<Walk> FailingAfterTwo()
        {
            yield return NewWalk(T(1), T(1, 9));
            yield return NewWalk(T(2), T(2, 9));
            throw new InvalidOperationException("broken");
        }

        var act = () => repo.InsertAll(FailingAfterTwo());

        act.Should().Throw<InvalidOperationException>();
        repo.GetWalks(DateTimeOffset.MinValue, DateTimeOffset.MaxValue).Should().BeEmpty();
    }

    [Fact]
    public void DeleteWalksOf_deletes_only_that_pads_walks_and_their_samples()
    {
        const ulong home = 0x545000274406;
        const ulong office = 0x112233445566;
        var repo = CreateRepo();
        var homeId = repo.Insert(NewWalk(T(1), T(1, 9)) with { PadAddress = home });
        repo.AddSample(homeId, new Sample(T(1), 3.0, 60, 50, 70, 3));
        repo.Insert(NewWalk(T(2), T(2, 9)) with { PadAddress = home });
        var officeId = repo.Insert(NewWalk(T(3), T(3, 9)) with { PadAddress = office });
        var legacyId = repo.Insert(NewWalk(T(4), T(4, 9)));

        repo.DeleteWalksOf(home).Should().Be(2);

        repo.GetWalks(DateTimeOffset.MinValue, DateTimeOffset.MaxValue).Select(w => w.Id)
            .Should().Equal(officeId, legacyId);
        repo.GetSamples(homeId, DateTimeOffset.MinValue).Should().BeEmpty();
        repo.DeleteWalksOf(home).Should().Be(0);
    }

    [Fact]
    public void Insert_and_Update_roundtrip_activity_offset_and_end_reason()
    {
        var repo = CreateRepo();
        var open = FullWalk(T(3), null, null);
        var id = repo.Insert(open);
        repo.GetOpenWalk().Should().Be(open with { Id = id });

        var ended = open with { Id = id, EndedAt = T(3, 9), LastActiveAt = T(3, 9), EndReason = WalkEndReason.Timeout };
        repo.Update(ended);

        repo.GetWalks(T(3).AddHours(-1), T(3).AddHours(1)).Should().ContainSingle().Which.Should().Be(ended);
        foreach (var reason in new[] { WalkEndReason.Stopped, WalkEndReason.Reset })
        {
            repo.Update(ended with { EndReason = reason });
            repo.GetLastEndedWalk(1)!.EndReason.Should().Be(reason);
        }
    }

    [Fact]
    public void EnsureCreated_migrates_a_version_1_database()
    {
        CreateVersion1Database(T(3));
        var repo = new WalkRepository(DbPath);

        repo.EnsureCreated(Miles);
        repo.EnsureCreated(Miles);

        UserVersion().Should().Be(4);
        repo.GetOpenWalk().Should().Be(NewWalk(T(3)) with { Id = 1 });
        repo.GetSamples(1, T(1)).Should().ContainSingle();
        var full = FullWalk(T(4), T(4, 9), WalkEndReason.Stopped);
        var id = repo.Insert(full);
        repo.GetWalks(T(4).AddHours(-1), T(4).AddHours(1)).Should().ContainSingle().Which.Should().Be(full with { Id = id });
    }

    [Fact]
    public void GetLastEndedWalk_returns_the_walk_that_ended_last()
    {
        var repo = CreateRepo();
        repo.GetLastEndedWalk(1).Should().BeNull();
        repo.Insert(FullWalk(T(1), T(1, 9), WalkEndReason.Stopped));
        var last = FullWalk(T(2), T(2, 9), WalkEndReason.Timeout);
        var lastId = repo.Insert(last);
        repo.Insert(FullWalk(T(3), null, null));

        repo.GetLastEndedWalk(1).Should().Be(last with { Id = lastId });
    }

    [Fact]
    public void CloseOpenWalksExceptNewest_ends_older_open_walks_by_timeout()
    {
        var repo = CreateRepo();
        var withActivity = FullWalk(T(1), null, null);
        var withActivityId = repo.Insert(withActivity);
        var legacyId = repo.Insert(NewWalk(T(2)));
        var newest = FullWalk(T(3), null, null);
        var newestId = repo.Insert(newest);
        var endedId = repo.Insert(NewWalk(T(1, 6), T(1, 7)));

        repo.CloseOpenWalksExceptNewest().Should().Be(2);

        var walks = repo.GetWalks(T(1).AddDays(-1), T(4)).ToDictionary(w => w.Id);
        walks[withActivityId].Should().Be(withActivity with
        {
            Id = withActivityId, EndedAt = withActivity.LastActiveAt, EndReason = WalkEndReason.Timeout
        });
        walks[legacyId].Should().Be(NewWalk(T(2)) with
        {
            Id = legacyId, EndedAt = T(2).AddSeconds(1800), EndReason = WalkEndReason.Timeout
        });
        walks[newestId].Should().Be(newest with { Id = newestId });
        walks[endedId].EndReason.Should().BeNull();
        repo.CloseOpenWalksExceptNewest().Should().Be(0);
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
    }
}
