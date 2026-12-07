using System.Text.RegularExpressions;
using FluentAssertions;
using UnderMyDesk.Core.Features;

namespace UnderMyDesk.Core.Tests.Features;

public class FeatureFlagsTests
{
    static FeatureFlag Flag(FeatureStage stage, string id = "demo") => new(id, "Demo", "A demo.", stage);

    [Theory]
    [InlineData(FeatureStage.Experimental, "1.2.0", true)]
    [InlineData(FeatureStage.Experimental, "1.2.0-next.3", true)]
    [InlineData(FeatureStage.Experimental, "0.0.0-dev", true)]
    [InlineData(FeatureStage.InDevelopment, "1.2.0", false)]
    [InlineData(FeatureStage.InDevelopment, "1.2.0+abc", false)]
    [InlineData(FeatureStage.InDevelopment, "1.2.0-next.3", true)]
    [InlineData(FeatureStage.InDevelopment, "0.0.0-dev", true)]
    public void IsListed_follows_the_stage_and_the_version(FeatureStage stage, string version, bool expected) =>
        FeatureFlags.IsListed(Flag(stage), version).Should().Be(expected);

    [Fact]
    public void Listed_keeps_only_the_flags_the_version_shows()
    {
        var experimental = Flag(FeatureStage.Experimental, "a");
        var inDevelopment = Flag(FeatureStage.InDevelopment, "b");

        FeatureFlags.Listed([experimental, inDevelopment], "1.2.0").Should().Equal(experimental);
        FeatureFlags.Listed([experimental, inDevelopment], "1.2.0-next.3").Should().Equal(experimental, inDevelopment);
    }

    [Fact]
    public void A_flag_that_is_not_listed_is_off_even_with_all()
    {
        FeatureFlags.IsOn(Flag(FeatureStage.InDevelopment), "1.2.0", all: true, on: ["demo"]).Should().BeFalse();
    }

    [Fact]
    public void All_turns_on_every_listed_flag() =>
        FeatureFlags.IsOn(Flag(FeatureStage.Experimental), "1.2.0", all: true, on: []).Should().BeTrue();

    [Fact]
    public void A_listed_flag_is_on_when_its_id_is_in_the_list() =>
        FeatureFlags.IsOn(Flag(FeatureStage.Experimental), "1.2.0", all: false, on: ["demo"]).Should().BeTrue();

    [Fact]
    public void A_listed_flag_is_off_when_only_other_ids_are_in_the_list() =>
        FeatureFlags.IsOn(Flag(FeatureStage.Experimental), "1.2.0", all: false, on: ["other", "Demo"]).Should().BeFalse();

    [Fact]
    public void All_ids_are_unique_kebab_case()
    {
        var ids = FeatureFlags.All.Select(f => f.Id).ToList();

        ids.Where(id => !Regex.IsMatch(id, "^[a-z0-9]+(-[a-z0-9]+)*$")).Should().BeEmpty();
        ids.Should().OnlyHaveUniqueItems();
    }
}
