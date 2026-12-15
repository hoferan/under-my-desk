#if !DEBUG
using System.Collections;
using System.Resources;
using System.Windows;
using System.Windows.Controls;
using FluentAssertions;
using UnderMyDesk.App.Views;

namespace UnderMyDesk.App.SmokeTests;

/// <summary>The Develop page is for local development only. CI builds and tests in Release, so it checks this.</summary>
public class ReleaseBuildTests
{
    [Fact]
    public void Release_builds_have_no_develop_code()
    {
        var app = typeof(MainWindow).Assembly;

        app.GetTypes().Where(t => t.Namespace?.StartsWith("UnderMyDesk.App.Develop", StringComparison.Ordinal) == true)
            .Should().BeEmpty();

        using var stream = app.GetManifestResourceStream("UnderMyDesk.g.resources")!;
        using var reader = new ResourceReader(stream);
        reader.Cast<DictionaryEntry>().Select(e => (string)e.Key)
            .Should().NotContain(key => key.StartsWith("develop/", StringComparison.Ordinal));
    }

    [Fact]
    public void Release_builds_have_no_develop_menu_item() => UiThread.Run(() =>
    {
        UiThread.UseTheme("Light");
        var window = new MainWindow(UiThread.NewTracker([]), Services.Updater.NotInstalled)
        {
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -10000,
            Top = -10000,
            ShowActivated = false,
        };
        window.Show();

        window.NavItems.Children.OfType<RadioButton>().Select(item => item.Tag).Should().NotContain("Develop");
        window.ShowSection("Develop");
        window.CurrentSection.Should().Be("Today");
        window.Hide();
    });
}
#endif
