using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using FluentAssertions;
using UnderMyDesk.App.Services;
using UnderMyDesk.App.Settings;
using UnderMyDesk.App.ViewModels;
using UnderMyDesk.App.Views;
using UnderMyDesk.Core.Pads;
using UnderMyDesk.Core.Sessions;
using UnderMyDesk.Core.Setup;

namespace UnderMyDesk.App.SmokeTests;

/// <summary>
/// Runs only when <c>UNDERMYDESK_SCREENSHOTS</c> names a folder. <c>build/screenshots.ps1</c> sets it to
/// <c>docs/images</c>.
/// </summary>
public sealed class ScreenshotTheoryAttribute : TheoryAttribute
{
    public ScreenshotTheoryAttribute()
    {
        if (string.IsNullOrEmpty(Screenshots.Folder))
            Skip = "Renders the README screenshots. Run build/screenshots.ps1.";
    }
}

/// <summary>
/// Renders the README screenshots from made-up walks: Today with a walk in progress, the overlay, History, Settings
/// and the welcome screen, each in the light and the dark theme. The pad's address is made up as well.
/// </summary>
public class Screenshots
{
    public static string? Folder => Environment.GetEnvironmentVariable("UNDERMYDESK_SCREENSHOTS");

    public static TheoryData<string> Themes => new() { "Light", "Dark" };

    // 144 dpi: the images stay sharp on screens scaled to 150 %.
    const double Scale = 1.5;
    const double CornerRadius = 8;
    const long MaxBytes = 200 * 1024;

    static readonly PadEntry Pad = new(0x0A1B2C3D4E5F)
    {
        LocalName = "URTM028",
        Manufacturer = "UREVO",
        Model = "URTM028",
        Firmware = "V90.04.11",
        ProtocolId = "fff0",
    };

    sealed class SampleClock(DateTimeOffset now) : IClock
    {
        public DateTimeOffset Now { get; set; } = now;
    }

    static DateTimeOffset At(DateTime day, int hour, int minute) => new(day.AddHours(hour).AddMinutes(minute));

    /// <summary>
    /// A weekday: two walks in the morning, and one in progress since 14:40 that has reached 7,850 steps by 15:02.
    /// The week before has a walk or more on every day but Saturday. The alt texts in the README quote these numbers.
    /// </summary>
    static TrackerService SampleDay()
    {
        var today = DateTime.Today;
        var clock = new SampleClock(At(today, 14, 40));
        var tracker = UiThread.NewTracker([Pad], clock);
        tracker.SetDailyGoal(10000);

        void Walk(DateTime day, int hour, int minute, int minutes, int steps)
        {
            var start = At(day, hour, minute);
            // About 3.4 km/h, and 3 kcal for every 100 steps.
            var distance = minutes * 3400.0 / 60;
            tracker.Repository.Insert(new Walk(0, start, start.AddMinutes(minutes), minutes * 60, distance, steps,
                steps * 0.03, PadAddress: Pad.Address));
        }

        // The last full week, Monday to Sunday in en-GB: three days over the goal.
        var monday = today.AddDays(-7 - ((int)today.DayOfWeek + 6) % 7);
        (int Day, int Hour, int Minute, int Minutes, int Steps)[] week =
        [
            (0, 9, 10, 40, 4210), (0, 11, 30, 25, 2650), (0, 15, 5, 38, 3980),
            (1, 8, 50, 30, 3120), (1, 14, 20, 45, 4890),
            (2, 9, 15, 50, 5320), (2, 13, 40, 35, 3710), (2, 16, 30, 30, 3270),
            (3, 10, 0, 35, 3640), (3, 15, 10, 25, 2810),
            (4, 9, 30, 45, 4760), (4, 14, 0, 50, 5450),
            (6, 17, 0, 20, 2140),
        ];
        foreach (var w in week)
            Walk(monday.AddDays(w.Day), w.Hour, w.Minute, w.Minutes, w.Steps);

        Walk(today, 9, 5, 36, 3350);
        Walk(today, 11, 20, 26, 2410);
        tracker.ReloadToday();

        tracker.Pads.OnConnectionChanged(Pad.Address);
        for (var sec = 0; sec <= 22 * 60; sec += 5)
        {
            clock.Now = At(today, 14, 40).AddSeconds(sec);
            var speed = 3.3 + 0.2 * Math.Sin(sec / 180.0);
            tracker.Pads.OnFrame(Pad.Address, new PadFrame(PadStatus.Running, Math.Round(speed, 1), sec,
                sec * 3400.0 / 3600, sec * 0.0475, sec * 2090 / 1320));
        }
        return tracker;
    }

    [ScreenshotTheory]
    [MemberData(nameof(Themes))]
    public void Main_window(string theme) => UiThread.Run(() =>
    {
        UiThread.UseTheme(theme);
        var window = new MainWindow(SampleDay(), Updater.NotInstalled);
        Show(window);
        try
        {
            foreach (var section in new[] { "Today", "History", "Settings" })
            {
                window.ShowSection(section);
                if (section == "History")
                {
                    // The current week may have only today in it; the one before is complete.
                    var history = (HistoryViewModel)((HistoryView)window.SectionHost.Content).DataContext;
                    history.PreviousCommand.Execute(null);
                }
                Settle(window);
                Save(RenderWindow(window), $"{section.ToLowerInvariant()}-{theme.ToLowerInvariant()}.png");
            }
        }
        finally
        {
            window.Close();
        }
    });

    [ScreenshotTheory]
    [MemberData(nameof(Themes))]
    public void Overlay(string theme) => UiThread.Run(() =>
    {
        UiThread.UseTheme(theme);
        var tracker = SampleDay();
        var overlay = new OverlayWindow(tracker) { PointerPosition = () => new Point(-100000, -100000) };
        var work = SystemParameters.WorkArea;
        (overlay.Left, overlay.Top) = (work.Left + 40, work.Top + 200);
        overlay.Show();
        try
        {
            ((OverlayViewModel)overlay.DataContext).IsExpanded = true;
            Settle(overlay);
            // Only the card, with room for its edge; the rest of the window is transparent.
            var card = overlay.Card.TransformToAncestor(overlay)
                .TransformBounds(new Rect(overlay.Card.RenderSize));
            card.Inflate(4, 4);
            card.Intersect(new Rect(0, 0, overlay.ActualWidth, overlay.ActualHeight));
            var whole = Render(overlay, overlay.ActualWidth, overlay.ActualHeight);
            Save(new CroppedBitmap(whole, Pixels(card)), $"overlay-{theme.ToLowerInvariant()}.png");
        }
        finally
        {
            overlay.Close();
        }
    });

    [ScreenshotTheory]
    [MemberData(nameof(Themes))]
    public void Welcome(string theme) => UiThread.Run(() =>
    {
        UiThread.UseTheme(theme);
        var settings = new AppSettings { Units = new() };
        var model = new WelcomeViewModel(settings, new PadService(settings, () => true), () => true, _ => { });
        var window = new WelcomeWindow(model) { ScanOnLoad = false };
        var found = new FoundPad(new PadAdvertisement(Pad.Address, "URTM028", [], -58));
        model.Scan.Pads.Add(found);
        model.Scan.Pads.Add(new FoundPad(new PadAdvertisement(0x0A1B2C3D4E60, "URTM059", [], -74)));
        model.Scan.Selected = found;
        Show(window);
        try
        {
            Settle(window);
            Save(RenderWindow(window), $"welcome-{theme.ToLowerInvariant()}.png");
        }
        finally
        {
            window.Close();
        }
    });

    static void Show(Window window)
    {
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        window.Left = -10000;
        window.Top = -10000;
        window.ShowActivated = false;
        window.Show();
    }

    // Lets animations, deferred bindings and layout finish.
    static void Settle(Window window)
    {
        window.UpdateLayout();
        UiThread.Wait(TimeSpan.FromMilliseconds(800));
        UiThread.Idle();
        window.UpdateLayout();
    }

    static BitmapSource Render(Visual visual, double width, double height)
    {
        var bitmap = new RenderTargetBitmap((int)Math.Round(width * Scale), (int)Math.Round(height * Scale),
            96 * Scale, 96 * Scale, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        bitmap.Freeze();
        return bitmap;
    }

    /// <summary>
    /// The window on the theme's background, which stands in for the Mica backdrop, with the rounded corners and the
    /// thin edge of a Windows 11 window.
    /// </summary>
    static BitmapSource RenderWindow(Window window)
    {
        var size = new Rect(0, 0, window.ActualWidth, window.ActualHeight);
        var backdrop = new DrawingVisual();
        using (var dc = backdrop.RenderOpen())
            dc.DrawRectangle((Brush)Application.Current.FindResource("Bg"), null, size);
        var content = new RenderTargetBitmap((int)Math.Round(size.Width * Scale), (int)Math.Round(size.Height * Scale),
            96 * Scale, 96 * Scale, PixelFormats.Pbgra32);
        content.Render(backdrop);
        content.Render(window);

        var framed = new DrawingVisual();
        using (var dc = framed.RenderOpen())
        {
            dc.PushClip(new RectangleGeometry(size, CornerRadius, CornerRadius));
            dc.DrawImage(content, size);
            dc.Pop();
            var edge = new Pen((Brush)Application.Current.FindResource("Border"), 1);
            var inner = size;
            inner.Inflate(-0.5, -0.5);
            dc.DrawRoundedRectangle(null, edge, inner, CornerRadius, CornerRadius);
        }
        return Render(framed, size.Width, size.Height);
    }

    static Int32Rect Pixels(Rect rect) => new(
        (int)Math.Floor(rect.X * Scale), (int)Math.Floor(rect.Y * Scale),
        (int)Math.Ceiling(rect.Width * Scale), (int)Math.Ceiling(rect.Height * Scale));

    static void Save(BitmapSource image, string name)
    {
        Directory.CreateDirectory(Folder!);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image));
        var path = Path.Combine(Folder!, name);
        using (var file = File.Create(path))
            encoder.Save(file);
        // The README loads every image on the first visit.
        new FileInfo(path).Length.Should().BeLessThan(MaxBytes, $"{name} should stay small");
    }
}
