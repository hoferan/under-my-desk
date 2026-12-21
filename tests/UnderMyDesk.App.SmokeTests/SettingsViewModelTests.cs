using System.IO;
using FluentAssertions;
using UnderMyDesk.App.Services;
using UnderMyDesk.App.Settings;
using UnderMyDesk.App.ViewModels;
using UnderMyDesk.Core.Pads;
using UnderMyDesk.Core.Units;

namespace UnderMyDesk.App.SmokeTests;

public class SettingsViewModelTests
{
    const ulong Office = 0x112233445566;

    static (SettingsViewModel ViewModel, PadService Pads) NewViewModel(Func<PadAdvertisement?> pick,
        params PadEntry[] pads)
    {
        var tracker = UiThread.NewTracker(pads);
        var viewModel = new SettingsViewModel(tracker, pick);
        viewModel.Attach();
        return (viewModel, tracker.Pads);
    }

    [Fact]
    public void Unit_buttons_set_the_tracker_units() => UiThread.Run(() =>
    {
        var tracker = UiThread.NewTracker([UiThread.Urtm028]);
        var viewModel = new SettingsViewModel(tracker, () => null);
        viewModel.Attach();
        var changed = new List<string?>();
        viewModel.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        (viewModel.IsKilometres, viewModel.IsMiles).Should().Be((true, false));
        (viewModel.IsKcal, viewModel.IsKilojoules, viewModel.IsBeers).Should().Be((true, false, false));

        viewModel.IsMiles = true;
        viewModel.IsKilometres = false;
        viewModel.IsBeers = true;
        viewModel.IsKcal = false;

        tracker.Units.Should().Be(new UnitPrefs(DistanceUnit.Mile, EnergyUnit.Beer));
        (viewModel.IsKilometres, viewModel.IsMiles).Should().Be((false, true));
        (viewModel.IsKcal, viewModel.IsKilojoules, viewModel.IsBeers).Should().Be((false, false, true));
        changed.Should().Contain([nameof(viewModel.IsMiles), nameof(viewModel.IsBeers)]);
        SettingsStore.Load().Units.Should().Be(tracker.Units, "the choice is saved");

        tracker.SetUnits(new UnitPrefs(Energy: EnergyUnit.Kilojoule));
        viewModel.IsKilojoules.Should().BeTrue();
        viewModel.IsKilometres.Should().BeTrue();
        viewModel.Detach();
        File.Delete(SettingsStore.SettingsPath);
    });

    [Fact]
    public void Units_are_saved_as_names() => UiThread.Run(() =>
    {
        SettingsStore.Save(new AppSettings { Units = new UnitPrefs(DistanceUnit.Mile, EnergyUnit.Kilojoule) });

        File.ReadAllText(SettingsStore.SettingsPath).Should().Contain("\"Distance\": \"Mile\"")
            .And.Contain("\"Energy\": \"Kilojoule\"").And.NotContain("Label");
        SettingsStore.Load().Units.Should().Be(new UnitPrefs(DistanceUnit.Mile, EnergyUnit.Kilojoule));

        File.WriteAllText(SettingsStore.SettingsPath, "{ \"Units\": null }");
        SettingsStore.Load().Units.Should().Be(new AppSettings().Units);
        File.Delete(SettingsStore.SettingsPath);
    });

    [Fact]
    public void Empty_list_then_add_pad_adds_a_row() => UiThread.Run(() =>
    {
        var (viewModel, pads) = NewViewModel(() => new PadAdvertisement(Office, "URTM028", [], -60));
        viewModel.NoPads.Should().BeTrue();

        viewModel.AddPadCommand.Execute(null);

        viewModel.HasPads.Should().BeTrue();
        var row = viewModel.Rows.Should().ContainSingle().Subject;
        row.Name.Should().Be("UREVO SpaceWalk E3S");
        row.Details.Should().Be("URTM028 · 11:22:33:44:55:66");
        row.IsHighlighted.Should().BeFalse("only a pad that was already there is highlighted");
        pads.Pads.Should().ContainSingle();
        viewModel.Detach();
    });

    [Fact]
    public void Adding_a_known_pad_only_highlights_its_row() => UiThread.Run(() =>
    {
        var (viewModel, pads) = NewViewModel(() => new PadAdvertisement(UiThread.Urtm028.Address, "URTM028", [], -60),
            UiThread.Urtm028);

        viewModel.AddPadCommand.Execute(null);

        pads.Pads.Should().Equal(UiThread.Urtm028);
        viewModel.Rows.Should().ContainSingle().Which.IsHighlighted.Should().BeTrue();
        viewModel.Detach();
        viewModel.Rows[0].IsHighlighted.Should().BeFalse();
    });

    [Fact]
    public void Cancelled_picker_changes_nothing() => UiThread.Run(() =>
    {
        var (viewModel, pads) = NewViewModel(() => null, UiThread.Urtm028);

        viewModel.AddPadCommand.Execute(null);

        pads.Pads.Should().Equal(UiThread.Urtm028);
        viewModel.Detach();
    });

    [Fact]
    public void Console_unit_items_show_and_set_the_unit_of_the_pads_console() => UiThread.Run(() =>
    {
        var (viewModel, pads) = NewViewModel(() => null, UiThread.Urtm028 with { ConsoleUnit = DistanceUnit.Kilometre });
        var row = viewModel.Rows.Single();
        (row.IsConsoleKm, row.IsConsoleMiles).Should().Be((true, false));

        var changed = new List<string?>();
        row.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        row.IsConsoleMiles = true;

        pads.Pads[0].ConsoleUnit.Should().Be(DistanceUnit.Mile);
        (row.IsConsoleKm, row.IsConsoleMiles).Should().Be((false, true));
        changed.Should().Contain([nameof(row.IsConsoleKm), nameof(row.IsConsoleMiles)]);

        changed.Clear();
        row.IsConsoleMiles = false;
        pads.Pads[0].ConsoleUnit.Should().Be(DistanceUnit.Mile, "unchecking the checked item keeps it");
        row.IsConsoleMiles.Should().BeTrue();
        changed.Should().Contain(nameof(row.IsConsoleMiles), "so the menu checks it again");

        row.IsConsoleKm = true;
        pads.Pads[0].ConsoleUnit.Should().Be(DistanceUnit.Kilometre);
        viewModel.Detach();
    });

    [Fact]
    public void Rename_commits_the_typed_name_cancel_keeps_the_old_one_and_empty_goes_back() => UiThread.Run(() =>
    {
        var (viewModel, pads) = NewViewModel(() => null, UiThread.Urtm028);
        var row = viewModel.Rows.Single();

        row.RenameCommand.Execute(null);
        row.IsRenaming.Should().BeTrue();
        row.EditName.Should().BeEmpty();
        row.ShowPlaceholder.Should().BeTrue();
        row.AutomaticName.Should().Be("UREVO SpaceWalk E3S");
        row.EditName = "Home office";
        row.CommitRenameCommand.Execute(null);
        row.IsRenaming.Should().BeFalse();
        row.Name.Should().Be("Home office");
        pads.Pads[0].CustomName.Should().Be("Home office");

        row.RenameCommand.Execute(null);
        row.EditName.Should().Be("Home office");
        row.EditName = "Something else";
        row.CancelRenameCommand.Execute(null);
        row.CommitRenameCommand.Execute(null);
        row.Name.Should().Be("Home office", "commit after cancel, as lost focus does, changes nothing");

        row.RenameCommand.Execute(null);
        row.EditName = "";
        row.CommitRenameCommand.Execute(null);
        row.Name.Should().Be("UREVO SpaceWalk E3S");
        pads.Pads[0].CustomName.Should().BeNull();
        viewModel.Detach();
    });

    [Fact]
    public void Rows_follow_the_connection_and_remove() => UiThread.Run(() =>
    {
        var office = new PadEntry(Office) { LocalName = "URTM028", CustomName = "Office" };
        var (viewModel, pads) = NewViewModel(() => null, UiThread.Urtm028, office);

        pads.OnConnectionChanged(Office);
        viewModel.Rows.Select(r => (r.Name, r.IsConnected)).Should().Equal(
            ("UREVO SpaceWalk E3S", false), ("Office", true));

        viewModel.Rows[1].RemoveCommand.Execute(null);
        viewModel.Rows.Should().ContainSingle().Which.Address.Should().Be(UiThread.Urtm028.Address);
        pads.Connected.Should().BeFalse();

        viewModel.Rows[0].RemoveCommand.Execute(null);
        viewModel.NoPads.Should().BeTrue();
        viewModel.Detach();
    });

    [Fact]
    public void Undo_brings_a_removed_pad_back_with_its_name_and_place() => UiThread.Run(() =>
    {
        var office = new PadEntry(Office) { LocalName = "URTM028", CustomName = "Office", Firmware = "V2" };
        var (viewModel, pads) = NewViewModel(() => null, UiThread.Urtm028, office);
        pads.OnConnectionChanged(UiThread.Urtm028.Address);

        viewModel.Rows[0].RemoveCommand.Execute(null);
        viewModel.CanUndoRemove.Should().BeTrue();
        pads.Pads.Should().Equal(office);
        pads.Connected.Should().BeFalse();

        viewModel.UndoRemoveCommand.Execute(null);
        viewModel.CanUndoRemove.Should().BeFalse();
        pads.Pads.Should().Equal(UiThread.Urtm028, office);
        viewModel.Rows.Select(r => r.Name).Should().Equal("UREVO SpaceWalk E3S", "Office");

        viewModel.Rows[1].RemoveCommand.Execute(null);
        viewModel.Detach();
        viewModel.CanUndoRemove.Should().BeFalse("hiding Settings ends the chance to undo");
        viewModel.UndoRemoveCommand.Execute(null);
        pads.Pads.Should().Equal(UiThread.Urtm028);
    });

    [Fact]
    public void Add_pad_that_cannot_be_saved_shows_an_error_until_the_next_try() => UiThread.Run(() =>
    {
        var settings = new AppSettings { Pads = [UiThread.Urtm028], Units = new() };
        var fail = true;
        var pads = new PadService(settings, () => !fail);
        var tracker = new TrackerService(settings,
            new Data.WalkRepository(Path.Combine(UiThread.DataFolder, $"tracker-{Guid.NewGuid():N}.db")),
            new SystemClock(), pads);
        var viewModel = new SettingsViewModel(tracker, () => new PadAdvertisement(Office, "URTM028", [], -60));
        viewModel.Attach();

        viewModel.AddPadCommand.Execute(null);
        viewModel.HasAddError.Should().BeTrue();
        viewModel.Rows.Should().ContainSingle();

        fail = false;
        viewModel.AddPadCommand.Execute(null);
        viewModel.HasAddError.Should().BeFalse();
        viewModel.Rows.Should().HaveCount(2);
        viewModel.Detach();
    });

    [Fact]
    public void Load_keeps_the_first_entry_of_a_pad_listed_twice() => UiThread.Run(() =>
    {
        var office = UiThread.Urtm028 with { CustomName = "Office" };
        SettingsStore.Save(new AppSettings { Pads = [office, UiThread.Urtm028 with { CustomName = "Home" }] });

        var settings = SettingsStore.Load();

        settings.Pads.Should().Equal(office);
        var viewModel = new SettingsViewModel(UiThread.NewTracker(settings.Pads), () => null);
        viewModel.Attach();
        viewModel.Rows.Should().ContainSingle().Which.Name.Should().Be("Office");
        viewModel.Detach();
        File.Delete(SettingsStore.SettingsPath);
    });

    [Fact]
    public void Load_moves_an_invalid_settings_file_aside() => UiThread.Run(() =>
    {
        File.Delete(SettingsStore.BadSettingsPath);
        Directory.CreateDirectory(SettingsStore.DataFolder);
        File.WriteAllText(SettingsStore.SettingsPath, "{ \"DailyStepGoal\": 12000, ");

        var settings = SettingsStore.Load();

        settings.DailyStepGoal.Should().Be(new AppSettings().DailyStepGoal);
        File.Exists(SettingsStore.SettingsPath).Should().BeFalse();
        File.ReadAllText(SettingsStore.BadSettingsPath).Should().StartWith("{ \"DailyStepGoal\": 12000");

        SettingsStore.Save(new AppSettings { Pads = [UiThread.Urtm028 with { CustomName = "Office" }] });
        SettingsStore.Load().Pads.Should().Equal(UiThread.Urtm028 with { CustomName = "Office" });
        File.Delete(SettingsStore.SettingsPath);
    });
}
