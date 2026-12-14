using System.Windows;
using System.Windows.Media;
using FluentAssertions;
using UnderMyDesk.App.Controls;

namespace UnderMyDesk.App.SmokeTests;

public class SlatRingTests
{
    static readonly Brush Fill = Brushes.Green, Track = Brushes.Gray, Goal = Brushes.Orange, GoalAlt = Brushes.Moccasin;

    static SlatRing Ring(int laps, double value, double goalSweep = 0) => new()
    {
        Laps = laps, Value = value, GoalSweep = goalSweep,
        FillBrush = Fill, TrackBrush = Track, GoalBrush = Goal, GoalAltBrush = GoalAlt,
    };

    static IEnumerable<Brush?> Slats(SlatRing ring) => Enumerable.Range(0, ring.SlatCount).Select(ring.SlatBrush);

    [Fact]
    public void Below_the_goal_the_ring_draws_as_before() => UiThread.Run(() =>
    {
        Slats(Ring(0, 0.6)).Should().Equal(Enumerable.Repeat(Fill, 60).Concat(Enumerable.Repeat(Track, 40)));
        Slats(Ring(0, 1, goalSweep: 1)).Should().AllSatisfy(b => b.Should().BeSameAs(Goal));
    });

    [Fact]
    public void Past_the_goal_new_slats_take_the_other_gold() => UiThread.Run(() =>
    {
        Slats(Ring(1, 0.5)).Should().Equal(Enumerable.Repeat(GoalAlt, 50).Concat(Enumerable.Repeat(Goal, 50)));
        Slats(Ring(2, 0.5)).Should().Equal(Enumerable.Repeat(Goal, 50).Concat(Enumerable.Repeat(GoalAlt, 50)));
    });

    [Fact]
    public void A_full_lap_leaves_the_whole_ring_in_the_new_gold() => UiThread.Run(() =>
    {
        Slats(Ring(1, 0)).Should().AllSatisfy(b => b.Should().BeSameAs(Goal));
        Slats(Ring(2, 0)).Should().AllSatisfy(b => b.Should().BeSameAs(GoalAlt));
    });

    [Fact]
    public void Less_than_a_slat_past_the_goal_changes_nothing_yet() => UiThread.Run(() =>
        Slats(Ring(1, 0.0001)).Should().AllSatisfy(b => b.Should().BeSameAs(Goal)));

    [Theory]
    [InlineData("Light", "#FFE0AC3C")]
    [InlineData("Dark", "#FFFFE6B0")]
    public void Both_themes_have_the_second_gold(string theme, string color) => UiThread.Run(() =>
    {
        UiThread.UseTheme(theme);
        ((SolidColorBrush)Application.Current.FindResource("GoalAlt")).Color.ToString().Should().Be(color);
    });
}
