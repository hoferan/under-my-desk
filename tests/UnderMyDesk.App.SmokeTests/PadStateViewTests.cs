using System.Windows;
using System.Windows.Controls;
using FluentAssertions;
using UnderMyDesk.App.Services;
using UnderMyDesk.App.ViewModels;
using UnderMyDesk.App.Views;
using UnderMyDesk.Core.Pads;
using UnderMyDesk.Core.Sessions;
using UnderMyDesk.Core.Stats;

namespace UnderMyDesk.App.SmokeTests;

/// <summary>Each pad state on Today, in the tray and on the taskbar, in both themes.</summary>
public class PadStateViewTests
{
    const ulong Home = 0x545000274406;
    const string Pad = "UREVO SpaceWalk E3S";

    sealed class TestClock(DateTimeOffset now) : IClock
    {
        public DateTimeOffset Now { get; set; } = now;
    }

    public static TheoryData<string, string> States()
    {
        var data = new TheoryData<string, string>();
        foreach (var theme in new[] { "Light", "Dark" })
        foreach (var state in new[] { "NoPad", "BluetoothUnavailable", "BluetoothOff", "Looking", "Connected", "Unsupported" })
            data.Add(theme, state);
        return data;
    }

    [Theory]
    [MemberData(nameof(States))]
    public void Today_shows_the_pad_state_while_not_walking(string theme, string state) => UiThread.Run(() =>
    {
        UiThread.UseTheme(theme);
        var tracker = UiThread.NewTracker(state == "NoPad" ? [] : [UiThread.Urtm028]);
        switch (state)
        {
            case "BluetoothUnavailable":
                tracker.Pads.OnBluetoothChanged(BluetoothState.Unavailable);
                break;
            case "BluetoothOff":
                tracker.Pads.OnBluetoothChanged(BluetoothState.Off);
                break;
            case "Connected":
                tracker.Pads.OnConnectionChanged(Home);
                break;
            case "Unsupported":
                tracker.Pads.OnUnsupported(Home);
                break;
        }
        var view = new TodayView(tracker);
        var model = (TodayViewModel)view.DataContext;
        model.Attach();
        UiThread.Layout(view);

        var (text, action, tooltip) = state switch
        {
            "NoPad" => ("No pad yet.", "Add pad", "No pad yet"),
            "BluetoothUnavailable" => ("This PC has no Bluetooth LE.", "", "No Bluetooth LE"),
            "BluetoothOff" => ("Bluetooth is off.", "Open Bluetooth settings", "Bluetooth is off"),
            "Looking" => ($"Looking for {Pad}. Is the pad on? If its phone app is open, close it.", "",
                $"Looking for {Pad}"),
            "Connected" => ($"{Pad} is connected. Start the belt to begin a walk.", "", $"{Pad} is connected"),
            _ => ($"{Pad} isn't supported yet.", "How to add a pad", $"{Pad} isn't supported yet"),
        };
        tracker.ConnectionStatus.State.ToString().Should().Be(state);
        view.StatusLine.Text.Should().Be(text);
        view.IdleStatus.Visibility.Should().Be(Visibility.Visible);
        view.StatusActionButton.Visibility.Should().Be(action.Length > 0 ? Visibility.Visible : Visibility.Collapsed);
        if (action.Length > 0)
            view.StatusActionButton.Content.Should().Be(action);
        view.WalkStatus.Visibility.Should().Be(Visibility.Collapsed);
        TrayIcon.ToolTip(tracker).Should().Be($"0 steps today\n{tooltip}");
        model.Detach();
    });

    [Theory]
    [MemberData(nameof(XamlSmokeTests.Themes), MemberType = typeof(XamlSmokeTests))]
    public void Open_walk_without_its_pad_reads_connection_lost(string theme) => UiThread.Run(() =>
    {
        UiThread.UseTheme(theme);
        var clock = new TestClock(new DateTimeOffset(DateTime.Today.AddHours(10).AddMinutes(30)));
        var tracker = UiThread.NewTracker([UiThread.Urtm028], clock);
        tracker.Pads.OnConnectionChanged(Home);
        tracker.Pads.OnFrame(Home, new PadFrame(PadStatus.Running, 3.0, 600, 500, 20, 800));
        var view = new TodayView(tracker);
        var model = (TodayViewModel)view.DataContext;
        model.Attach();
        UiThread.Layout(view);
        model.PillText.Should().Be("Walking now");
        model.SinceText.Should().Be("since 10:20");
        model.Speed.Should().Be("3.0");
        model.Walks.Rows.Single().Range.Should().Be("10:20, walking");
        view.WalkStatus.Visibility.Should().Be(Visibility.Collapsed);

        clock.Now += TimeSpan.FromSeconds(2);
        tracker.Pads.OnConnectionChanged(null);
        UiThread.Layout(view);

        tracker.ConnectionStatus.State.Should().Be(PadState.ConnectionLost);
        model.PillText.Should().Be("Connection lost");
        model.IsConnectionLost.Should().BeTrue();
        view.WalkStatus.Visibility.Should().Be(Visibility.Visible);
        model.StatusText.Should().Be($"The walk ends at 10:40 unless {Pad} comes back.");
        model.SinceText.Should().Be("since 10:30", "it says when the pad was last heard from");
        (model.Speed, model.SpeedUnit).Should().Be(("–", "km/h"), "the dash holds the place of the speed");
        model.Walks.Rows.Single().Range.Should().Be("10:20, connection lost");
        view.Pill.Background.Should().BeSameAs(Application.Current.FindResource("Chip"));
        view.IdleStatus.Visibility.Should().Be(Visibility.Collapsed);
        TrayIcon.ToolTip(tracker).Should().Be("800 steps today\nConnection lost");
        var window = new MainWindow(tracker, Updater.NotInstalled);
        window.TaskbarItemInfo.Description.Should().Be("800 of 10,000 steps · Connection lost");
        model.Detach();
    });

    [Fact]
    public void While_the_connection_is_lost_the_strip_ends_the_walk_at_its_last_step() => UiThread.Run(() =>
    {
        UiThread.UseTheme("Light");
        var clock = new TestClock(new DateTimeOffset(DateTime.Today.AddHours(10).AddMinutes(20)));
        var tracker = UiThread.NewTracker([UiThread.Urtm028], clock);
        tracker.Pads.OnConnectionChanged(Home);
        for (var sec = 1; sec <= 120; sec++)
        {
            clock.Now += TimeSpan.FromSeconds(1);
            tracker.Pads.OnFrame(Home, new PadFrame(PadStatus.Running, 3.0, sec, sec * 0.8, sec * 0.03, sec * 2));
        }
        var view = new TodayView(tracker);
        var model = (TodayViewModel)view.DataContext;
        model.Attach();
        UiThread.Layout(view);
        view.LiveRow.Visibility.Should().Be(Visibility.Visible);
        view.Strip.Visibility.Should().Be(Visibility.Visible);
        var lastStep = 10 + 22 / 60.0;
        model.Timeline!.Bars.Should().ContainSingle().Which.To.Should().BeApproximately(lastStep, 1e-6);

        clock.Now += TimeSpan.FromMinutes(3);
        tracker.Pads.OnConnectionChanged(null);
        UiThread.Layout(view);

        model.IsConnectionLost.Should().BeTrue();
        var bar = model.Timeline!.Bars.Should().ContainSingle().Subject;
        bar.Open.Should().BeTrue();
        bar.To.Should().BeApproximately(lastStep, 1e-6);
        model.Timeline.Now.Should().BeApproximately(10 + 25 / 60.0, 1e-6);
        // The strip ends with the goal time, as the line below it estimates it.
        model.TimelineName.Should().Be("Walks today: 10:20, connection lost. Goal at about 11:45");
        view.SpeedText.Foreground.Should().BeSameAs(Application.Current.FindResource("Text2"));
        model.Detach();
    });

    [Fact]
    public void Without_a_walk_today_there_is_no_strip() => UiThread.Run(() =>
    {
        UiThread.UseTheme("Light");
        var tracker = UiThread.NewTracker([UiThread.Urtm028]);
        var view = new TodayView(tracker);
        var model = (TodayViewModel)view.DataContext;
        model.Attach();
        UiThread.Layout(view);

        (model.HasTimeline, model.HasGoalEta).Should().Be((false, false));
        view.LiveRow.Visibility.Should().Be(Visibility.Collapsed);
        model.Detach();
    });

    [Fact]
    public void Between_walks_the_strip_shows_and_the_goal_time_comes_from_the_day() => UiThread.Run(() =>
    {
        UiThread.UseTheme("Light");
        var clock = new TestClock(new DateTimeOffset(DateTime.Today.AddHours(15)));
        var tracker = UiThread.NewTracker([UiThread.Urtm028], clock);
        // 3,000 steps in 30 minutes: 100 a minute, so the 7,000 left take 70 minutes.
        tracker.Repository.Insert(new Walk(0, clock.Now.AddHours(-5), clock.Now.AddHours(-4.5), 1800, 2100, 3000, 120));
        tracker.ReloadToday();
        var view = new TodayView(tracker);
        var model = (TodayViewModel)view.DataContext;
        model.Attach();
        UiThread.Layout(view);

        view.LiveRow.Visibility.Should().Be(Visibility.Visible);
        view.Strip.Visibility.Should().Be(Visibility.Visible);
        view.SpeedText.Parent.Should().BeOfType<TextBlock>().Which.Visibility.Should().Be(Visibility.Collapsed);
        model.Timeline!.Bars.Should().Equal(new TimelineBar(10, 10.5, false));
        (model.Timeline.Start, model.Timeline.End).Should().Be((8, 18));
        model.GoalEta.Should().Be("About 1 h 10 min of walking to your goal");
        view.GoalEtaText.Visibility.Should().Be(Visibility.Visible);

        tracker.SetDailyGoal(3000);
        UiThread.Layout(view);
        model.HasGoalEta.Should().BeFalse("the goal is reached");
        model.Detach();
    });

    [Fact]
    public void Walking_shows_no_status_line_and_says_so_in_the_tooltips() => UiThread.Run(() =>
    {
        UiThread.UseTheme("Light");
        var tracker = UiThread.NewTracker([UiThread.Urtm028]);
        tracker.Pads.OnConnectionChanged(Home);
        tracker.Pads.OnFrame(Home, new PadFrame(PadStatus.Running, 3.0, 60, 50, 2, 90));
        var view = new TodayView(tracker);
        var model = (TodayViewModel)view.DataContext;
        model.Attach();
        UiThread.Layout(view);

        model.StatusText.Should().BeEmpty();
        view.WalkStatus.Visibility.Should().Be(Visibility.Collapsed);
        TrayIcon.ToolTip(tracker).Should().Be($"90 steps today\nWalking on {Pad}");
        model.Detach();
    });
}
