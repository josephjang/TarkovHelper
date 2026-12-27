using TarkovHelper.Services;

namespace TarkovHelper.Tests;

/// <summary>
/// The maps that the quest loader reads from a published location. The map filter uses the word
/// "any" for the quests without a map (2026-12-27-quest-map-multi-select.md, R6 and D8), so it must
/// never come out as a map.
/// </summary>
public sealed class QuestLocationParsingTests
{
    [Theory]
    [InlineData("Customs", "customs")]
    [InlineData("Woods ", "woods")]
    [InlineData("Customs, Streets of Tarkov", "customs", "streets of tarkov")]
    [InlineData("Customs, , Woods", "customs", "woods")]
    [InlineData("Any, Customs", "customs")]
    [InlineData("Customs,ANY", "customs")]
    public void A_location_gives_the_maps_that_it_names(string location, params string[] maps)
        => Assert.Equal(maps, QuestDbService.ParseMaps(location));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData(",")]
    [InlineData("Any")]
    [InlineData("any ")]
    [InlineData("Any,")]
    public void A_location_without_a_map_gives_no_list(string? location)
        => Assert.Null(QuestDbService.ParseMaps(location));
}
