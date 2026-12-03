using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using FluentAssertions;
using UnderMyDesk.App.Settings;
using UnderMyDesk.App.Theme;
using UnderMyDesk.App.ViewModels;
using UnderMyDesk.Core.Appearance;

namespace UnderMyDesk.App.SmokeTests;

public class ThemeTests
{
    [DllImport("dwmapi.dll")]
    static extern int DwmGetWindowAttribute(IntPtr hwnd, int attribute, out int value, int size);

    static int DarkModeAttribute(Window window)
    {
        DwmGetWindowAttribute(new WindowInteropHelper(window).Handle, 20, out var value, sizeof(int));
        return value;
    }

    static Color BackgroundOf(Border border) => ((SolidColorBrush)border.Background).Color;

    [Fact]
    public void Switching_the_mode_restyles_an_open_window_and_its_frame() => UiThread.Run(() =>
    {
        UiThread.UseTheme("Light");
        var windowsIsLight = true;
        using var watcher = new ThemeWatcher(Application.Current, ThemeMode.System, () => windowsIsLight);
        var border = new Border();
        border.SetResourceReference(Border.BackgroundProperty, "Bg");
        var window = new Window
        {
            Content = border, Width = 200, Height = 100, Left = -10000, Top = -10000,
            ShowActivated = false, ShowInTaskbar = false, WindowStyle = WindowStyle.ToolWindow,
        };
        window.SourceInitialized += (_, _) => ThemeWatcher.ApplyTitleBar(window);
        window.Show();
        BackgroundOf(border).Should().Be((Color)ColorConverter.ConvertFromString("#EEF0EE"));
        DarkModeAttribute(window).Should().Be(0);

        watcher.Mode = ThemeMode.Dark;
        BackgroundOf(border).Should().Be((Color)ColorConverter.ConvertFromString("#202020"));
        DarkModeAttribute(window).Should().Be(1);

        var later = new Window { Left = -10000, Top = -10000, ShowActivated = false, ShowInTaskbar = false };
        later.SourceInitialized += (_, _) => ThemeWatcher.ApplyTitleBar(later);
        later.Show();
        DarkModeAttribute(later).Should().Be(1, "a window opened later gets the current theme");
        later.Close();

        watcher.Mode = ThemeMode.System;
        BackgroundOf(border).Should().Be((Color)ColorConverter.ConvertFromString("#EEF0EE"));
        windowsIsLight = false;
        watcher.Mode = ThemeMode.Light;
        DarkModeAttribute(window).Should().Be(0, "Light stays light whatever Windows uses");

        window.Close();
        UiThread.UseTheme("Light");
    });

    [Fact]
    public void Appearance_buttons_set_and_save_the_theme() => UiThread.Run(() =>
    {
        var tracker = UiThread.NewTracker([UiThread.Urtm028]);
        var viewModel = new SettingsViewModel(tracker, () => null);
        viewModel.Attach();
        (viewModel.IsSystemTheme, viewModel.IsLightTheme, viewModel.IsDarkTheme).Should().Be((true, false, false));

        viewModel.IsDarkTheme = true;
        viewModel.IsSystemTheme = false;

        tracker.Theme.Should().Be(ThemeMode.Dark);
        (viewModel.IsSystemTheme, viewModel.IsDarkTheme).Should().Be((false, true));
        File.ReadAllText(SettingsStore.SettingsPath).Should().Contain("\"Theme\": \"Dark\"");
        SettingsStore.Load().Theme.Should().Be(ThemeMode.Dark);

        tracker.SetTheme(ThemeMode.Light);
        viewModel.IsLightTheme.Should().BeTrue("the buttons follow a change made elsewhere");
        viewModel.Detach();
        File.Delete(SettingsStore.SettingsPath);
    });
}
