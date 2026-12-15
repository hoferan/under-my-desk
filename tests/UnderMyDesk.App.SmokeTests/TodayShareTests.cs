using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using FluentAssertions;
using UnderMyDesk.App.ViewModels;
using UnderMyDesk.App.Views;

namespace UnderMyDesk.App.SmokeTests;

/// <summary>Share, Copy image and Save as PNG on the Today page.</summary>
public class TodayShareTests
{
    static TodayView View(bool withWalk)
    {
        UiThread.UseTheme("Light");
        var view = new TodayView(withWalk ? UiThread.Tracker() : UiThread.NewTracker([UiThread.Urtm028]));
        UiThread.Layout(view);
        return view;
    }

    static TodayViewModel Model(TodayView view) => (TodayViewModel)view.DataContext;

    static string TempPng(string name) => Path.Combine(UiThread.DataFolder, Guid.NewGuid().ToString("N"), name);

    [Fact]
    public void Share_waits_for_the_first_walk() => UiThread.Run(() =>
    {
        var empty = View(withWalk: false);
        empty.ShareButton.IsEnabled.Should().BeFalse();
        empty.MoreButton.IsEnabled.Should().BeFalse();

        var walked = View(withWalk: true);
        walked.ShareButton.IsEnabled.Should().BeTrue();
        walked.MoreButton.IsEnabled.Should().BeTrue();
    });

    [Fact]
    public void The_share_button_has_a_name_and_a_shortcut() => UiThread.Run(() =>
    {
        var view = View(withWalk: true);
        AutomationProperties.GetName(view.ShareButton).Should().Be("Share today");
        view.ShareButton.ToolTip.Should().Be("Share today (Ctrl+Shift+S)");
        AutomationProperties.GetName(view.MoreButton).Should().Be("More options");

        var window = new Window
        {
            Content = view, Left = -10000, Top = -10000, Width = 1040, Height = 700,
            WindowStartupLocation = WindowStartupLocation.Manual, ShowActivated = false,
        };
        window.Show();
        window.InputBindings.OfType<KeyBinding>().Should().Contain(b =>
            b.Key == Key.S && b.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift));
        window.Hide();
        window.InputBindings.OfType<KeyBinding>().Should().NotContain(b => b.Key == Key.S,
            "the shortcut belongs to the Today page while it shows");
        window.Close();
    });

    [Fact]
    public void Save_as_png_writes_the_card() => UiThread.Run(() =>
    {
        var view = View(withWalk: true);
        var path = TempPng("x.png");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);

        view.SaveTo(path);

        using (var file = File.OpenRead(path))
        {
            var frame = new PngBitmapDecoder(file, BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0];
            (frame.PixelWidth, frame.PixelHeight).Should().Be((1080, 1080));
        }
        Model(view).ShareMessage.Should().Be("Saved x.png.");
        Model(view).ShareFailed.Should().BeFalse();
        Model(view).HasShareMessage.Should().BeTrue();
    });

    [Fact]
    public void Saving_into_a_missing_folder_says_so() => UiThread.Run(() =>
    {
        var view = View(withWalk: true);
        view.SaveTo(TempPng("x.png"));
        Model(view).ShareFailed.Should().BeTrue();
        Model(view).ShareMessage.Should().StartWith("Couldn't save the picture");
    });

    [Fact]
    public void Copy_puts_the_picture_on_the_clipboard() => UiThread.Run(() =>
    {
        var view = View(withWalk: true);
        Clipboard.Clear();
        view.CopyImage();
        Clipboard.ContainsImage().Should().BeTrue();
        Model(view).ShareMessage.Should().Be("Copied the picture.");

        Model(view).DismissShareCommand.Execute(null);
        Model(view).HasShareMessage.Should().BeFalse();
    });

    [Fact]
    public void Share_runs_once_at_a_time() => UiThread.Run(() =>
    {
        var view = View(withWalk: true);
        var opened = 0;
        var sheet = new TaskCompletionSource<bool>();
        view.OpenSheet = (_, _) =>
        {
            opened++;
            return sheet.Task;
        };

        var first = view.ShareAsync();
        var second = view.ShareAsync();
        UiThread.WaitUntil(() => second.IsCompleted);
        opened.Should().Be(1, "a second press while the sheet opens does nothing");

        sheet.SetResult(true);
        UiThread.WaitUntil(() => first.IsCompleted);
        first.IsCompleted.Should().BeTrue();
    });

    [Fact]
    public void A_refused_share_sheet_puts_the_picture_on_the_clipboard() => UiThread.Run(() =>
    {
        var view = View(withWalk: true);
        Clipboard.Clear();
        view.OpenSheet = (_, _) => Task.FromResult(false);

        var share = view.ShareAsync();
        UiThread.WaitUntil(() => share.IsCompleted);

        Clipboard.ContainsImage().Should().BeTrue();
        Model(view).ShareFailed.Should().BeTrue();
        Model(view).ShareMessage.Should().Be("Couldn't open the share sheet. The picture is on the clipboard instead.");
    });

    [Fact]
    public void A_share_that_works_clears_the_last_message() => UiThread.Run(() =>
    {
        var view = View(withWalk: true);
        view.OpenSheet = (_, _) => Task.FromResult(false);
        var failed = view.ShareAsync();
        UiThread.WaitUntil(() => failed.IsCompleted);
        Model(view).HasShareMessage.Should().BeTrue();

        view.OpenSheet = (_, _) => Task.FromResult(true);
        var worked = view.ShareAsync();
        UiThread.WaitUntil(() => worked.IsCompleted);
        Model(view).HasShareMessage.Should().BeFalse();
    });

    [Fact]
    public void Copying_twice_says_so_twice() => UiThread.Run(() =>
    {
        var view = View(withWalk: true);
        var said = new List<string>();
        Model(view).PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(TodayViewModel.ShareMessage))
                said.Add(Model(view).ShareMessage);
        };
        view.CopyImage();
        view.CopyImage();
        said.Count(m => m == "Copied the picture.").Should().Be(2, "screen readers hear each copy");
    });
}
