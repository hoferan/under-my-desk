using FluentAssertions;
using UnderMyDesk.App.Settings;
using UnderMyDesk.Core.Pads;
using UnderMyDesk.Core.Sessions;
using UnderMyDesk.Core.Stats;
using UnderMyDesk.Core.Units;

namespace UnderMyDesk.App.SmokeTests;

public class TrackerServiceTests
{
    const ulong Home = 0x545000274406;
    const ulong Office = 0x112233445566;

    sealed class TestClock(DateTimeOffset now) : IClock
    {
        public DateTimeOffset Now { get; set; } = now;
    }

    // Local time, as SystemClock gives it.
    static DateTimeOffset Local(int hour, int minute = 0, int second = 0) =>
        new(new DateTime(2026, 12, 3, hour, minute, second));

    static PadFrame Running(int elapsedSec, int steps) =>
        new(PadStatus.Running, 3.0, elapsedSec, steps * 0.6, steps / 25.0, steps);

    [Fact]
    public void GoalReached_is_raised_once_when_the_steps_cross_the_goal() => UiThread.Run(() =>
    {
        var clock = new TestClock(Local(10));
        var tracker = UiThread.NewTracker([UiThread.Urtm028], clock);
        tracker.SetDailyGoal(1000);
        var reached = new List<DayTotals>();
        tracker.GoalReached += reached.Add;

        tracker.Pads.OnConnectionChanged(Home);
        tracker.Pads.OnFrame(Home, Running(600, 900));
        reached.Should().BeEmpty();
        clock.Now += TimeSpan.FromSeconds(60);
        tracker.Pads.OnFrame(Home, Running(660, 1000));
        clock.Now += TimeSpan.FromSeconds(60);
        tracker.Pads.OnFrame(Home, Running(720, 1100));

        reached.Should().ContainSingle().Which.Steps.Should().Be(1000);
        tracker.IsRunning.Should().BeTrue();
        tracker.CurrentWalkPad.Should().Be(UiThread.Urtm028);

        tracker.SetDailyGoal(1050);
        reached.Should().ContainSingle("changing the goal does not announce it again");
        tracker.ClaimGoalToast().Should().BeTrue();
        tracker.ClaimGoalToast().Should().BeFalse("the toast shows once a day");
    });

    // The pad's console shows km, but the app read miles: 1 km read as 1.609 km. The user corrects it mid-walk.
    [Fact]
    public void Changing_the_console_unit_mid_walk_corrects_the_pads_walks_without_splitting_the_open_one() =>
        UiThread.Run(() =>
    {
        var clock = new TestClock(Local(10));
        var office = new PadEntry(Office) { ConsoleUnit = DistanceUnit.Mile };
        var tracker = UiThread.NewTracker([UiThread.Urtm028 with { ConsoleUnit = DistanceUnit.Mile }, office], clock);
        var earlier = tracker.Repository.Insert(new Walk(0, Local(9), Local(9, 30), 1800, 1609.344, 3200, 95, PadAddress: Home));
        var atOffice = tracker.Repository.Insert(new Walk(0, Local(8), Local(8, 30), 1800, 1609.344, 3000, 90, PadAddress: Office));
        tracker.ReloadToday();
        tracker.Pads.OnConnectionChanged(Home);
        tracker.Pads.OnFrame(Home, new PadFrame(PadStatus.Running, 4.02336, 600, 3218.688, 40, 1000));
        clock.Now += TimeSpan.FromSeconds(1);

        tracker.Pads.SetConsoleUnit(Home, DistanceUnit.Kilometre);
        tracker.Pads.OnFrame(Home, new PadFrame(PadStatus.Running, 2.5, 601, 2001, 40.1, 1002));

        tracker.CurrentWalk!.DistanceM.Should().BeApproximately(2001, 0.001);
        tracker.CurrentWalk.ElapsedSec.Should().Be(601);
        tracker.TodayWalks.Should().HaveCount(3, "the open walk goes on");
        var saved = tracker.Repository.GetWalks(Local(7), Local(11)).ToDictionary(w => w.Id);
        saved[earlier].DistanceM.Should().BeApproximately(1000, 0.001);
        saved[atOffice].DistanceM.Should().Be(1609.344, "another pad keeps its own unit");
        tracker.Today.DistanceM.Should().BeApproximately(1000 + 1609.344 + 2001, 0.01);

        tracker.Pads.SetConsoleUnit(Home, DistanceUnit.Mile);
        tracker.Repository.GetWalks(Local(9), Local(9, 1)).Single().DistanceM.Should()
            .BeApproximately(1609.344, 0.001, "switching back undoes it");
        tracker.CurrentWalk!.DistanceM.Should().BeApproximately(2001 * 1.609344, 0.001);
    });

    [Fact]
    public void Midnight_moves_today_to_the_new_day() => UiThread.Run(() =>
    {
        var clock = new TestClock(Local(23, 59, 50));
        var tracker = UiThread.NewTracker([UiThread.Urtm028], clock);
        tracker.Repository.Insert(new Walk(0, Local(9), Local(9, 30), 1800, 2400, 3200, 95, PadAddress: Home));
        tracker.ReloadToday();
        tracker.Day.Should().Be(new DateOnly(2026, 12, 3));
        tracker.Today.Steps.Should().Be(3200);
        var days = new List<DateOnly>();
        tracker.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(tracker.Day))
                days.Add(tracker.Day);
        };

        clock.Now = Local(23, 59, 50).AddSeconds(20);
        tracker.OnTick();

        days.Should().Equal(new DateOnly(2026, 12, 4));
        tracker.Today.Steps.Should().Be(0);
        tracker.TodayWalks.Should().BeEmpty();
        tracker.ClaimGoalToast().Should().BeTrue();
        tracker.Settings.GoalToastShownOn.Should().Be(new DateOnly(2026, 12, 4));
    });

    [Fact]
    public void Another_pad_ends_the_open_walk_and_starts_from_its_own_last_walk() => UiThread.Run(() =>
    {
        var office = new PadEntry(Office) { LocalName = "URTM028", CustomName = "Office" };
        var clock = new TestClock(Local(10));
        var tracker = UiThread.NewTracker([UiThread.Urtm028, office], clock);
        // The office pad's last walk ended by timeout, so its counters are where the next walk there starts.
        tracker.Repository.Insert(new Walk(0, Local(8), Local(8, 10), 500, 480, 800, 32,
            Local(8, 10), EndReason: WalkEndReason.Timeout, PadAddress: Office));
        var saved = new List<Walk>();
        tracker.WalkSaved += saved.Add;

        tracker.Pads.OnConnectionChanged(Home);
        tracker.Pads.OnFrame(Home, Running(100, 150));
        clock.Now += TimeSpan.FromSeconds(10);
        tracker.Pads.OnFrame(Home, Running(110, 165));
        tracker.CurrentWalk!.Steps.Should().Be(165, "the home pad has no walk of its own to start from");
        var homeActive = clock.Now;

        tracker.Pads.OnConnectionChanged(null);
        clock.Now += TimeSpan.FromMinutes(2);
        tracker.Pads.OnConnectionChanged(Office);

        var homeWalk = saved.Should().ContainSingle().Subject;
        homeWalk.PadAddress.Should().Be(Home);
        homeWalk.EndedAt.Should().Be(homeActive);
        homeWalk.EndReason.Should().Be(WalkEndReason.Timeout);
        tracker.CurrentWalk.Should().BeNull();

        tracker.Pads.OnFrame(Office, Running(520, 830));
        tracker.CurrentWalk!.Steps.Should().Be(30);
        tracker.CurrentWalkPad.Should().Be(office);
        var walks = tracker.Repository.GetWalks(Local(0), Local(23));
        walks.Select(w => (w.PadAddress, w.Steps, w.EndedAt is null)).Should().Equal(
            (Office, 800, false), (Home, 165, false), (Office, 30, true));
    });

    [Fact]
    public void Open_walk_without_a_pad_is_taken_over_by_the_first_pad() => UiThread.Run(() =>
    {
        var clock = new TestClock(Local(10));
        var settings = new AppSettings { Pads = [UiThread.Urtm028] };
        var first = UiThread.NewTracker(settings.Pads, clock);
        first.Repository.Insert(new Walk(0, Local(9, 58), null, 120, 100, 180, 7, Local(9, 59, 50)));
        var tracker = new Services.TrackerService(settings, first.Repository, clock,
            new Services.PadService(settings, () => true));
        tracker.CurrentWalk.Should().NotBeNull();

        tracker.Pads.OnConnectionChanged(Home);
        tracker.Pads.OnFrame(Home, Running(130, 195));

        tracker.CurrentWalk!.Steps.Should().Be(195);
        clock.Now += TimeSpan.FromSeconds(30);
        tracker.OnTick();
        var walk = tracker.Repository.GetOpenWalk()!;
        walk.Steps.Should().Be(195);
        walk.PadAddress.Should().Be(Home);
    });

    static PadEntry OfficePad { get; } = new(Office) { LocalName = "URTM028", CustomName = "Office" };

    // The office pad's last walk ended by timeout, so its counters are where the next walk there starts.
    static void AddOfficeTimeoutWalk(Services.TrackerService tracker) =>
        tracker.Repository.Insert(new Walk(0, Local(8), Local(8, 10), 500, 480, 800, 32,
            Local(8, 10), EndReason: WalkEndReason.Timeout, PadAddress: Office));

    [Fact]
    public void Frames_of_the_next_pad_before_its_connection_switch_the_tracker_the_same_way() => UiThread.Run(() =>
    {
        var clock = new TestClock(Local(10));
        var tracker = UiThread.NewTracker([UiThread.Urtm028, OfficePad], clock);
        AddOfficeTimeoutWalk(tracker);
        var saved = new List<Walk>();
        tracker.WalkSaved += saved.Add;
        tracker.Pads.OnConnectionChanged(Home);
        tracker.Pads.OnFrame(Home, Running(100, 150));
        clock.Now += TimeSpan.FromSeconds(10);
        tracker.Pads.OnFrame(Home, Running(110, 165));
        var homeActive = clock.Now;
        tracker.Pads.OnConnectionChanged(null);
        clock.Now += TimeSpan.FromMinutes(2);

        tracker.Pads.OnFrame(Office, Running(520, 830));

        var homeWalk = saved.Should().ContainSingle().Subject;
        (homeWalk.PadAddress, homeWalk.EndedAt, homeWalk.EndReason).Should().Be((Home, homeActive, WalkEndReason.Timeout));
        tracker.CurrentWalk!.Steps.Should().Be(30);
        tracker.CurrentWalkPad.Should().Be(OfficePad);

        tracker.Pads.OnConnectionChanged(Office);

        saved.Should().ContainSingle("the connection that follows changes nothing");
        tracker.CurrentWalk!.Steps.Should().Be(30);
        tracker.Connected.Should().BeTrue();
        tracker.Repository.GetWalks(Local(0), Local(23)).Select(w => (w.PadAddress, w.Steps, w.EndedAt is null))
            .Should().Equal((Office, 800, false), (Home, 165, false), (Office, 30, true));
    });

    [Fact]
    public void Stale_open_walk_of_one_pad_ends_at_its_last_activity_when_another_pad_connects() => UiThread.Run(() =>
    {
        var clock = new TestClock(Local(10));
        var first = UiThread.NewTracker([UiThread.Urtm028, OfficePad], clock);
        var lastActive = Local(9, 30);
        var id = first.Repository.Insert(new Walk(0, Local(9), null, 1700, 2000, 2700, 90, lastActive, PadAddress: Home));
        var settings = new AppSettings { Pads = [UiThread.Urtm028, OfficePad], Units = new() };
        var tracker = new Services.TrackerService(settings, first.Repository, clock,
            new Services.PadService(settings, () => true));
        tracker.CurrentWalk.Should().BeNull("the walk paused longer than the limit while the app was closed");

        tracker.Pads.OnConnectionChanged(Office);

        var walk = tracker.Repository.GetWalks(Local(0), Local(23)).Should().ContainSingle().Subject;
        (walk.Id, walk.PadAddress, walk.EndedAt, walk.EndReason).Should().Be((id, Home, lastActive, WalkEndReason.Timeout));
        tracker.Pads.OnFrame(Office, Running(30, 40));
        tracker.CurrentWalk!.Steps.Should().Be(40, "the office pad has no walk of its own to start from");
        tracker.CurrentWalkPad.Should().Be(OfficePad);
    });

    [Fact]
    public void Back_on_the_first_pad_the_walk_starts_from_that_pads_own_timeout() => UiThread.Run(() =>
    {
        var clock = new TestClock(Local(10));
        var tracker = UiThread.NewTracker([UiThread.Urtm028, OfficePad], clock);
        tracker.Pads.OnConnectionChanged(Home);
        tracker.Pads.OnFrame(Home, Running(100, 150));
        clock.Now += TimeSpan.FromSeconds(10);
        tracker.Pads.OnFrame(Home, Running(110, 165));
        tracker.Pads.OnConnectionChanged(null);

        clock.Now += TimeSpan.FromMinutes(1);
        tracker.Pads.OnConnectionChanged(Office);
        tracker.Pads.OnFrame(Office, Running(50, 60));
        clock.Now += TimeSpan.FromSeconds(10);
        tracker.Pads.OnFrame(Office, Running(60, 75));
        tracker.CurrentWalk!.Steps.Should().Be(75);
        tracker.Pads.OnConnectionChanged(null);

        clock.Now += TimeSpan.FromMinutes(1);
        tracker.Pads.OnConnectionChanged(Home);
        tracker.Pads.OnFrame(Home, Running(120, 180));

        tracker.CurrentWalk!.Steps.Should().Be(15, "the home pad kept its counters from its own last walk");
        tracker.CurrentWalkPad.Should().Be(UiThread.Urtm028);
        tracker.Repository.GetWalks(Local(0), Local(23))
            .Select(w => (w.PadAddress, w.Steps, w.EndReason))
            .Should().Equal((Home, 165, WalkEndReason.Timeout), (Office, 75, WalkEndReason.Timeout),
                (Home, 15, (WalkEndReason?)null));
    });

    [Fact]
    public void Removing_the_connected_pad_keeps_the_walk_open_until_it_times_out() => UiThread.Run(() =>
    {
        var clock = new TestClock(Local(10));
        var tracker = UiThread.NewTracker([UiThread.Urtm028, OfficePad], clock);
        tracker.Pads.OnConnectionChanged(Home);
        tracker.Pads.OnFrame(Home, Running(100, 150));
        var lastActive = clock.Now;

        tracker.Pads.RemovePad(Home);

        tracker.Connected.Should().BeFalse();
        tracker.Live.Should().BeNull();
        tracker.CurrentWalk.Should().NotBeNull();
        tracker.CurrentWalkPad.Should().BeNull("the walk's pad is gone from the list");

        clock.Now += SessionTracker.PauseEndsWalkAfter;
        tracker.OnTick();

        tracker.CurrentWalk.Should().BeNull();
        var walk = tracker.Repository.GetWalks(Local(0), Local(23)).Should().ContainSingle().Subject;
        (walk.PadAddress, walk.Steps, walk.EndedAt, walk.EndReason)
            .Should().Be((Home, 150, lastActive, WalkEndReason.Timeout));
    });

    [Fact]
    public void Frames_that_stop_clear_the_live_data_but_the_walk_ends_by_the_pause_rule() => UiThread.Run(() =>
    {
        var clock = new TestClock(Local(10));
        var tracker = UiThread.NewTracker([UiThread.Urtm028], clock);
        tracker.Pads.OnConnectionChanged(Home);
        tracker.Pads.OnFrame(Home, Running(600, 900));
        tracker.IsRunning.Should().BeTrue();

        clock.Now += FrameWatch.StaleAfter - TimeSpan.FromSeconds(1);
        tracker.OnTick();
        tracker.Live.Should().NotBeNull();

        clock.Now += TimeSpan.FromSeconds(1);
        tracker.OnTick();
        tracker.Live.Should().BeNull();
        tracker.IsRunning.Should().BeFalse();
        tracker.Connected.Should().BeFalse();
        tracker.Pads.Connected.Should().BeTrue("Windows still reports the link");
        tracker.CurrentWalk.Should().NotBeNull();
        tracker.ConnectionStatus.State.Should().Be(PadState.ConnectionLost);

        clock.Now += TimeSpan.FromSeconds(1);
        tracker.Pads.OnFrame(Home, Running(606, 910));
        tracker.Connected.Should().BeTrue();
        tracker.IsRunning.Should().BeTrue();
        var lastFrame = clock.Now;

        clock.Now = lastFrame + SessionTracker.PauseEndsWalkAfter - TimeSpan.FromSeconds(1);
        tracker.OnTick();
        tracker.CurrentWalk.Should().NotBeNull("a stale link alone doesn't end the walk");
        clock.Now = lastFrame + SessionTracker.PauseEndsWalkAfter;
        tracker.OnTick();
        tracker.CurrentWalk.Should().BeNull();
    });

    [Fact]
    public void A_quiet_pad_without_a_walk_stays_connected() => UiThread.Run(() =>
    {
        var clock = new TestClock(Local(10));
        var tracker = UiThread.NewTracker([UiThread.Urtm028], clock);
        tracker.Pads.OnConnectionChanged(Home);

        // The URTM028 often sends nothing while its belt is stopped, right after connecting or after a walk.
        clock.Now += FrameWatch.StaleAfter + TimeSpan.FromSeconds(30);
        tracker.OnTick();

        tracker.Connected.Should().BeTrue();
        tracker.ConnectionStatus.State.Should().Be(PadState.Connected);

        tracker.Pads.OnFrame(Home, new PadFrame(PadStatus.Idle, 0, 0, 0, 0, 0));
        clock.Now += FrameWatch.StaleAfter + TimeSpan.FromSeconds(30);
        tracker.OnTick();

        tracker.Connected.Should().BeTrue();
        tracker.ConnectionStatus.State.Should().Be(PadState.Connected);
    });

    [Fact]
    public void Suspend_saves_the_open_walk_as_it_is_now() => UiThread.Run(() =>
    {
        var clock = new TestClock(Local(10));
        var tracker = UiThread.NewTracker([UiThread.Urtm028], clock);
        tracker.Pads.OnConnectionChanged(Home);
        tracker.Pads.OnFrame(Home, Running(600, 900));
        clock.Now += TimeSpan.FromSeconds(2);
        tracker.Pads.OnFrame(Home, Running(602, 905));
        clock.Now += TimeSpan.FromSeconds(2);
        tracker.Pads.OnFrame(Home, Running(604, 910));
        tracker.Repository.GetOpenWalk()!.Steps.Should().Be(905, "updates are written every 10 s");

        tracker.OnSuspend();

        tracker.Repository.GetOpenWalk()!.Steps.Should().Be(910);
        tracker.CurrentWalk.Should().NotBeNull("sleep doesn't end the walk");
    });

    [Fact]
    public void A_belt_blip_is_not_kept() => UiThread.Run(() =>
    {
        var clock = new TestClock(Local(10));
        var tracker = UiThread.NewTracker([UiThread.Urtm028], clock);
        var saved = new List<Walk>();
        tracker.WalkSaved += saved.Add;
        tracker.Pads.OnConnectionChanged(Home);
        tracker.Pads.OnFrame(Home, Running(5, 0));
        tracker.Repository.GetOpenWalk().Should().NotBeNull("a new walk is written at once");
        tracker.TodayWalks.Should().ContainSingle("the open walk shows while it runs");

        clock.Now += TimeSpan.FromSeconds(30);
        tracker.Pads.OnFrame(Home, new PadFrame(PadStatus.Stopped, 0, 35, 0, 0, 0));

        tracker.CurrentWalk.Should().BeNull();
        tracker.Repository.GetWalks(Local(0), Local(23)).Should().BeEmpty();
        tracker.TodayWalks.Should().BeEmpty();
        tracker.Today.WalkCount.Should().Be(0);
        saved.Should().BeEmpty("no toast for a walk that isn't kept");
    });

    [Fact]
    public void A_belt_blip_that_times_out_is_deleted_and_a_real_walk_is_kept() => UiThread.Run(() =>
    {
        var clock = new TestClock(Local(10));
        var tracker = UiThread.NewTracker([UiThread.Urtm028], clock);
        var saved = new List<Walk>();
        tracker.WalkSaved += saved.Add;
        tracker.Pads.OnConnectionChanged(Home);
        tracker.Pads.OnFrame(Home, Running(10, 0));
        clock.Now += TimeSpan.FromSeconds(20);
        tracker.Pads.OnFrame(Home, Running(30, 0));
        tracker.Repository.GetOpenWalk()!.ElapsedSec.Should().Be(30, "the periodic save wrote it");

        clock.Now += SessionTracker.PauseEndsWalkAfter;
        tracker.OnTick();
        tracker.Repository.GetWalks(Local(0), Local(23)).Should().BeEmpty();
        saved.Should().BeEmpty();

        clock.Now += TimeSpan.FromSeconds(5);
        tracker.Pads.OnFrame(Home, Running(40, 12));
        clock.Now += TimeSpan.FromSeconds(5);
        tracker.Pads.OnFrame(Home, new PadFrame(PadStatus.Stopped, 0, 45, 12 * 0.6, 12 / 25.0, 12));
        saved.Should().ContainSingle().Which.Steps.Should().Be(12, "steps make it a walk, however short");
        tracker.Repository.GetWalks(Local(0), Local(23)).Should().ContainSingle();
    });
}
