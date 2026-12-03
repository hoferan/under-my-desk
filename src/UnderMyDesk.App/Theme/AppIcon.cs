using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;

namespace UnderMyDesk.App.Theme;

/// <summary>The app icon (Assets/UnderMyDesk.ico), drawn per size by tools/icon/make_icon.py.</summary>
public static class AppIcon
{
    static readonly Uri IconUri = new("pack://application:,,,/UnderMyDesk;component/Assets/UnderMyDesk.ico");

    /// <summary>The 32 px frame, shown at 16 px in the title bar so it stays sharp up to 200 % scaling.</summary>
    public static BitmapSource TitleBarImage { get; } = Frame(32);

    public static BitmapSource Frame(int pixels)
    {
        var decoder = new IconBitmapDecoder(IconUri, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        return decoder.Frames.FirstOrDefault(f => f.PixelWidth == pixels) ?? decoder.Frames[0];
    }

    public static Stream Open() => Application.GetResourceStream(IconUri)!.Stream;
}
