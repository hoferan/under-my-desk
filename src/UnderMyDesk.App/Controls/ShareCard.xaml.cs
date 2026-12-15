using System.Windows.Controls;
using System.Windows.Media.Imaging;
using UnderMyDesk.App.Services;
using UnderMyDesk.Core.Share;

namespace UnderMyDesk.App.Controls;

/// <summary>
/// The day as a square picture to send. It keeps the light colours whatever the app theme, so everyone gets the same
/// card.
/// </summary>
public partial class ShareCard : UserControl
{
    /// <summary>Width and height in DIP.</summary>
    public const double Size = 540;

    public ShareCard(DayCard card)
    {
        InitializeComponent();
        DataContext = card;
        Width = Size;
        Height = Size;
    }

    /// <summary>The card for <paramref name="card"/> as a 1080 × 1080 pixel bitmap.</summary>
    public static BitmapSource Render(DayCard card) => PngRender.Bitmap(new ShareCard(card), Size, Size);
}
