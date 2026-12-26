using TarkovDBEditor.Services;
using After = TarkovDBEditor.Services.ObjectivePositionCarryOver.After;
using Before = TarkovDBEditor.Services.ObjectivePositionCarryOver.Before;
using Outcome = TarkovDBEditor.Services.ObjectivePositionCarryOver.Outcome;

namespace TarkovHelper.Tests;

/// <summary>
/// The rule of <see cref="ObjectivePositionCarryOver"/> when one map has two names, and when two
/// old rows have one place.
/// </summary>
public sealed class ObjectivePositionCarryOverRuleTests
{
    private const string Points = "[{\"x\":1.5,\"y\":0,\"z\":-2}]";

    [Theory]
    [InlineData("The Lab", "Lab")]
    [InlineData("Lab", "The Lab")]
    [InlineData("Factory, The Lab", "Lab, Factory")]
    public void Two_names_of_one_map_are_not_a_map_change(string oldMap, string newMap)
    {
        // The wiki parser stores "Lab" for an objective, and the quest location says "The Lab".
        var same = Assert.Single(ObjectivePositionCarryOver.Decide(
            new[] { new Before(0, "Locate the office", oldMap, Points, null) },
            new[] { new After(0, "Locate the office", newMap) }));
        var reworded = Assert.Single(ObjectivePositionCarryOver.Decide(
            new[] { new Before(0, "Locate the office", oldMap, Points, null) },
            new[] { new After(0, "Locate the office in The Lab", newMap) }));

        Assert.Equal(Outcome.Kept, same.Outcome);
        Assert.Equal(Outcome.Reworded, reworded.Outcome);
    }

    [Theory]
    [InlineData("The Lab", "The Labyrinth")]
    [InlineData("Factory, The Lab", "Lab")]
    [InlineData("The Lab", null)]
    public void Another_set_of_maps_still_drops_the_position(string oldMap, string? newMap)
    {
        var decision = Assert.Single(ObjectivePositionCarryOver.Decide(
            new[] { new Before(0, "Locate the office", oldMap, Points, null) },
            new[] { new After(0, "Locate the office", newMap) }));

        Assert.Equal(Outcome.Dropped, decision.Outcome);
    }

    [Fact]
    public void Old_rows_that_share_a_place_are_followed_only_by_their_text()
    {
        // A row added in the editor's grid starts at place 0, which every quest already has.
        var original = new Before(0, "Locate the ATM", "Customs", Points, null);
        var added = new Before(0, "Row added in the grid", "Customs", "[{\"x\":7,\"y\":0,\"z\":7}]", null);

        foreach (var before in new[] { new[] { original, added }, new[] { added, original } })
        {
            var decisions = ObjectivePositionCarryOver.Decide(
                before, new[] { new After(0, "Locate the ATM", "Customs") });

            Assert.Equal(2, decisions.Count);
            Assert.Equal(Outcome.Kept, Assert.Single(decisions, d => d.From == original).Outcome);
            var dropped = Assert.Single(decisions, d => d.From == added);
            Assert.Equal(Outcome.Dropped, dropped.Outcome);
            Assert.Null(dropped.To);
        }
    }

    [Fact]
    public void A_text_moves_its_position_away_from_a_shared_place()
    {
        var decisions = ObjectivePositionCarryOver.Decide(
            new[]
            {
                new Before(0, "Locate the ATM", "Customs", Points, null),
                new Before(0, "Locate the office", "Customs", Points, null),
            },
            new[] { new After(0, "Locate the office", "Customs"), new After(1, "Locate the ATM", "Customs") });

        Assert.Equal(
            new[] { ("Locate the ATM", Outcome.Moved, 1), ("Locate the office", Outcome.Kept, 0) },
            decisions.Select(d => (d.From.Description, d.Outcome, d.To!.SortOrder)));
    }

    [Theory]
    [InlineData("Locate the ATM", "Locate the office", "Survive the raid")]
    [InlineData("Mark the vehicle", "Mark the vehicle", "Mark the vehicle")]
    public void A_shared_place_gives_no_position_to_an_objective_without_a_text_of_its_own(
        string firstText, string secondText, string newText)
    {
        var decisions = ObjectivePositionCarryOver.Decide(
            new[]
            {
                new Before(0, firstText, "Customs", Points, null),
                new Before(0, secondText, "Customs", Points, null),
            },
            new[] { new After(0, newText, "Customs") });

        Assert.Equal(new[] { Outcome.Dropped, Outcome.Dropped }, decisions.Select(d => d.Outcome));
    }
}
