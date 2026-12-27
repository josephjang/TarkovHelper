using TarkovHelper.Models;
using TarkovHelper.Pages;
using TarkovHelper.Services;
using static TarkovHelper.Tests.LoyaltyFixtures;

namespace TarkovHelper.Tests;

/// <summary>
/// The editions that the quest data names. The status walk decides by them whether a quest is
/// barred, and the pane decides by them whether it shows a line. Each edition therefore needs
/// both an ownership rule and a name.
/// </summary>
public sealed class GameEditionTests
{
    public static TheoryData<string, GameEdition, string> Spellings => new()
    {
        { "eod", GameEdition.Eod, "EOD" },
        { "EOD", GameEdition.Eod, "EOD" },
        { "edge_of_darkness", GameEdition.Eod, "EOD" },
        { "Edge_Of_Darkness", GameEdition.Eod, "EOD" },
        { "unheard", GameEdition.Unheard, "Unheard" },
        { "Unheard", GameEdition.Unheard, "Unheard" },
        { "the_unheard", GameEdition.Unheard, "Unheard" },
        { "The_Unheard", GameEdition.Unheard, "Unheard" },
    };

    [Theory]
    [MemberData(nameof(Spellings))]
    public void Each_spelling_has_a_name_and_gates_by_the_ownership_of_its_own_edition(
        string spelling, GameEdition edition, string name)
    {
        Assert.Equal(edition, GameEditions.Parse(spelling));
        Assert.Equal(name, QuestRequirementBadge.EditionName(spelling));

        // The player owns the other edition in one case and only this edition in the other.
        var isEod = edition == GameEdition.Eod;
        var withoutIt = Settings(hasEod: !isEod, hasUnheard: isEod);
        var withIt = Settings(hasEod: isEod, hasUnheard: !isEod);

        var requires = Quest("Prapor");
        requires.RequiredEdition = spelling;
        Assert.False(QuestProgressService.IsRequiredEditionMet(requires, withoutIt));
        Assert.True(QuestProgressService.IsRequiredEditionMet(requires, withIt));

        var bars = Quest("Prapor");
        bars.ExcludedEdition = spelling;
        Assert.True(QuestProgressService.IsExcludedEditionMet(bars, withoutIt));
        Assert.False(QuestProgressService.IsExcludedEditionMet(bars, withIt));
    }

    [Fact]
    public void Every_edition_has_a_spelling_in_the_cases_above()
    {
        // An edition added without a case would leave its name and its ownership rule unchecked.
        var covered = Spellings.Select(row => (GameEdition)row[1]).ToHashSet();

        Assert.Equal(Enum.GetValues<GameEdition>().ToHashSet(), covered);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("collector")]
    public void A_value_that_names_no_known_edition_has_no_name_and_gates_nothing(string? value)
    {
        Assert.Null(GameEditions.Parse(value));
        Assert.Null(QuestRequirementBadge.EditionName(value));

        var task = Quest("Prapor");
        task.RequiredEdition = value;
        task.ExcludedEdition = value;
        Assert.True(QuestProgressService.IsRequiredEditionMet(
            task, Settings(hasEod: false, hasUnheard: false)));
        Assert.True(QuestProgressService.IsExcludedEditionMet(
            task, Settings(hasEod: true, hasUnheard: true)));
    }
}
