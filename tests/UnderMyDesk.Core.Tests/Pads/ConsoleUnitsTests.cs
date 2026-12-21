using FluentAssertions;
using UnderMyDesk.Core.Pads;
using UnderMyDesk.Core.Pads.Protocols;
using UnderMyDesk.Core.Units;

namespace UnderMyDesk.Core.Tests.Pads;

public class ConsoleUnitsTests
{
    [Theory]
    [InlineData(DistanceUnit.Kilometre, 1)]
    [InlineData(DistanceUnit.Mile, 1.609344)]
    public void KmPer_gives_the_kilometres_in_one_unit(DistanceUnit unit, double km) =>
        ConsoleUnits.KmPer(unit).Should().Be(km);

    [Theory]
    [InlineData(DistanceUnit.Mile, DistanceUnit.Kilometre, 1 / 1.609344)]
    [InlineData(DistanceUnit.Kilometre, DistanceUnit.Mile, 1.609344)]
    [InlineData(DistanceUnit.Mile, DistanceUnit.Mile, 1)]
    [InlineData(DistanceUnit.Kilometre, DistanceUnit.Kilometre, 1)]
    public void Factor_turns_values_read_in_one_unit_into_values_read_in_the_other(
        DistanceUnit from, DistanceUnit to, double factor) =>
        ConsoleUnits.Factor(from, to).Should().BeApproximately(factor, 1e-12);

    [Fact]
    public void Switching_there_and_back_gives_the_value_it_started_with() =>
        (1234.5 * ConsoleUnits.Factor(DistanceUnit.Mile, DistanceUnit.Kilometre)
            * ConsoleUnits.Factor(DistanceUnit.Kilometre, DistanceUnit.Mile)).Should().BeApproximately(1234.5, 1e-9);

    [Fact]
    public void Fff0_reads_the_console_unit() => Fff0Protocol.Instance.UsesConsoleUnit.Should().BeTrue();
}
