using TarkovDBEditor.Services;
using After = TarkovDBEditor.Services.ObjectivePositionCarryOver.After;
using Before = TarkovDBEditor.Services.ObjectivePositionCarryOver.Before;
using Outcome = TarkovDBEditor.Services.ObjectivePositionCarryOver.Outcome;

namespace TarkovHelper.Tests;

/// <summary>
/// The rule of <see cref="ObjectivePositionCarryOver"/> on rows that name one thing in two ways.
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
}
