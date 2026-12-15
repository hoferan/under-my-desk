using System.IO;
using FluentAssertions;
using UnderMyDesk.App.Services;

namespace UnderMyDesk.App.SmokeTests;

/// <summary>Where Share puts the picture it hands to Windows.</summary>
public class ShareFilesTests
{
    static string NewRoot() => Path.Combine(UiThread.DataFolder, "share-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public void Each_share_gets_its_own_file()
    {
        var root = NewRoot();
        var first = ShareFiles.Write([1, 2, 3], "a.png", root);
        var second = ShareFiles.Write([4, 5], "a.png", root);

        second.Should().NotBe(first);
        Path.GetFileName(first).Should().Be("a.png");
        Path.GetFileName(second).Should().Be("a.png");
        File.ReadAllBytes(second).Should().Equal(4, 5);
    }

    [Fact]
    public void A_file_still_open_does_not_stop_the_next_share()
    {
        var root = NewRoot();
        var first = ShareFiles.Write([1], "a.png", root);
        using (File.Open(first, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            var second = ShareFiles.Write([2], "a.png", root);
            File.ReadAllBytes(second).Should().Equal(2);
        }

        Directory.SetCreationTimeUtc(Path.GetDirectoryName(first)!, DateTime.UtcNow.AddHours(-1));
        ShareFiles.Write([3], "a.png", root);
        Directory.Exists(Path.GetDirectoryName(first)).Should().BeFalse("older shares are cleaned up once they are free");
    }

    [Fact]
    public void A_share_still_in_progress_keeps_its_file()
    {
        var root = NewRoot();
        var first = ShareFiles.Write([1], "a.png", root);
        ShareFiles.Write([2], "a.png", root);
        File.Exists(first).Should().BeTrue("a share sheet may not have read the file of a share made moments ago");
    }
}
