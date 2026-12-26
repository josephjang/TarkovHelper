using System.IO;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using TarkovDBEditor.Services;
using After = TarkovDBEditor.Services.ObjectivePositionCarryOver.After;
using Before = TarkovDBEditor.Services.ObjectivePositionCarryOver.Before;
using Outcome = TarkovDBEditor.Services.ObjectivePositionCarryOver.Outcome;

namespace TarkovHelper.Tests;

/// <summary>
/// Which objective a hand-entered map position belongs to after the wiki edited the list.
/// <para>
/// The refresh used to keep a position at its place in the list. One inserted line then put
/// every later marker of the quest on the wrong objective, with nothing in the run to say so.
/// </para>
/// </summary>
public sealed class ObjectivePositionCarryOverTests
{
    #region The rule

    [Fact]
    public void An_unchanged_objective_keeps_its_position()
    {
        AssertDecisions(
            new[] { Old(0, "Locate the ATM") },
            new[] { New(0, "Locate the ATM") },
            (Outcome.Kept, 0, 0));
    }

    [Fact]
    public void A_position_moves_with_the_text_of_its_objective()
    {
        // The wiki inserted a line at the top, so every later objective moved one place down.
        AssertDecisions(
            new[] { Old(0, "Locate the first ATM"), Old(1, "Locate the second ATM") },
            new[] { New(0, "Survive the raid"), New(1, "Locate the first ATM"), New(2, "Locate the second ATM") },
            (Outcome.Moved, 0, 1),
            (Outcome.Moved, 1, 2));
    }

    [Fact]
    public void Case_and_spacing_are_not_a_new_text()
    {
        AssertDecisions(
            new[] { Old(0, "Locate the  ATM ") },
            new[] { New(0, "Something else"), New(1, "locate the atm") },
            (Outcome.Moved, 0, 1));
    }

    [Fact]
    public void A_new_wording_at_the_same_place_keeps_the_position_and_is_reported()
    {
        AssertDecisions(
            new[] { Old(0, "Locate the ATM") },
            new[] { New(0, "Find the ATM near the mall") },
            (Outcome.Reworded, 0, 0));
    }

    [Fact]
    public void A_new_line_does_not_take_the_position_of_an_objective_further_down()
    {
        AssertDecisions(
            new[] { Old(0, "Locate the ATM") },
            new[] { New(0, "Survive the raid"), New(1, "Locate the ATM") },
            (Outcome.Moved, 0, 1));
    }

    [Fact]
    public void A_position_whose_objective_left_the_list_is_dropped()
    {
        AssertDecisions(
            new[] { Old(0, "Survive the raid", points: null), Old(1, "Locate the ATM") },
            new[] { New(0, "Survive the raid") },
            (Outcome.Dropped, 1, null));
    }

    [Theory]
    [InlineData("Locate the ATM")]
    [InlineData("Find the ATM")]
    public void A_position_is_dropped_when_its_objective_is_on_another_map(string newText)
    {
        AssertDecisions(
            new[] { Old(0, "Locate the ATM", map: "Streets of Tarkov") },
            new[] { New(0, newText, map: "Lighthouse") },
            (Outcome.Dropped, 0, 0));
    }

    [Fact]
    public void The_order_of_several_maps_is_not_a_map_change()
    {
        AssertDecisions(
            new[] { Old(0, "Locate the ATM", map: "Woods, Customs") },
            new[] { New(0, "Locate the ATM", map: "Customs,woods") },
            (Outcome.Kept, 0, 0));
    }

    [Fact]
    public void A_repeated_text_keeps_its_position_only_at_an_unchanged_place()
    {
        // Metal Birds has the same line for each vehicle. Nothing says which one moved.
        AssertDecisions(
            new[] { Old(0, "Mark the vehicle"), Old(1, "Mark the vehicle"), Old(2, "Mark the vehicle") },
            new[] { New(0, "Mark the vehicle"), New(1, "Survive the raid"), New(2, "Mark the vehicle"), New(3, "Mark the vehicle") },
            (Outcome.Kept, 0, 0),
            (Outcome.Dropped, 1, null),
            (Outcome.Kept, 2, 2));
    }

    [Fact]
    public void A_text_that_becomes_repeated_is_not_followed_to_a_new_place()
    {
        AssertDecisions(
            new[] { Old(0, "Mark the vehicle") },
            new[] { New(0, "Survive the raid"), New(1, "Mark the vehicle"), New(2, "Mark the vehicle") },
            (Outcome.Dropped, 0, null));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("[]")]
    public void An_objective_without_a_position_needs_no_decision(string? points)
    {
        Assert.Empty(ObjectivePositionCarryOver.Decide(
            new[] { Old(0, "Locate the ATM", points: points) },
            new[] { New(0, "Locate the ATM") }));
    }

    #endregion

    #region The refresh

    private const string PraporId = "54cb50c76803fa8b248b4571";
    private const string QuestId = "5c0be13186f7746309d759c8";
    private const string AreaPoints = "[{\"x\":1.5,\"y\":0,\"z\":-2}]";
    private const string OptionalPoints = "[{\"x\":9,\"y\":0,\"z\":9}]";

    [Fact]
    public async Task A_refresh_moves_both_kinds_of_position_and_clears_the_old_place()
    {
        using var fixture = Fixture("Customs", "* Locate the [[ATM]]");
        Assert.True((await fixture.RefreshAsync()).Success);
        SetPositions(fixture);

        fixture.WithWikiPages(("Stirrup", Page("Customs", "* Survive the raid", "* Locate the [[ATM]]")));
        var second = await fixture.RefreshAsync();
        Assert.True(second.Success, second.ErrorMessage);

        Assert.Equal(new[] { "|", $"{AreaPoints}|{OptionalPoints}" }, Positions(fixture));
        Assert.Contains("[POSITION Moved] Stirrup", File.ReadAllText(second.LogPath!));
        Assert.Contains("Map positions: 0 kept, 1 moved, 0 reworded, 0 dropped", fixture.ProgressMessages);
    }

    [Fact]
    public async Task A_refresh_compares_the_quest_location_when_the_objective_names_no_map()
    {
        // The old location is overwritten by the same run, before the objectives are written.
        using var fixture = Fixture("Customs", "* Locate the [[ATM]]");
        Assert.True((await fixture.RefreshAsync()).Success);
        SetPositions(fixture);

        fixture.WithWikiPages(("Stirrup", Page("Woods", "* Locate the [[ATM]]")));
        var second = await fixture.RefreshAsync();
        Assert.True(second.Success, second.ErrorMessage);

        Assert.Equal(new[] { "|" }, Positions(fixture));
        Assert.Contains("[POSITION Dropped] Stirrup", File.ReadAllText(second.LogPath!));
    }

    private static RefreshPipelineFixture Fixture(string location, params string[] objectives) =>
        new RefreshPipelineFixture()
            .WithWikiPages(("Stirrup", Page(location, objectives)))
            .WithTasks(RefreshPipelineFixture.Task(QuestId, "Stirrup"))
            .WithTraders((PraporId, "Prapor"))
            .WithDatabase(("Stirrup", QuestId));

    private static string Page(string location, params string[] objectives) =>
        "{{Infobox quest\n|given by = [[Prapor]]\n|location = [[" + location + "]]\n}}\n"
        + "==Objectives==\n" + string.Join("\n", objectives) + "\n";

    private static void SetPositions(RefreshPipelineFixture fixture)
    {
        using (var connection = new SqliteConnection($"Data Source={fixture.DatabasePath}"))
        {
            connection.Open();
            using var cmd = new SqliteCommand(
                "UPDATE QuestObjectives SET LocationPoints = @Area, OptionalPoints = @Optional", connection);
            cmd.Parameters.AddWithValue("@Area", AreaPoints);
            cmd.Parameters.AddWithValue("@Optional", OptionalPoints);
            Assert.Equal(1, cmd.ExecuteNonQuery());
        }

        SqliteConnection.ClearAllPools();
    }

    private static string[] Positions(RefreshPipelineFixture fixture) =>
        fixture.Query("SELECT LocationPoints, OptionalPoints FROM QuestObjectives ORDER BY SortOrder")
            .Select(r => $"{r[0]}|{r[1]}")
            .ToArray();

    #endregion

    private static Before Old(int place, string text, string? map = "Customs", string? points = AreaPoints) =>
        new(place, text, map, points, null);

    private static After New(int place, string text, string? map = "Customs") => new(place, text, map);

    private static void AssertDecisions(
        Before[] before, After[] after, params (Outcome Outcome, int From, int? To)[] expected) =>
        Assert.Equal(
            expected,
            ObjectivePositionCarryOver.Decide(before, after)
                .Select(d => (d.Outcome, d.From.SortOrder, d.To?.SortOrder))
                .ToArray());
}
