using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Interop;
using System.Windows.Media;
using FluentAssertions;
using UnderMyDesk.App.Services;
using UnderMyDesk.App.Settings;
using UnderMyDesk.App.Theme;
using UnderMyDesk.App.ViewModels;
using UnderMyDesk.App.Views;
using UnderMyDesk.Core.Appearance;
using UnderMyDesk.Core.Pads;
using UnderMyDesk.Core.Setup;
using UnderMyDesk.Core.Units;

namespace UnderMyDesk.App.SmokeTests;

public class WelcomeTests
{
    public static TheoryData<string> Themes => new() { "Light", "Dark" };

    static readonly PadAdvertisement Urtm028 = new(0x545000274406, "URTM028", [], -60);

    [DllImport("dwmapi.dll")]
    static extern int DwmGetWindowAttribute(IntPtr hwnd, int attribute, out int value, int size);

    static int DarkModeAttribute(Window window)
    {
        DwmGetWindowAttribute(new WindowInteropHelper(window).Handle, 20, out var value, sizeof(int));
        return value;
    }

    static Color ColorOf(Brush brush) => ((SolidColorBrush)brush).Color;

    /// <summary>A first start: no settings file, metric units so the test does not depend on the region.</summary>
    static AppSettings NewSettings()
    {
        Directory.CreateDirectory(SettingsStore.DataFolder);
        File.Delete(SettingsStore.SettingsPath);
        return new AppSettings { Units = new() };
    }

    static WelcomeViewModel Model(AppSettings settings, Func<bool>? save = null, Action<ThemeMode>? showTheme = null)
    {
        save ??= () => SettingsStore.TrySave(settings);
        return new WelcomeViewModel(settings, new PadService(settings, save), save, showTheme ?? (_ => { }));
    }

    static WelcomeWindow Window(WelcomeViewModel model)
    {
        var window = new WelcomeWindow(model) { ScanOnLoad = false };
        model.Scan.Pads.Add(new FoundPad(Urtm028));
        model.Scan.Pads.Add(new FoundPad(new PadAdvertisement(0x112233445566, "URTM059", [], -70)));
        return window;
    }

    static void Show(Window window)
    {
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        window.Left = -10000;
        window.Top = -10000;
        window.ShowActivated = false;
        window.Show();
        window.UpdateLayout();
    }

    [Theory]
    [MemberData(nameof(Themes))]
    public void Both_steps_load(string theme) => UiThread.Run(() =>
    {
        UiThread.UseTheme(theme);
        var model = Model(NewSettings(), save: () => true);
        var window = Window(model);
        // Lets the deferred bindings attach.
        UiThread.Idle();
        UiThread.Layout(window, 560, 640);

        window.StepText.Text.Should().Be("1 of 2");
        window.PadStep.Visibility.Should().Be(Visibility.Visible);
        window.PreferencesStep.Visibility.Should().Be(Visibility.Collapsed);
        window.PadListView.HintText.Text.Should().StartWith("Turn your pad on");
        window.SkipButton.Content.Should().Be("Skip for now");
        window.NextButton.IsEnabled.Should().BeFalse();

        window.PadListView.PadList.SelectedIndex = 0;
        window.NextButton.IsEnabled.Should().BeTrue();
        window.NextButton.Command.Execute(null);
        UiThread.Layout(window, 560, 640);

        window.StepText.Text.Should().Be("2 of 2");
        window.PadStep.Visibility.Should().Be(Visibility.Collapsed);
        window.PreferencesStep.Visibility.Should().Be(Visibility.Visible);
        window.FinishButton.Content.Should().Be("Start walking");
        window.GoalBox.Text.Should().Be("10,000");
        window.GoalHint.Text.Should().Be("From 1,000 to 50,000 steps.");
        AutomationProperties.GetLiveSetting(window.GoalHint).Should().Be(AutomationLiveSetting.Assertive);
        model.GoalText = "12";
        UiThread.Layout(window, 560, 640);
        window.GoalHint.Foreground.Should().BeSameAs(Application.Current.FindResource("Error"));
        AutomationProperties.GetHelpText(window.GoalBox).Should().Be("Enter a number from 1,000 to 50,000.");
        model.GoalText = "10,000";
        (window.AutostartBox.IsChecked, window.OverlayBox.IsChecked).Should().Be((true, true));
        window.KilometresButton.IsChecked.Should().BeTrue();
        window.KcalButton.IsChecked.Should().BeTrue();
        window.SystemThemeButton.IsChecked.Should().BeTrue();
        window.GoalBox.Background.Should().BeSameAs(Application.Current.FindResource("Surface"));

        window.BackButton.Command.Execute(null);
        window.StepText.Text.Should().Be("1 of 2");
        model.Scan.Selected.Should().NotBeNull("going back keeps the pad");
    });

    [Fact]
    public void Next_waits_for_a_pad() => UiThread.Run(() =>
    {
        UiThread.UseTheme("Light");
        var model = Model(NewSettings(), save: () => true);
        model.NextCommand.CanExecute(null).Should().BeFalse();
        model.Scan.Pads.Add(new FoundPad(Urtm028));
        model.NextCommand.CanExecute(null).Should().BeFalse("a pad in the list is not chosen yet");

        model.Scan.Selected = model.Scan.Pads[0];
        model.NextCommand.CanExecute(null).Should().BeTrue();
        model.Scan.Selected = null;
        model.NextCommand.CanExecute(null).Should().BeFalse();
    });

    [Fact]
    public void Finish_saves_the_choices_and_the_pad() => UiThread.Run(() =>
    {
        var settings = NewSettings();
        var shown = new List<ThemeMode>();
        var model = Model(settings, showTheme: shown.Add);
        var done = 0;
        model.Done += () => done++;
        model.Scan.Pads.Add(new FoundPad(Urtm028));
        model.Scan.Selected = model.Scan.Pads[0];
        model.NextCommand.Execute(null);

        model.GoalText = "12x";
        model.FinishCommand.CanExecute(null).Should().BeFalse();
        model.GoalHint.Should().Be("Enter a number from 1,000 to 50,000.");
        model.GoalText = "8’000";
        model.FinishCommand.CanExecute(null).Should().BeTrue();
        model.StartWithWindows = false;
        model.ShowOverlay = false;
        model.IsMiles = true;
        model.IsBeers = true;
        model.IsDarkTheme = true;
        shown.Should().Equal(ThemeMode.Dark);
        File.Exists(SettingsStore.SettingsPath).Should().BeFalse("nothing is stored before Finish");

        model.FinishCommand.Execute(null);

        model.Finished.Should().BeTrue();
        done.Should().Be(1);
        var saved = SettingsStore.Load();
        saved.DailyStepGoal.Should().Be(8000);
        (saved.StartWithWindows, saved.ShowOverlay).Should().Be((false, false));
        saved.Units.Should().Be(new UnitPrefs(DistanceUnit.Mile, EnergyUnit.Beer));
        saved.Theme.Should().Be(ThemeMode.Dark);
        saved.SetupDone.Should().BeTrue();
        saved.Pads.Should().ContainSingle().Which.Should().Be(new PadEntry(Urtm028.Address) { LocalName = "URTM028" });
        File.Delete(SettingsStore.SettingsPath);
    });

    [Fact]
    public void A_failed_save_keeps_the_window_open_and_the_settings_as_they_were() => UiThread.Run(() =>
    {
        UiThread.UseTheme("Light");
        var settings = NewSettings();
        var model = Model(settings, save: () => false);
        var window = Window(model);
        Show(window);
        model.Scan.Selected = model.Scan.Pads[0];
        model.NextCommand.Execute(null);
        model.GoalText = "8000";
        model.IsMiles = true;

        window.FinishButton.Command.Execute(null);
        window.UpdateLayout();

        model.Finished.Should().BeFalse();
        window.IsVisible.Should().BeTrue();
        window.SaveError.Visibility.Should().Be(Visibility.Visible);
        settings.Pads.Should().BeEmpty();
        settings.DailyStepGoal.Should().Be(10000);
        settings.Units.Distance.Should().Be(DistanceUnit.Kilometre);
        settings.SetupDone.Should().BeFalse();
        window.Close();
    });

    [Fact]
    public void Skip_marks_the_setup_done_without_a_pad() => UiThread.Run(() =>
    {
        var settings = NewSettings();
        var shown = new List<ThemeMode>();
        var model = Model(settings, showTheme: shown.Add);
        model.Scan.Pads.Add(new FoundPad(Urtm028));
        model.Scan.Selected = model.Scan.Pads[0];
        model.NextCommand.Execute(null);
        model.GoalText = "8000";
        model.IsDarkTheme = true;
        model.BackCommand.Execute(null);

        model.SkipCommand.Execute(null);

        model.Finished.Should().BeFalse();
        shown.Should().Equal([ThemeMode.Dark, ThemeMode.System], "the preview goes back to the stored theme");
        var saved = SettingsStore.Load();
        saved.SetupDone.Should().BeTrue();
        saved.Pads.Should().BeEmpty();
        saved.DailyStepGoal.Should().Be(10000);
        saved.Theme.Should().Be(ThemeMode.System);
        File.Delete(SettingsStore.SettingsPath);
    });

    [Fact]
    public void Closing_the_window_skips() => UiThread.Run(() =>
    {
        UiThread.UseTheme("Light");
        var model = Model(NewSettings());
        var window = Window(model);
        Show(window);

        window.Close();

        model.Finished.Should().BeFalse();
        SettingsStore.Load().SetupDone.Should().BeTrue();
        SettingsStore.Load().Pads.Should().BeEmpty();
        File.Delete(SettingsStore.SettingsPath);
    });

    [Fact]
    public void Appearance_restyles_the_open_window() => UiThread.Run(() =>
    {
        UiThread.UseTheme("Light");
        using var watcher = new ThemeWatcher(Application.Current, ThemeMode.System, () => true);
        var model = Model(NewSettings(), save: () => true, showTheme: mode => watcher.Mode = mode);
        var window = Window(model);
        Show(window);
        model.Scan.Selected = model.Scan.Pads[0];
        model.NextCommand.Execute(null);
        window.UpdateLayout();
        ColorOf(window.GoalBox.Background).Should().Be(Colors.White);
        DarkModeAttribute(window).Should().Be(0);

        window.DarkThemeButton.IsChecked = true;

        ColorOf(window.GoalBox.Background).Should().Be((Color)ColorConverter.ConvertFromString("#2D2D2D"));
        DarkModeAttribute(window).Should().Be(1);
        (model.IsSystemTheme, model.IsDarkTheme).Should().Be((false, true));

        window.LightThemeButton.IsChecked = true;
        ColorOf(window.GoalBox.Background).Should().Be(Colors.White);
        DarkModeAttribute(window).Should().Be(0);
        window.Close();
        watcher.Mode = ThemeMode.Light;
        UiThread.UseTheme("Light");
    });

    [Fact]
    public void A_new_install_gets_the_welcome_and_settings_with_pads_do_not() => UiThread.Run(() =>
    {
        NewSettings();
        var fresh = SettingsStore.Load();
        FirstRun.ShowWelcome(fresh.SetupDone, fresh.Pads.Count).Should().BeTrue();

        File.WriteAllText(SettingsStore.SettingsPath, """{ "Pads": [ { "Address": 92689998595078 } ], "DailyStepGoal": 9000 }""");
        var existing = SettingsStore.Load();
        existing.SetupDone.Should().BeFalse();
        FirstRun.ShowWelcome(existing.SetupDone, existing.Pads.Count).Should().BeFalse();
        File.Delete(SettingsStore.SettingsPath);
    });
}
