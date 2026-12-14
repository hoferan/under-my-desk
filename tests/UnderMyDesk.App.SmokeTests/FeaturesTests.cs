using System.IO;
using FluentAssertions;
using UnderMyDesk.App.Services;
using UnderMyDesk.App.Settings;
using UnderMyDesk.Core.Features;
using Velopack;
using Velopack.Locators;
using Velopack.Sources;

namespace UnderMyDesk.App.SmokeTests;

/// <summary>Preview and experimental settings, the Features service and the preview switch of the updater.</summary>
public class FeaturesTests
{
    static readonly FeatureFlag Weekly = new("weekly-summary", "Weekly summary",
        "A card on the Today page with this week's walks.", FeatureStage.Experimental);

    static readonly FeatureFlag Beta = new("beta-thing", "Beta thing", "Not finished.", FeatureStage.InDevelopment);

    static Features NewFeatures(out TrackerService tracker, string version = "1.2.0")
    {
        tracker = UiThread.NewTracker([UiThread.Urtm028]);
        return new Features(tracker, [Weekly, Beta], version);
    }

    [Fact]
    public void A_stable_build_lists_only_experimental_flags() => UiThread.Run(() =>
    {
        NewFeatures(out _).Listed.Should().Equal(Weekly);
        NewFeatures(out _, "1.2.0-next.3").Listed.Should().Equal(Weekly, Beta);
    });

    [Fact]
    public void Turning_all_on_skips_what_is_not_listed() => UiThread.Run(() =>
    {
        var features = NewFeatures(out var tracker);
        var changes = 0;
        features.Changed += (_, _) => changes++;

        features.SetAll(true);

        features.All.Should().BeTrue();
        features.IsOn("weekly-summary").Should().BeTrue();
        features.IsOn("beta-thing").Should().BeFalse();
        features.IsOn("unknown").Should().BeFalse();
        tracker.Settings.ExperimentalAll.Should().BeTrue();
        changes.Should().Be(1);
    });

    [Fact]
    public void One_switch_is_stored_and_keeps_ids_this_build_does_not_know() => UiThread.Run(() =>
    {
        var features = NewFeatures(out var tracker);
        tracker.SetExperimentalOn(["gone"]);
        var changes = 0;
        features.Changed += (_, _) => changes++;

        features.Set("weekly-summary", true);

        tracker.Settings.ExperimentalOn.Should().BeEquivalentTo("gone", "weekly-summary");
        features.IsOn("weekly-summary").Should().BeTrue();
        features.IsSwitchedOn("weekly-summary").Should().BeTrue();
        changes.Should().Be(1);

        features.Set("weekly-summary", false);

        tracker.Settings.ExperimentalOn.Should().Equal("gone");
        features.IsSwitchedOn("weekly-summary").Should().BeFalse();
        changes.Should().Be(2);
    });

    [Fact]
    public void Its_own_switch_stays_when_all_is_on() => UiThread.Run(() =>
    {
        var features = NewFeatures(out _);
        features.SetAll(true);
        features.IsOn("weekly-summary").Should().BeTrue();
        features.IsSwitchedOn("weekly-summary").Should().BeFalse();
    });

    [Fact]
    public void The_feedback_link_opens_the_issue_form_with_the_title_filled_in() =>
        AppInfo.FeedbackUrl(Weekly).Should().Be(
            "https://github.com/hoferan/under-my-desk/issues/new?template=experimental_feedback.yml&title=Feedback%3A%20Weekly%20summary");

    // Updater.NotInstalled is shared, and the settings tests switch its Previews flag on the UI thread. Running here
    // too keeps the two tests from switching it under each other.
    [Fact]
    public void Preview_builds_do_nothing_when_the_app_is_not_installed() => UiThread.Run(() =>
    {
        var updater = Updater.NotInstalled;
        try
        {
            updater.Previews = true;
            updater.Previews.Should().BeTrue();
            updater.State.Should().Be(UpdateState.NotInstalled);
        }
        finally
        {
            updater.Previews = false;
        }
    });

    [Fact]
    public void A_feed_that_cannot_be_built_leaves_the_switch_as_it_was()
    {
        var locator = new TestVelopackLocator("UnderMyDeskTest", "1.0.0", Path.Combine(UiThread.DataFolder, "velopack"), null);
        UpdateManager Build(bool previews) => new(new GithubSource(AppInfo.RepoUrl, null, previews), null, locator);
        var updater = Updater.WithManagerForTests(Build(false), _ => throw new InvalidOperationException("no feed"));

        var act = () => updater.Previews = true;

        act.Should().NotThrow();
        updater.Previews.Should().BeFalse();
    }

    static AppSettings LoadFile(string json)
    {
        Directory.CreateDirectory(SettingsStore.DataFolder);
        File.WriteAllText(SettingsStore.SettingsPath, json);
        try
        {
            return SettingsStore.Load();
        }
        finally
        {
            File.Delete(SettingsStore.SettingsPath);
        }
    }

    [Fact]
    public void Settings_from_1_1_0_load_with_the_new_options_off()
    {
        var settings = LoadFile("""{ "DailyStepGoal": 8000, "NotesSeenVersion": "1.1.0" }""");

        settings.DailyStepGoal.Should().Be(8000);
        settings.PreviewBuilds.Should().BeFalse();
        settings.ExperimentalAll.Should().BeFalse();
        settings.ExperimentalOn.Should().BeEmpty();
    }

    [Fact]
    public void A_null_list_of_experimental_features_counts_as_empty() => UiThread.Run(() =>
    {
        var settings = LoadFile("""{ "ExperimentalOn": null }""");
        settings.ExperimentalOn.Should().BeEmpty();

        // Also when a tracker is handed settings that were never loaded.
        var tracker = UiThread.NewTracker([UiThread.Urtm028]);
        tracker.Settings.ExperimentalOn = null!;
        var features = new Features(tracker, [Weekly], "1.2.0");
        features.IsOn("weekly-summary").Should().BeFalse();
        features.Set("weekly-summary", true);
        features.IsOn("weekly-summary").Should().BeTrue();
    });
}
