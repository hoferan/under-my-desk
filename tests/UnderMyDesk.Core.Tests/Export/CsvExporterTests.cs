using System.Globalization;
using FluentAssertions;
using UnderMyDesk.Core.Export;
using UnderMyDesk.Core.Sessions;
using Xunit;

namespace UnderMyDesk.Core.Tests.Export;

public class CsvExporterTests
{
    private static readonly TimeZoneInfo Tz =
        TimeZoneInfo.CreateCustomTimeZone("test+1", TimeSpan.FromHours(1), "test+1", "test+1");

    private static DateTimeOffset Utc(int d, int h, int m) => new(2026, 12, d, h, m, 0, TimeSpan.Zero);

    private static T WithCulture<T>(string name, Func<T> f)
    {
        var cc = CultureInfo.CurrentCulture;
        var cu = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = new CultureInfo(name);
            return f();
        }
        finally
        {
            CultureInfo.CurrentCulture = cc;
            CultureInfo.CurrentUICulture = cu;
        }
    }

    [Fact]
    public void Csv_has_exact_header_and_invariant_numbers()
    {
        var walk = new Walk(1, Utc(3, 7, 5), Utc(3, 8, 8), 3783, 3800, 5123, 142.6);

        var csv = WithCulture("de-CH", () => CsvExporter.ToCsv(new[] { walk }, Tz));

        csv.Should().Be(
            "date,start,end,duration,distance_km,steps,kcal\r\n" +
            "2026-12-03,08:05,09:08,1:03:03,3.80,5123,143\r\n");
    }

    [Fact]
    public void Csv_orders_by_start_and_leaves_end_empty_for_open_walk()
    {
        var later = new Walk(2, Utc(4, 10, 0), null, 90000, 1000, 10, 1);
        var earlier = new Walk(1, Utc(3, 23, 30), Utc(4, 0, 0), 59, 0, 0, 0.4);

        var csv = CsvExporter.ToCsv(new[] { later, earlier }, Tz);

        csv.Should().Be(
            "date,start,end,duration,distance_km,steps,kcal\r\n" +
            "2026-12-04,00:30,01:00,0:00:59,0.00,0,0\r\n" +
            "2026-12-04,11:00,,25:00:00,1.00,10,1\r\n");
    }

    [Fact]
    public void Csv_of_no_walks_is_header_only()
    {
        CsvExporter.ToCsv(Array.Empty<Walk>(), Tz).Should().Be("date,start,end,duration,distance_km,steps,kcal\r\n");
    }
}
