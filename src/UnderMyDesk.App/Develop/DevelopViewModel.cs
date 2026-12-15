using System.Globalization;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Data.Sqlite;
using UnderMyDesk.App.Services;
using UnderMyDesk.App.Settings;
using UnderMyDesk.Core.Text;

namespace UnderMyDesk.App.Develop;

/// <summary>The Develop page: adds walks to try the app without a pad, and removes them again.</summary>
internal sealed partial class DevelopViewModel : ObservableObject
{
    const int DefaultSteps = 3000;
    const int DefaultMinutes = 30;
    // Ten hours at a brisk pace. Keeps a day's total far from the int limit.
    const int MaxSteps = 100_000;
    const int MaxMinutes = 600;
    const int MaxPastDays = 366;

    readonly TrackerService _tracker;
    readonly Random _random;

    [ObservableProperty] string _day;
    [ObservableProperty] string _startTime;
    [ObservableProperty] string _steps = DefaultSteps.ToString(CultureInfo.CurrentCulture);
    [ObservableProperty] string _minutes = DefaultMinutes.ToString(CultureInfo.CurrentCulture);
    [ObservableProperty] string _distanceKm = (DefaultSteps * TestWalks.MetresPerStep / 1000).ToString(CultureInfo.CurrentCulture);
    [ObservableProperty] string _kcal = (DefaultSteps * TestWalks.KcalPerStep).ToString(CultureInfo.CurrentCulture);
    [ObservableProperty] string _pastDays = "14";
    [ObservableProperty] string _message = "";
    [ObservableProperty] bool _messageIsError;
    [ObservableProperty] string _countText = "";

    /// <param name="random">Picks the walks of Fill past days; tests pass a seeded one.</param>
    public DevelopViewModel(TrackerService tracker, Random? random = null)
    {
        _tracker = tracker;
        _random = random ?? Random.Shared;
        _day = "";
        _startTime = "";
        Refresh();
    }

    /// <summary>
    /// Counts the test walks again, since Today and History can delete them, and moves the start to a walk that just
    /// ended. The view calls it each time the page shows, which may be days later in the tray.
    /// </summary>
    public void Refresh()
    {
        var start = Local(_tracker.Now).AddMinutes(-DefaultMinutes);
        Day = start.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        StartTime = start.ToString("HH:mm", CultureInfo.InvariantCulture);
        UpdateCount();
    }

    /// <summary>Where the walks go: the real data folder, which every build on this machine shares.</summary>
    public string DataFolder => SettingsStore.DataFolder;

    [RelayCommand]
    void AddWalk()
    {
        if (!DateOnly.TryParseExact(Day, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day))
        {
            Fail("Enter the day as year-month-day, such as 2026-12-15.");
            return;
        }
        if (!TimeOnly.TryParseExact(StartTime, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var time))
        {
            Fail("Enter the start as hours:minutes, such as 09:30.");
            return;
        }
        if (!TryInt(Steps, 0, MaxSteps, out var steps))
        {
            Fail($"Enter the steps as a whole number from 0 to {Fmt.Steps(MaxSteps)}.");
            return;
        }
        if (!TryInt(Minutes, 1, MaxMinutes, out var minutes))
        {
            Fail($"Enter the minutes as a whole number from 1 to {MaxMinutes}.");
            return;
        }
        if (!TryDouble(DistanceKm, out var km) || !TryDouble(Kcal, out var kcal))
        {
            Fail("Enter the distance and the energy as numbers of 0 or more.");
            return;
        }
        var at = day.ToDateTime(time);
        var start = new DateTimeOffset(at, TimeZoneInfo.Local.GetUtcOffset(at));
        if (start.AddMinutes(minutes) > _tracker.Now)
        {
            Fail("That walk would end in the future. Pick an earlier start or fewer minutes.");
            return;
        }
        if (Write(() => _tracker.Repository.Insert(TestWalks.Create(start, steps, minutes, km * 1000, kcal))))
            Done($"Added a walk of {Fmt.Steps(steps)} steps on {Fmt.LongDay(day, withYear: true)}.");
    }

    [RelayCommand]
    void FillPastDays()
    {
        if (!TryInt(PastDays, 1, MaxPastDays, out var days))
        {
            Fail($"Enter the days as a whole number from 1 to {MaxPastDays}.");
            return;
        }
        var today = DateOnly.FromDateTime(Local(_tracker.Now));
        var walks = TestWalks.ForPastDays(today, days, _tracker.DailyGoal, _random, TimeZoneInfo.Local);
        if (Write(() => _tracker.Repository.InsertAll(walks)))
            Done($"Added {walks.Count} walks over the {days} days before today.");
    }

    [RelayCommand]
    void RemoveTestWalks()
    {
        var removed = 0;
        if (Write(() => removed = TestWalks.Remove(_tracker.Repository)))
            Done(removed == 1 ? "Removed 1 test walk." : $"Removed {removed} test walks.");
    }

    [RelayCommand]
    static void OpenDataFolder() => Shell.OpenDataFolder();

    // Writes, then brings Today and the count up to date. A database error becomes the message.
    bool Write(Action write)
    {
        try
        {
            write();
            return true;
        }
        catch (Exception ex) when (ex is SqliteException or IOException)
        {
            Fail($"Couldn't write to the database: {ex.Message}");
            return false;
        }
        finally
        {
            _tracker.ReloadToday();
            UpdateCount();
        }
    }

    void UpdateCount()
    {
        var count = 0;
        try
        {
            count = TestWalks.All(_tracker.Repository).Count;
        }
        catch (Exception ex) when (ex is SqliteException or IOException)
        {
            CountText = "Couldn't count the test walks.";
            return;
        }
        CountText = count switch
        {
            0 => "No test walks.",
            1 => "1 test walk.",
            _ => $"{count} test walks.",
        };
    }

    void Done(string message)
    {
        Message = message;
        MessageIsError = false;
    }

    void Fail(string message)
    {
        Message = message;
        MessageIsError = true;
    }

    static DateTime Local(DateTimeOffset at) => TimeZoneInfo.ConvertTime(at, TimeZoneInfo.Local).DateTime;

    static bool TryInt(string text, int min, int max, out int value) =>
        int.TryParse(text, NumberStyles.Integer | NumberStyles.AllowThousands, CultureInfo.CurrentCulture, out value)
        && value >= min && value <= max;

    // A point or a comma is the decimal separator in any regional format, so "2.4" never turns into 24.
    static bool TryDouble(string text, out double value) =>
        (double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out value)
            || double.TryParse(text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out value))
        && value >= 0 && double.IsFinite(value);
}
