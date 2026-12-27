using Brush = System.Windows.Media.Brush;
using Colors = System.Windows.Media.Colors;
using SolidColorBrush = System.Windows.Media.SolidColorBrush;
using TarkovHelper.Models;
using TarkovHelper.Pages;
using TarkovHelper.Services;
using TarkovHelper.Services.Settings;
using static TarkovHelper.Tests.LoyaltyFixtures;

namespace TarkovHelper.Tests;

/// <summary>
/// The detail pane's Requirements section, which is one list over every requirement kind rather
/// than a named TextBlock per kind plus a list for the third.
/// <para>
/// Three mechanisms for one concept is what this replaced: the level and Scav karma lines each
/// had their own TextBlock, their own inline if/else deciding text, colour and visibility, and
/// their own "has this requirement" bool feeding a section-visibility condition that grew a term
/// per kind - and the level line carried a third copy of the "met" rule
/// (<c>playerLevel &gt;= reqLevel</c>) that nothing kept in step with the status engine.
/// </para>
/// </summary>
public sealed class QuestRequirementLinesTests
{
    // Two brushes that are only ever compared by reference, so a case says "met" or "unmet"
    // without depending on the theme's actual colours. The palette the page builds from App.xaml
    // is RequirementLineBrushes.FromResources; these stand in for it.
    private static readonly Brush Met = new SolidColorBrush(Colors.White);
    private static readonly Brush Unmet = new SolidColorBrush(Colors.Red);
    private static readonly RequirementLineBrushes Palette = new(Met, Unmet);

    private static readonly LocalizationService English =
        TestLocalization.WithLanguage(AppLanguage.EN);

    private static List<RequirementLineViewModel> LinesFor(
        TarkovTask task, ProfileSettingsSnapshot settings)
        => RequirementLineViewModel.BuildFor(
            task, settings, English, requirement => requirement.TraderName, Palette);

    private static string[] TextsFor(TarkovTask task, ProfileSettingsSnapshot settings)
        => LinesFor(task, settings).Select(line => line.DisplayText).ToArray();

    [Fact]
    public void A_quest_with_no_requirement_of_these_kinds_produces_no_lines()
    {
        // What collapses the section: the count, not a condition with a term per kind.
        Assert.Empty(LinesFor(Quest("Prapor"), Settings()));
    }

    [Fact]
    public void A_level_requirement_of_zero_is_not_a_line()
    {
        // The published data uses 0 for "no level requirement", and the status engine treats it
        // as met. A line saying "Level 0" would be noise in the met colour.
        var task = Quest("Prapor");
        task.RequiredLevel = 0;

        Assert.Empty(LinesFor(task, Settings()));
    }

    [Fact]
    public void Each_kind_gets_a_line_showing_the_requirement_against_the_entered_value()
    {
        var task = Quest("Prapor", (Prapor, "Prapor", 3));
        task.RequiredLevel = 20;
        task.RequiredScavKarma = 2.0;

        Assert.Equal(
            new[]
            {
                "Level 20 (Current: 15)",
                "Scav Karma ≥ 2 (Current: 1)",
                "Prapor LL3 (Current: 1)",
            },
            TextsFor(task, Settings(playerLevel: 15, scavRep: 1.0)));
    }

    // The edition, the prestige level and the faction make a quest Unavailable, and the pane had
    // no line for them: a player without the EOD edition read one met line on Airmail, the level.

    [Theory]
    [InlineData("EOD", false, false, false)]
    [InlineData("EOD", true, false, true)]
    [InlineData("edge_of_darkness", false, true, false)]
    [InlineData("Unheard", false, true, true)]
    [InlineData("the_unheard", true, false, false)]
    public void A_required_edition_is_a_line_and_it_is_met_when_the_account_owns_that_edition(
        string edition, bool hasEod, bool hasUnheard, bool met)
    {
        var task = Quest("Prapor");
        task.RequiredEdition = edition;

        var line = LinesFor(task, Settings(hasEod: hasEod, hasUnheard: hasUnheard)).Single();

        var name = edition is "EOD" or "edge_of_darkness" ? "EOD" : "Unheard";
        Assert.Equal($"Edition: {name}", line.DisplayText);
        Assert.Equal(met ? Met : Unmet, line.Foreground);
    }

    [Theory]
    [InlineData("Unheard", false, true)]
    [InlineData("Unheard", true, false)]
    public void An_excluded_edition_is_a_line_and_it_is_met_when_the_account_does_not_own_it(
        string edition, bool hasUnheard, bool met)
    {
        var task = Quest("Prapor");
        task.ExcludedEdition = edition;

        // The EOD edition beside it changes nothing: the two editions are independent.
        var line = LinesFor(task, Settings(hasEod: true, hasUnheard: hasUnheard)).Single();

        Assert.Equal("Not for the Unheard edition", line.DisplayText);
        Assert.Equal(met ? Met : Unmet, line.Foreground);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, false)]
    [InlineData(2, true)]
    [InlineData(3, true)]
    public void A_prestige_level_is_a_line_with_the_entered_level_beside_it(int entered, bool met)
    {
        var task = Quest("Prapor");
        task.RequiredPrestigeLevel = 2;

        var line = LinesFor(task, Settings(prestige: entered)).Single();

        Assert.Equal($"Prestige 2 (Current: {entered})", line.DisplayText);
        Assert.Equal(met ? Met : Unmet, line.Foreground);
    }

    [Theory]
    [InlineData("Bear", "BEAR", "bear", true)]
    [InlineData("Bear", "BEAR", "usec", false)]
    [InlineData("Usec", "USEC", "usec", true)]
    [InlineData("Usec", "USEC", "bear", false)]
    public void A_faction_is_a_line_named_as_the_game_writes_it(
        string faction, string name, string player, bool met)
    {
        var task = Quest("Prapor");
        task.Faction = faction;

        var line = LinesFor(task, Settings(faction: player)).Single();

        Assert.Equal($"Faction: {name}", line.DisplayText);
        Assert.Equal(met ? Met : Unmet, line.Foreground);
    }

    [Fact]
    public void A_value_that_gates_nothing_is_not_a_line()
    {
        // The status engine lets a quest with an edition it does not know through, and treats a
        // prestige level of zero as met. A line about either would name a condition that holds
        // nothing.
        var task = Quest("Prapor");
        task.RequiredEdition = "collector";
        task.ExcludedEdition = "";
        task.RequiredPrestigeLevel = 0;
        task.Faction = "";

        Assert.Empty(LinesFor(task, Settings()));
    }

    [Fact]
    public void The_edition_prestige_and_faction_lines_have_their_own_words_in_each_language()
    {
        var task = Quest("Prapor");
        task.RequiredEdition = "EOD";
        task.ExcludedEdition = "Unheard";
        task.RequiredPrestigeLevel = 2;
        task.Faction = "Bear";

        string[] LinesIn(AppLanguage language) => RequirementLineViewModel.BuildFor(
                task, Settings(), TestLocalization.WithLanguage(language),
                requirement => requirement.TraderName, Palette)
            .Select(line => line.DisplayText).ToArray();

        Assert.Equal(
            new[]
            {
                "Edition: EOD", "Not for the Unheard edition", "Prestige 2 (Current: 0)",
                "Faction: BEAR",
            },
            LinesIn(AppLanguage.EN));
        Assert.Equal(
            new[]
            {
                "에디션: EOD", "Unheard 에디션은 진행할 수 없음", "프레스티지 2 (현재: 0)", "진영: BEAR",
            },
            LinesIn(AppLanguage.KO));
        Assert.Equal(
            new[]
            {
                "エディション: EOD", "Unheardエディションは対象外", "プレステージ 2 (現在: 0)", "陣営: BEAR",
            },
            LinesIn(AppLanguage.JA));
    }

    /// <summary>
    /// The first unmet line is the condition the status walk stops at, for every condition that
    /// has a line. The quest carries all of them and the player meets none. Each step then meets
    /// the condition that the walk named, and the first unmet line must move down with it.
    /// </summary>
    [Fact]
    public void The_first_unmet_line_is_always_the_condition_the_status_walk_names()
    {
        var task = Quest("Prapor", (Prapor, "Prapor", 3));
        task.RequiredEdition = "EOD";
        task.ExcludedEdition = "Unheard";
        task.RequiredPrestigeLevel = 2;
        task.Faction = "Bear";
        task.RequiredLevel = 20;
        task.RequiredScavKarma = 2.0;

        var service = ProgressServiceHarness.Create(
            new ProgressStoreFake(), AppProfile.PvpSeason, task);
        var steps = new (ProfileSettingsSnapshot Settings, QuestGate Gate, string? FirstUnmet)[]
        {
            (Settings(15, 1.0, "usec", false, true, 0), QuestGate.RequiredEdition, "Edition: EOD"),
            (Settings(15, 1.0, "usec", true, true, 0),
                QuestGate.ExcludedEdition, "Not for the Unheard edition"),
            (Settings(15, 1.0, "usec", true, false, 0),
                QuestGate.PrestigeLevel, "Prestige 2 (Current: 0)"),
            (Settings(15, 1.0, "usec", true, false, 2), QuestGate.Faction, "Faction: BEAR"),
            (Settings(15, 1.0, "bear", true, false, 2),
                QuestGate.PlayerLevel, "Level 20 (Current: 15)"),
            (Settings(20, 1.0, "bear", true, false, 2),
                QuestGate.ScavKarma, "Scav Karma ≥ 2 (Current: 1)"),
            (Settings(20, 2.0, "bear", true, false, 2),
                QuestGate.TraderLoyalty, "Prapor LL3 (Current: 1)"),
            (Settings(20, 2.0, "bear", true, false, 2, (Prapor, 3)), QuestGate.None, null),
        };

        foreach (var step in steps)
        {
            service.GetStatus(task, service.Snapshot, step.Settings, out var gate);

            Assert.Equal(step.Gate, gate);
            Assert.Equal(
                step.FirstUnmet,
                LinesFor(task, step.Settings)
                    .FirstOrDefault(line => line.Foreground == Unmet)?.DisplayText);
        }
    }

    [Fact]
    public void The_lines_come_in_the_badges_precedence_order()
    {
        // Level, then karma, then the loyalty rows: the badge names the first unmet gate in that
        // same order, so the first unmet LINE is the one the badge is talking about. Emitted in
        // any other order the pane would open on a requirement the player does not have to clear
        // next.
        var task = Quest("Prapor", (Prapor, "Prapor", 3));
        task.RequiredLevel = 40;
        task.RequiredScavKarma = 4.0;

        var lines = LinesFor(task, Settings(playerLevel: 15, scavRep: 1.0));
        var firstUnmet = lines.First(line => line.Foreground == Unmet);

        Assert.Equal("Level 40 (Current: 15)", firstUnmet.DisplayText);
        Assert.Equal(
            "Lv.40",
            QuestRequirementBadge.For(
                QuestGate.PlayerLevel, task, Settings(playerLevel: 15, scavRep: 1.0),
                requirement => requirement.TraderName));
    }

    [Fact]
    public void A_met_requirement_is_told_from_an_unmet_one_by_its_colour_alone()
    {
        // The lines do NOT reshuffle as values are entered, so the colour is the only thing
        // saying which one is still holding the quest.
        var task = Quest("Prapor", (Prapor, "Prapor", 3));
        task.RequiredLevel = 20;

        var lines = LinesFor(task, Settings(playerLevel: 20));

        Assert.Equal(new[] { Met, Unmet }, lines.Select(line => line.Foreground).ToArray());
    }

    [Fact]
    public void The_level_lines_met_colour_follows_the_status_engine_rather_than_its_own_rule()
    {
        // The boundary the inline copy got right and had no test for: at exactly the required
        // level the quest is available, so the line is met.
        var task = Quest("Prapor");
        task.RequiredLevel = 20;

        Assert.Equal(Unmet, LinesFor(task, Settings(playerLevel: 19)).Single().Foreground);
        Assert.Equal(Met, LinesFor(task, Settings(playerLevel: 20)).Single().Foreground);
        Assert.Equal(Met, LinesFor(task, Settings(playerLevel: 21)).Single().Foreground);
    }

    [Fact]
    public void A_negative_karma_requirement_reads_as_an_upper_bound()
    {
        // A "bad karma" quest wants a rep at MOST the value, which is the one place the
        // comparison symbol is not the default one.
        var task = Quest("Prapor");
        task.RequiredScavKarma = -3.0;

        Assert.Equal(
            "Scav Karma ≤ -3 (Current: 1)", TextsFor(task, Settings(scavRep: 1.0)).Single());
        Assert.Equal(Unmet, LinesFor(task, Settings(scavRep: 1.0)).Single().Foreground);
        Assert.Equal(Met, LinesFor(task, Settings(scavRep: -4.0)).Single().Foreground);
    }

    [Fact]
    public void Every_trader_the_quest_names_gets_its_own_line_in_the_order_the_quest_carries_them()
    {
        // Giver first, then the game's trader order, established once at load by
        // QuestDbService.SortIntoBadgeOrder - here from rows arriving in the opposite order.
        var task = Quest("Jaeger", (Prapor, "Prapor", 3), (Jaeger, "Jaeger", 2));

        Assert.Equal(
            new[] { "Jaeger LL2 (Current: 4)", "Prapor LL3 (Current: 1)" },
            TextsFor(task, Settings(loyalty: (Jaeger, 4))));

        // ...and the order holds although the first line is now the MET one, so the badge names
        // the second: the list must not reorder itself around what the player has entered.
        var lines = LinesFor(task, Settings(loyalty: (Jaeger, 4)));
        Assert.Equal(Met, lines[0].Foreground);
        Assert.Equal(Unmet, lines[1].Foreground);
    }

    [Fact]
    public void The_trader_name_comes_from_the_resolver_it_is_given()
    {
        // The page passes the localization service's resolver, so a Korean UI shows the Korean
        // name on the line as well as on the badge.
        var lines = RequirementLineViewModel.BuildFor(
            Quest("Prapor", (Prapor, "Prapor", 2)), Settings(),
            TestLocalization.WithLanguage(AppLanguage.KO), _ => "프라파", Palette);

        Assert.Equal("프라파 LL2 (현재: 1)", lines.Single().DisplayText);
    }
}
