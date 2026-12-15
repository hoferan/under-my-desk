using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace UnderMyDesk.App.Services;

/// <summary>Draws an element that is in no window to a bitmap or a PNG. Call it on the UI thread.</summary>
static class PngRender
{
    /// <summary>
    /// Lays <paramref name="element"/> out at <paramref name="width"/> × <paramref name="height"/> DIP and renders it
    /// at <paramref name="scale"/> pixels per DIP, so 540 DIP at scale 2 gives 1080 pixels.
    /// </summary>
    public static BitmapSource Bitmap(FrameworkElement element, double width, double height, double scale = 2)
    {
        element.Measure(new Size(width, height));
        element.Arrange(new Rect(0, 0, width, height));
        element.UpdateLayout();
        var bitmap = new RenderTargetBitmap((int)Math.Round(width * scale), (int)Math.Round(height * scale),
            96 * scale, 96 * scale, PixelFormats.Pbgra32);
        bitmap.Render(element);
        bitmap.Freeze();
        return bitmap;
    }

    /// <summary>The bitmap as PNG bytes.</summary>
    public static byte[] Encode(BitmapSource bitmap)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }
}
