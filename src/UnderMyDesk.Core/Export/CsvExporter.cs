using System.Globalization;
using System.Text;
using UnderMyDesk.Core.Sessions;
using UnderMyDesk.Core.Stats;

namespace UnderMyDesk.Core.Export;

public static class CsvExporter
{
    public static string ToCsv(IEnumerable<Walk> walks, TimeZoneInfo tz)
    {
        var ic = CultureInfo.InvariantCulture;
        var sb = new StringBuilder("date,start,end,duration,distance_km,steps,kcal\r\n");
        foreach (var w in walks.OrderBy(w => w.StartedAt))
        {
            var start = StatsCalculator.ToLocal(w.StartedAt, tz);
            var end = w.EndedAt is { } e ? StatsCalculator.ToLocal(e, tz).ToString("HH:mm", ic) : "";
            var d = TimeSpan.FromSeconds(w.ElapsedSec);
            var duration = string.Create(ic, $"{(int)d.TotalHours}:{d.Minutes:00}:{d.Seconds:00}");
            sb.Append(start.ToString("yyyy-MM-dd", ic)).Append(',')
              .Append(start.ToString("HH:mm", ic)).Append(',')
              .Append(end).Append(',')
              .Append(duration).Append(',')
              .Append((w.DistanceM / 1000).ToString("F2", ic)).Append(',')
              .Append(w.Steps.ToString(ic)).Append(',')
              .Append(w.Kcal.ToString("F0", ic)).Append("\r\n");
        }
        return sb.ToString();
    }
}
