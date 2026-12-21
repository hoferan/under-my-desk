using System.IO.Compression;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using UnderMyDesk.Core.Sessions;
using UnderMyDesk.Core.Units;

namespace UnderMyDesk.Data.Tests;

public sealed class DataBackupTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 4, 14, 5, 0, TimeSpan.FromHours(1));

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "undermydesk-backup-tests-" + Guid.NewGuid().ToString("N"));

    public DataBackupTests()
    {
        Directory.CreateDirectory(Path.Combine(_dir, "old"));
        Directory.CreateDirectory(Path.Combine(_dir, "new"));
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        try
        {
            Directory.Delete(_dir, true);
        }
        catch (IOException)
        {
        }
    }

    private string Db(string pc) => Path.Combine(_dir, pc, "undermydesk.db");
    private string Settings(string pc) => Path.Combine(_dir, pc, "settings.json");
    private string Zip => Path.Combine(_dir, "UnderMyDesk-backup-2026-12-04.zip");

    private static Walk NewWalk(int steps) =>
        new(0, new DateTimeOffset(2026, 12, 3, 8, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 12, 3, 8, 30, 0, TimeSpan.Zero),
            1800, 2400, steps, 95);

    /// <summary>A data folder with one walk per step count and the given settings text.</summary>
    private WalkRepository DataFolder(string pc, string settings, params int[] steps)
    {
        var repo = new WalkRepository(Db(pc));
        repo.EnsureCreated(_ => DistanceUnit.Kilometre);
        foreach (var s in steps)
            repo.Insert(NewWalk(s));
        File.WriteAllText(Settings(pc), settings);
        return repo;
    }

    private static int[] Steps(string db) =>
        new WalkRepository(db).GetWalks(DateTimeOffset.MinValue.AddYears(1), DateTimeOffset.MaxValue.AddYears(-1))
            .Select(w => w.Steps).ToArray();

    private void WriteZip(params (string Name, byte[] Content)[] entries)
    {
        using var zip = ZipFile.Open(Zip, ZipArchiveMode.Create);
        foreach (var (name, content) in entries)
        {
            using var stream = zip.CreateEntry(name).Open();
            stream.Write(content);
        }
    }

    private void SetUserVersion(string db, int version)
    {
        using var conn = new SqliteConnection($"Data Source={db};Pooling=False");
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = $"PRAGMA user_version = {version};";
        cmd.ExecuteNonQuery();
    }

    [Fact]
    public void Default_name_carries_the_day() =>
        DataBackup.DefaultFileName(new DateOnly(2026, 12, 4)).Should().Be("UnderMyDesk-backup-2026-12-04.zip");

    [Fact]
    public void A_backup_holds_the_database_and_the_settings()
    {
        DataFolder("old", """{ "DailyStepGoal": 8000 }""", 1000, 2000);

        DataBackup.Create(Db("old"), Settings("old"), Zip, Now);

        using var zip = ZipFile.OpenRead(Zip);
        zip.Entries.Select(e => e.FullName).Should().BeEquivalentTo(DataBackup.DbEntry, DataBackup.SettingsEntry);
        DataBackup.Inspect(Zip).CreatedAt.Date.Should().Be(new DateTime(2026, 12, 4));
        File.Exists(Zip + ".partial").Should().BeFalse();
    }

    [Fact]
    public void A_backup_of_a_database_in_use_includes_the_latest_walk()
    {
        var repo = DataFolder("old", "{}", 1000);
        // A reader holding the database open keeps the newest walk in the -wal file instead of the database file.
        using var reader = new SqliteConnection($"Data Source={Db("old")};Pooling=False");
        reader.Open();
        using (var begin = reader.CreateCommand())
        {
            begin.CommandText = "BEGIN; SELECT COUNT(*) FROM walks;";
            begin.ExecuteScalar();
        }
        repo.Insert(NewWalk(3000));
        File.Exists(Db("old") + "-wal").Should().BeTrue();

        DataBackup.Create(Db("old"), Settings("old"), Zip, Now);
        DataBackup.Restore(Zip, Db("new"), Settings("new"));

        Steps(Db("new")).Should().BeEquivalentTo([1000, 3000]);
    }

    [Fact]
    public void Restoring_replaces_the_data_and_keeps_the_old_files()
    {
        DataFolder("old", """{ "DailyStepGoal": 8000 }""", 1000, 2000);
        DataBackup.Create(Db("old"), Settings("old"), Zip, Now);
        DataFolder("new", """{ "DailyStepGoal": 12000 }""", 5000);
        File.WriteAllText(Db("new") + "-wal", "stale");

        var info = DataBackup.Restore(Zip, Db("new"), Settings("new"));

        info.CreatedAt.Date.Should().Be(new DateTime(2026, 12, 4));
        Steps(Db("new")).Should().BeEquivalentTo([1000, 2000]);
        File.ReadAllText(Settings("new")).Should().Contain("8000");
        Steps(Db("new") + DataBackup.BeforeRestoreSuffix).Should().BeEquivalentTo([5000]);
        File.ReadAllText(Settings("new") + DataBackup.BeforeRestoreSuffix).Should().Contain("12000");
        File.ReadAllText(Db("new") + "-wal" + DataBackup.BeforeRestoreSuffix).Should().Be("stale");
        Directory.GetFiles(Path.Combine(_dir, "new"), "*.restoring").Should().BeEmpty();
    }

    [Fact]
    public void Restoring_into_an_empty_folder_needs_no_old_files()
    {
        DataFolder("old", "{}", 1000);
        DataBackup.Create(Db("old"), Settings("old"), Zip, Now);

        DataBackup.Restore(Zip, Db("new"), Settings("new"));

        Steps(Db("new")).Should().BeEquivalentTo([1000]);
        Directory.GetFiles(Path.Combine(_dir, "new"), "*" + DataBackup.BeforeRestoreSuffix).Should().BeEmpty();
    }

    [Fact]
    public void A_missing_settings_file_is_backed_up_as_empty_settings()
    {
        DataFolder("old", "{}", 1000);
        File.Delete(Settings("old"));

        DataBackup.Create(Db("old"), Settings("old"), Zip, Now);
        DataBackup.Restore(Zip, Db("new"), Settings("new"));

        File.ReadAllText(Settings("new")).Should().Be("{}");
    }

    [Fact]
    public void A_file_that_is_not_a_zip_is_refused()
    {
        File.WriteAllText(Zip, "hello");

        var inspect = () => DataBackup.Inspect(Zip);

        inspect.Should().Throw<BackupException>().WithMessage(DataBackup.NotABackup);
    }

    [Theory]
    [InlineData(DataBackup.DbEntry)]
    [InlineData(DataBackup.SettingsEntry)]
    public void A_zip_without_both_files_is_refused(string only)
    {
        WriteZip((only, "{}"u8.ToArray()));

        var inspect = () => DataBackup.Inspect(Zip);

        inspect.Should().Throw<BackupException>().WithMessage(DataBackup.NotABackup);
    }

    [Fact]
    public void A_database_that_does_not_open_is_refused()
    {
        WriteZip((DataBackup.DbEntry, "not a database at all, just some text"u8.ToArray()), (DataBackup.SettingsEntry, "{}"u8.ToArray()));

        var inspect = () => DataBackup.Inspect(Zip);

        inspect.Should().Throw<BackupException>().WithMessage(DataBackup.Damaged);
    }

    [Fact]
    public void A_database_without_walks_is_refused()
    {
        using (var conn = new SqliteConnection($"Data Source={Db("old")};Pooling=False"))
        {
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "CREATE TABLE other (x INTEGER);";
            cmd.ExecuteNonQuery();
        }
        File.WriteAllText(Settings("old"), "{}");
        DataBackup.Create(Db("old"), Settings("old"), Zip, Now);

        var inspect = () => DataBackup.Inspect(Zip);

        inspect.Should().Throw<BackupException>().WithMessage(DataBackup.Damaged);
    }

    [Fact]
    public void Settings_that_are_not_json_are_refused()
    {
        DataFolder("old", "{ not json", 1000);
        DataBackup.Create(Db("old"), Settings("old"), Zip, Now);

        var inspect = () => DataBackup.Inspect(Zip);

        inspect.Should().Throw<BackupException>().WithMessage(DataBackup.Damaged);
    }

    [Fact]
    public void A_backup_from_a_newer_version_is_refused_and_changes_nothing()
    {
        DataFolder("old", "{}", 1000);
        SetUserVersion(Db("old"), WalkRepository.SchemaVersion + 1);
        DataBackup.Create(Db("old"), Settings("old"), Zip, Now);
        DataFolder("new", "{}", 5000);

        var restore = () => DataBackup.Restore(Zip, Db("new"), Settings("new"));

        restore.Should().Throw<BackupException>().WithMessage(DataBackup.FromNewerVersion);
        Steps(Db("new")).Should().BeEquivalentTo([5000]);
        Directory.GetFiles(Path.Combine(_dir, "new")).Select(Path.GetFileName)
            .Should().BeEquivalentTo("undermydesk.db", "settings.json");
    }

    [Fact]
    public void A_backup_from_an_older_version_is_accepted()
    {
        DataFolder("old", "{}", 1000);
        SetUserVersion(Db("old"), 2);
        DataBackup.Create(Db("old"), Settings("old"), Zip, Now);

        DataBackup.Inspect(Zip).Should().NotBeNull();
    }

    [Fact]
    public void A_failed_swap_puts_the_old_files_back()
    {
        DataFolder("old", "{}", 1000);
        DataBackup.Create(Db("old"), Settings("old"), Zip, Now);
        new WalkRepository(Db("new")).EnsureCreated(_ => DistanceUnit.Kilometre);
        new WalkRepository(Db("new")).Insert(NewWalk(5000));
        // A folder where the settings file belongs makes the last move fail.
        Directory.CreateDirectory(Settings("new"));

        var restore = () => DataBackup.Restore(Zip, Db("new"), Settings("new"));

        restore.Should().Throw<BackupException>().WithMessage(DataBackup.NotReplaced);
        Steps(Db("new")).Should().BeEquivalentTo([5000]);
        File.Exists(Db("new") + DataBackup.BeforeRestoreSuffix).Should().BeFalse();
        Directory.GetFiles(Path.Combine(_dir, "new"), "*.restoring").Should().BeEmpty();
    }
}
