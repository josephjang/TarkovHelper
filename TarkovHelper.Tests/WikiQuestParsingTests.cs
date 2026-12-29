using TarkovDBEditor.Services;

namespace TarkovHelper.Tests;

/// <summary>
/// The two wiki parsers the 1.1 refresh added or widened.
/// <para>
/// The seasonal marker is the single exception to "a quest ships only when both sources have
/// it". The JSON API carries no record for the quests of a season in any game mode. This line
/// is thus the only evidence that they exist. Reading it too loosely imports pages that merely
/// mention a season; reading it too tightly makes the whole questline disappear in silence.
/// </para>
/// </summary>
public sealed class WikiQuestParsingTests
{
    #region Location

    [Theory]
    [InlineData("|location = [[Woods]]\n", "Woods")]
    [InlineData("|location = [[Customs]], [[Woods]]\n", "Customs, Woods")]
    // The form on Escort and Slaughterhouse. The parser used to stop at the first "|", which is
    // inside the second link, and the quest was published for Customs only.
    [InlineData("|location = [[Customs]], [[Factory|Factory (night)]], [[Woods]]\n", "Customs, Factory, Woods")]
    [InlineData("|location = [[Streets of Tarkov|Streets]]|trader = [[Prapor]]\n", "Streets of Tarkov")]
    [InlineData("|location = [[Woods]]}}\n[[Customs]]", "Woods")]
    [InlineData("|location = Any\n", "Any")]
    [InlineData("|location =\n|trader = [[Prapor]]\n", null)]
    [InlineData("|trader = [[Prapor]]\n", null)]
    public void Reads_every_map_of_the_location_line(string infobox, string? expected)
    {
        Assert.Equal(expected, RefreshDataService.ExtractLocationFromContent("{{Infobox quest\n" + infobox));
    }

    #endregion

    #region Seasonal marker

    [Theory]
    [InlineData("* Must be playing in the [[Season 2: UNTAR Control|Seasonal mode]].")]
    [InlineData("* Must be playing in the [[Season 1: KORD BREACH|Seasonal mode]].")]
    // The rule is the form of the target, so a season nobody has seen yet needs no change here.
    [InlineData("** Must be playing in the [[Season 12: Some Name]].")]
    // The form the first season used, before each season had a page of its own.
    [InlineData("* Must be playing in the [[Seasons#Season 1: KORD BREACH|Seasonal mode]].")]
    // MediaWiki reads these as the same page: "_" is a space, and a leading ":" does not count.
    [InlineData("* Must be playing in the [[Season_2:_UNTAR_Control|Seasonal mode]].")]
    [InlineData("* Must be playing in the [[:Season 2: UNTAR Control|Seasonal mode]].")]
    public void Recognises_the_link_to_a_season(string requirement)
    {
        var page = Requirements(requirement);

        Assert.True(WikiQuestService.ExtractIsSeasonal(page));
        // The refresh guard compares the two checks, so the loose one must know each form too.
        Assert.True(WikiQuestService.MentionsSeasonalMode(page));
    }

    [Theory]
    // A season in another requirement, with and without a link.
    [InlineData("* Must have completed [[Season 2: UNTAR Control|Season 2]].")]
    [InlineData("* Added in Season 2: UNTAR Control.")]
    // The sentence of the marker, with a target that is not the page of a season.
    [InlineData("* Must be playing in the [[Arena|Season 2: UNTAR Control]].")]
    [InlineData("* Must be playing in the [[Season rewards]].")]
    [InlineData("* Must be playing in the Season 2: UNTAR Control.")]
    public void A_requirement_that_only_mentions_a_season_is_not_the_marker(string requirement)
    {
        Assert.False(WikiQuestService.ExtractIsSeasonal(Requirements(requirement)));
    }

    [Fact]
    public void Recognises_the_bare_link_form_an_earlier_census_recorded()
    {
        var page = Requirements("* Must be playing in the [[PvP Season]].");

        Assert.True(WikiQuestService.ExtractIsSeasonal(page));
    }

    [Fact]
    public void Recognises_a_nested_bullet()
    {
        var page = Requirements("** Must be playing in the [[Seasons#Season 1: KORD BREACH|Seasonal mode]].");

        Assert.True(WikiQuestService.ExtractIsSeasonal(page));
    }

    [Fact]
    public void An_ordinary_quest_is_not_seasonal()
    {
        Assert.False(WikiQuestService.ExtractIsSeasonal(Requirements("* Must be level 15 to start this quest.")));
    }

    [Fact]
    public void A_page_that_only_mentions_a_season_in_prose_is_not_imported_on_that_alone()
    {
        // Deliberately narrow: this quest has a game record like any other, and importing it
        // without one because of a sentence would be a guess.
        var page = Requirements("* Must be level 15 to start this quest.")
            + "\n==Notes==\nThis quest was added during the KORD BREACH seasonal mode.\n";

        Assert.False(WikiQuestService.ExtractIsSeasonal(page));
    }

    [Fact]
    public void The_marker_outside_the_requirements_section_does_not_count()
    {
        var page = Requirements("* Must be level 15 to start this quest.")
            + "\n==Notes==\n* Must be playing in the [[Season 2: UNTAR Control|Seasonal mode]].\n";

        Assert.False(WikiQuestService.ExtractIsSeasonal(page));
    }

    [Theory]
    [InlineData("* Must be playing in the current seasonal mode to start this quest.")]
    // Neither the marker's sentence nor the words "seasonal mode" are left, only the link.
    [InlineData("* Only available during [[Season 2: UNTAR Control|the current season]].")]
    // The marker's sentence, with a target that the strict reader does not know.
    [InlineData("* Must be playing in the [[UNTAR Control]].")]
    [InlineData("* Must be playing in the [[Season III: Foo]].")]
    // Another sentence. Only the target or the text of the link names a season.
    [InlineData("* Only available during [[Seasons/Season 3|now]].")]
    [InlineData("* Only available during [[UNTAR Control|the current season]].")]
    public void The_loose_check_notices_a_marker_that_the_strict_one_missed(string requirement)
    {
        // This pair is what the refresh guard compares. A page that only the loose check
        // notices means that the wording of the wiki moved. The strict reader then needs an
        // update, or the quests of a season quietly leave the app.
        var moved = Requirements(requirement);

        Assert.False(WikiQuestService.ExtractIsSeasonal(moved));
        Assert.True(WikiQuestService.MentionsSeasonalMode(moved));
    }

    [Fact]
    public void The_loose_check_is_confined_to_the_requirements_section()
    {
        var page = Requirements("* Must be level 15 to start this quest.")
            + "\n==Notes==\nAvailable in seasonal mode as well.\n";

        Assert.False(WikiQuestService.MentionsSeasonalMode(page));
    }

    [Theory]
    [InlineData("")]
    [InlineData("{{Infobox quest\n|given by = [[Prapor]]\n}}")]
    public void A_page_with_no_requirements_section_is_neither(string page)
    {
        Assert.False(WikiQuestService.ExtractIsSeasonal(page));
        Assert.False(WikiQuestService.MentionsSeasonalMode(page));
    }

    #endregion

    #region Objective map names

    [Theory]
    [InlineData("The Labyrinth")]
    [InlineData("Terminal")]
    [InlineData("Icebreaker")]
    public void Recognises_the_maps_patch_1_1_added(string mapName)
    {
        var objectives = WikiQuestService.ExtractObjectives(
            $"==Objectives==\n* Eliminate 10 Scavs on [[{mapName}]]\n");

        Assert.Equal(mapName, Assert.Single(objectives).MapName);
    }

    [Fact]
    public void The_Labyrinth_does_not_get_claimed_by_the_shorter_Lab()
    {
        // "Lab" and "The Lab" are both in the list and both are prefixes of "The Labyrinth".
        var objectives = WikiQuestService.ExtractObjectives(
            "==Objectives==\n* Survive and extract from [[The Labyrinth]]\n");

        Assert.Equal("The Labyrinth", Assert.Single(objectives).MapName);
    }

    [Fact]
    public void The_Lab_is_still_normalized_to_Lab()
    {
        var objectives = WikiQuestService.ExtractObjectives(
            "==Objectives==\n* Survive and extract from [[The Lab]]\n");

        Assert.Equal("Lab", Assert.Single(objectives).MapName);
    }

    [Fact]
    public void Streets_of_Tarkov_is_recognised_in_full()
    {
        var objectives = WikiQuestService.ExtractObjectives(
            "==Objectives==\n* Eliminate 10 Scavs on [[Streets of Tarkov]]\n");

        Assert.Equal("Streets of Tarkov", Assert.Single(objectives).MapName);
    }

    #endregion

    private static string Requirements(params string[] bullets) =>
        "{{Infobox quest\n|given by = [[Prapor]]\n}}\n==Requirements==\n" + string.Join("\n", bullets) + "\n==Objectives==\n";
}
