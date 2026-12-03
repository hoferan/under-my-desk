using System.Globalization;
using Windows.System.UserProfile;

namespace UnderMyDesk.App.Settings;

/// <summary>The country set as the Windows home location, which can differ from the regional format.</summary>
public static class HomeRegion
{
    /// <summary>Whether the home location uses the metric system. Falls back to the regional format's region.</summary>
    public static bool IsMetric
    {
        get
        {
            try
            {
                return new RegionInfo(GlobalizationPreferences.HomeGeographicRegion).IsMetric;
            }
            catch (Exception ex)
            {
                Log.Write($"home region unknown, using the regional format: {ex.Message}");
                return RegionInfo.CurrentRegion.IsMetric;
            }
        }
    }
}
