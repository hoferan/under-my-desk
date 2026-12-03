using System.Windows;
using System.Windows.Automation.Peers;

namespace UnderMyDesk.App.Views;

/// <summary>Has screen readers read out a text that changed.</summary>
static class Announce
{
    /// <summary>
    /// Raises the live region event for <paramref name="element"/>, which sets AutomationProperties.LiveSetting.
    /// WPF raises nothing by itself when such a text changes.
    /// </summary>
    public static void Changed(UIElement element)
    {
        if (!AutomationPeer.ListenerExists(AutomationEvents.LiveRegionChanged))
            return;
        var peer = UIElementAutomationPeer.FromElement(element) ?? UIElementAutomationPeer.CreatePeerForElement(element);
        peer?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }
}
