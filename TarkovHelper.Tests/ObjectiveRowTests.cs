using System.Windows.Controls;
using System.Windows.Media;
using TarkovHelper.Pages.Components;
using TarkovHelper.Services;
// The test project also references WinForms (for TarkovDBEditor); disambiguate the colliding type.
using Brushes = System.Windows.Media.Brushes;

namespace TarkovHelper.Tests;

/// <summary>
/// The "Optional" badge of an objective (2026-12-27-quest-detail-pane.md, R14). The published data
/// spells the marker in three ways, and the row knew only one of them.
/// </summary>
// Each case joins an STA thread to build the row.
[Collection(SchedulingSensitiveCollection.Name)]
public sealed class ObjectiveRowTests
{
    [Theory]
    [InlineData("(''Optional'') Obtain the keycard", "Obtain the keycard")]
    [InlineData("(Optional) Bring a yellow signal flare into raid", "Bring a yellow signal flare into raid")]
    [InlineData("''(Optional)'' Find 5 xTG-12 antidote injectors in raid", "Find 5 xTG-12 antidote injectors in raid")]
    public void Every_spelling_of_the_marker_becomes_the_badge(string objective, string expected)
    {
        var (badges, text) = Show(objective);

        Assert.Equal(new[] { "선택 사항" }, badges);
        Assert.Equal(expected, text);
    }

    [Theory]
    [InlineData("Optional equipment is in the ''Lab''")]
    [InlineData("Locate the optional extraction")]
    [InlineData("")]
    public void A_text_without_the_marker_gets_no_badge_and_stays_as_it_is(string objective)
    {
        var (badges, text) = Show(objective);

        Assert.Empty(badges);
        Assert.Equal(objective, text);
    }

    private static (string[] Badges, string Text) Show(string objective)
        => StaThread.Run(() =>
        {
            var row = new ObjectiveRow(objective, false, "선택 사항", Brushes.White, Brushes.Gold);
            return (
                row.Children.OfType<Border>().Select(badge => ((TextBlock)badge.Child).Text).ToArray(),
                QuestListFitTests.TextOf(row.Children.OfType<TextBlock>().Single()));
        });
}
