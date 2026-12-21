using System.IO;
using System.Windows;
using System.Windows.Controls;
using FluentAssertions;
using UnderMyDesk.App.Services;
using UnderMyDesk.App.ViewModels;
using UnderMyDesk.App.Views;
using UnderMyDesk.Core.Sessions;
using UnderMyDesk.Core.Units;
using UnderMyDesk.Data;

namespace UnderMyDesk.App.SmokeTests;

public sealed class BackupTests
{
    static readonly DateTimeOffset Now = new(2026, 12, 4, 14, 5, 0, TimeSpan.FromHours(1));

    readonly string _dir = Path.Combine(UiThread.DataFolder, "backup-" + Guid.NewGuid().ToString("N"));
    readonly List<string> _restored = [];

    public BackupTests()
    {
        Directory.CreateDirectory(_dir);
        var repo = new WalkRepository(DbPath);
        repo.EnsureCreated(_ => DistanceUnit.Kilometre);
        repo.Insert(new Walk(0, Now.AddHours(-3), Now.AddHours(-2), 1800, 2400, 3200, 95));
        File.WriteAllText(SettingsPath, "{}");
    }

    string DbPath => Path.Combine(_dir, "undermydesk.db");
    string SettingsPath => Path.Combine(_dir, "settings.json");
    string Zip => Path.Combine(_dir, "UnderMyDesk-backup-2026-12-04.zip");

    BackupViewModel Model(string? saveTo = null, string? open = null, Func<string, Task>? restore = null) =>
        new(DbPath, SettingsPath, _ => saveTo, () => open, restore ?? (path =>
        {
            _restored.Add(path);
            return Task.CompletedTask;
        }), () => Now);

    [Fact]
    public async Task Back_up_suggests_a_dated_name_and_saves_the_file()
    {
        string? suggested = null;
        var model = new BackupViewModel(DbPath, SettingsPath, name =>
        {
            suggested = name;
            return Zip;
        }, () => null, _ => Task.CompletedTask, () => Now);

        await model.BackUpCommand.ExecuteAsync(null);

        suggested.Should().Be("UnderMyDesk-backup-2026-12-04.zip");
        File.Exists(Zip).Should().BeTrue();
        model.BackupMessage.Should().Be("Saved UnderMyDesk-backup-2026-12-04.zip.");
        model.HasBackupError.Should().BeFalse();
        model.IsBusy.Should().BeFalse();
    }

    [Fact]
    public async Task Cancelling_the_save_does_nothing()
    {
        var model = Model(saveTo: null);

        await model.BackUpCommand.ExecuteAsync(null);

        model.HasBackupMessage.Should().BeFalse();
        model.HasBackupError.Should().BeFalse();
    }

    [Fact]
    public async Task A_backup_that_cannot_be_written_says_so()
    {
        var model = Model(saveTo: Path.Combine(_dir, "missing", "backup.zip"));

        await model.BackUpCommand.ExecuteAsync(null);

        model.BackupError.Should().Be(BackupViewModel.BackupFailed);
        model.HasBackupMessage.Should().BeFalse();
    }

    [Fact]
    public void A_file_that_is_not_a_backup_is_refused_without_asking()
    {
        File.WriteAllText(Zip, "hello");
        var model = Model(open: Zip);

        model.ChooseRestoreCommand.Execute(null);

        model.RestoreError.Should().Be(DataBackup.NotABackup);
        model.IsConfirming.Should().BeFalse();
    }

    [Fact]
    public async Task Restore_asks_first_and_then_restores_the_chosen_file()
    {
        DataBackup.Create(DbPath, SettingsPath, Zip, Now);
        var model = Model(open: Zip);

        model.ChooseRestoreCommand.Execute(null);

        model.ConfirmText.Should().Be(
            "This replaces all walks and settings on this PC with the backup from 4 December 2026. Continue?");
        _restored.Should().BeEmpty();

        await model.ConfirmRestoreCommand.ExecuteAsync(null);

        _restored.Should().Equal(Zip);
        model.IsBusy.Should().BeTrue();
    }

    [Fact]
    public void Cancel_restores_nothing()
    {
        DataBackup.Create(DbPath, SettingsPath, Zip, Now);
        var model = Model(open: Zip);
        model.ChooseRestoreCommand.Execute(null);

        model.CancelRestoreCommand.Execute(null);

        model.IsConfirming.Should().BeFalse();
        model.ConfirmRestoreCommand.Execute(null);
        _restored.Should().BeEmpty();
    }

    [Fact]
    public async Task A_failing_restore_says_so_and_can_be_tried_again()
    {
        DataBackup.Create(DbPath, SettingsPath, Zip, Now);
        var model = Model(open: Zip, restore: _ => throw new IOException("locked"));
        model.ChooseRestoreCommand.Execute(null);

        await model.ConfirmRestoreCommand.ExecuteAsync(null);

        model.RestoreError.Should().Be(BackupViewModel.RestoreFailed);
        model.IsConfirming.Should().BeFalse();
        model.IsBusy.Should().BeFalse();
    }

    [Fact]
    public void An_error_from_the_last_run_shows_until_the_next_action()
    {
        var model = new BackupViewModel(DbPath, SettingsPath, _ => null, () => null, _ => Task.CompletedTask, () => Now,
            BackupViewModel.RestoreFailed);
        model.RestoreError.Should().Be(BackupViewModel.RestoreFailed);

        model.ChooseRestoreCommand.Execute(null);

        model.HasRestoreError.Should().BeFalse();
    }

    [Theory]
    [MemberData(nameof(XamlSmokeTests.Themes), MemberType = typeof(XamlSmokeTests))]
    public void Settings_shows_the_data_group_and_the_question(string theme) => UiThread.Run(() =>
    {
        UiThread.UseTheme(theme);
        DataBackup.Create(DbPath, SettingsPath, Zip, Now);
        var model = Model(open: Zip);
        var view = new SettingsView(UiThread.NewTracker([]), Updater.NotInstalled, () => null, model);
        UiThread.Layout(view, 1040, 2400);

        view.DataTitle.Text.Should().Be("Data");
        view.BackUpButton.Content.Should().Be("Back up…");
        view.RestoreButton.Content.Should().Be("Restore…");
        view.RestoreConfirmBar.Visibility.Should().Be(Visibility.Collapsed);

        model.ChooseRestoreCommand.Execute(null);
        UiThread.Layout(view, 1040, 2400);

        view.RestoreConfirmBar.Visibility.Should().Be(Visibility.Visible);
        view.RestoreConfirmText.Text.Should().StartWith("This replaces all walks and settings on this PC");
        view.ConfirmRestoreButton.IsEnabled.Should().BeTrue();
        ((TextBlock)view.FindName("RestoreErrorText")).Visibility.Should().Be(Visibility.Collapsed);
    });
}
