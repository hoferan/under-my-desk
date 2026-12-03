using CommunityToolkit.WinUI.Notifications;
using UnderMyDesk.App.Services;
using Velopack;

namespace UnderMyDesk.App;

public static class Program
{
    [STAThread]
    public static void Main()
    {
        // Velopack runs its install, update and uninstall hooks here and exits after them, so it must come first.
        // A second launch must not apply a pending update, since that kills the running instance without a clean
        // shutdown. The app applies it at start once it holds the single instance, or when it exits.
        VelopackApp.Build()
            .SetAutoApplyOnStartup(false)
            .OnBeforeUninstallFastCallback(_ => OnUninstall())
            .Run();

        var app = new App();
        app.InitializeComponent();
        app.Run();
    }

    // The data folder stays, so a reinstall picks up the walks.
    static void OnUninstall()
    {
        Autostart.Set(false);
        try
        {
            ToastNotificationManagerCompat.Uninstall();
        }
        catch (Exception ex)
        {
            Log.Write($"removing the toast registration failed: {ex.Message}");
        }
    }
}
