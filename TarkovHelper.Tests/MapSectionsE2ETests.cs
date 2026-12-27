using System.IO;
using System.Windows.Automation;
using Microsoft.Data.Sqlite;
using TarkovHelper.Models;
using TarkovHelper.Models.Map;
using TarkovHelper.Pages;
using TarkovHelper.Pages.Map;
using TarkovHelper.Services;

namespace TarkovHelper.Tests;

/// <summary>
/// End-to-end coverage for the section chips of the map's quest drawer
/// (2026-12-26-quest-loyalty-sections.requirements.md, R5, R15, R21): the chips, the drawer and
/// the markers follow progress, the map, the marker switch and the profile. The rules behind the
/// numbers are in <see cref="MapSectionsTests"/>; here the page has to call them at the right time.
/// </summary>
[Collection("E2E")]
[Trait("Category", "E2E")]
public sealed class MapSectionsE2ETests : E2ETestBase
{
    private const string SelectionSetting = "map.selectedSections";
    private const string DrawerList = "QuestObjectivesList";
    private const string DrawerScroll = "QuestObjectivesScroll";

    private static MapConfig Map(string key) => MapSectionsTests.Maps.Single(map => map.Key == key);

    /// <summary>A quiet config dir (<see cref="E2ETestBase.NewQuietConfigDir"/>) with a map to open.</summary>
    private string NewQuietConfigDir(string mapKey)
    {
        var configDir = base.NewQuietConfigDir();
        E2EDb.SeedSetting(configDir, "map.lastSelectedMap", mapKey);
        return configDir;
    }

    private static string ChipId(LoyaltySection section) => MapSectionChip.AutomationIdOf(section);

    /// <summary>Opens the Map tab and waits until the chips count the quests of a loaded map.</summary>
    private static void OpenMap(AppDriver app)
    {
        app.SelectTab("TabMap", DrawerList);
        WaitUntil(() => LoyaltySections.InOrder.Any(section => CountOf(app, section) > 0),
            "a chip to count a quest");
    }

    /// <summary>The number on a chip, which its accessible name ends with, or -1 without the chip.</summary>
    private static int CountOf(AppDriver app, LoyaltySection section)
        => app.TryGetName(ChipId(section))?.Split(' ')[^1] is { } count ? int.Parse(count) : -1;

    private static int[] Counts(AppDriver app)
        => LoyaltySections.InOrder.Select(section => CountOf(app, section)).ToArray();

    private static LoyaltySection BusiestSection(AppDriver app)
        => LoyaltySections.InOrder.MaxBy(section => CountOf(app, section));

    /// <summary>The drawer's progress count: the done and the total map objectives.</summary>
    private static (int Done, int Total) Progress(AppDriver app)
    {
        var parts = app.GetElementText("TxtMapProgressCount").Split('/');
        return (int.Parse(parts[0]), int.Parse(parts[1]));
    }

    /// <summary>R21, R22: a check mark in the open drawer changes the chip and the progress count.</summary>
    [E2EFact]
    public void Completing_an_objective_in_the_drawer_changes_the_chip()
    {
        using var app = LaunchMaximized(NewQuietConfigDir("Customs"));
        OpenMap(app);

        var section = BusiestSection(app);
        var quests = CountOf(app, section);
        var all = Progress(app).Total;
        app.ToggleElement(ChipId(section));
        WaitUntil(() => Progress(app).Total < all, "the progress count to cover the selected section only");
        var selected = Progress(app);

        // A quest with one objective on this map: done with it, the quest has nothing left here.
        var rows = app.GetTextsAndCheckBoxes(DrawerList);
        var header = rows.TakeWhile(row => row.Current.Name != "0/1").Count();
        Assert.True(header < rows.Count, "the drawer lists no quest with a single objective on this map");
        var checkBox = rows.Skip(header).First(row => row.Current.ControlType == ControlType.CheckBox);
        ((TogglePattern)checkBox.GetCurrentPattern(TogglePattern.Pattern)).Toggle();

        WaitUntil(() => CountOf(app, section) == quests - 1, $"the {section} chip to drop to {quests - 1}");
        Assert.Equal((selected.Done + 1, selected.Total), Progress(app));
    }

    /// <summary>
    /// R15 and R21: one selection for all maps, which survives a restart. The chips count the map
    /// that is selected while the markers are switched off, and the switch draws the markers of
    /// that map.
    /// </summary>
    [E2EFact]
    public void The_chips_follow_the_map_while_the_markers_are_off_and_keep_the_selection()
    {
        var configDir = NewQuietConfigDir("Customs");
        LoyaltySection section;
        int[] customs;

        using (var app = LaunchMaximized(configDir))
        {
            OpenMap(app);
            customs = Counts(app);
            section = BusiestSection(app);
            app.ToggleElement(ChipId(section));

            app.SelectComboItem("CmbMapSelect", Map("Reserve").DisplayName);
            WaitUntil(() => !Counts(app).SequenceEqual(customs), "the chips to count the quests of Reserve");
            Assert.True(app.GetToggleState(ChipId(section)), "a map change must not clear the selection");

            app.ToggleElement("ChkShowQuestMarkers");
            app.SelectComboItem("CmbMapSelect", Map("Customs").DisplayName);
            WaitUntil(() => Counts(app).SequenceEqual(customs),
                "the chips to count the quests of Customs with the markers off");

            // The status line names the map whose markers were drawn last.
            const string drawn = "active objectives for Customs";
            Assert.DoesNotContain(drawn, app.GetElementText("TxtStatus"), StringComparison.Ordinal);
            app.ToggleElement("ChkShowQuestMarkers");
            WaitUntil(() => app.GetElementText("TxtStatus").EndsWith(drawn, StringComparison.Ordinal),
                "the switch to draw the markers of Customs");
            app.CloseAndWaitForExit();
        }

        Assert.Equal(section.ToString(), E2EDb.ReadSetting(configDir, SelectionSetting));

        using var restarted = LaunchMaximized(configDir);
        OpenMap(restarted);
        Assert.Equal(customs, Counts(restarted));
        Assert.True(restarted.GetToggleState(ChipId(section)), "the selection must survive a restart");
    }

    /// <summary>
    /// R21: a profile value that decides a quest's status changes the chips while the Map tab is
    /// open. The user did not start that refresh, so the drawer stays where it was scrolled to and
    /// does not go back to the selected objective.
    /// </summary>
    [E2EFact]
    public void A_higher_player_level_changes_the_chips_and_leaves_the_drawer_where_it_was()
    {
        var (section, minLevel, mapName) = E2EQuestData.FindLevelLockedMapQuest();
        var configDir = NewQuietConfigDir(MapSectionsTests.Maps.Single(map => map.MatchesMapName(mapName)).Key);
        E2EDb.SeedProfileSetting(
            configDir, ProfileService.PvpProfileId, SettingsService.KeyPlayerLevel, (minLevel - 1).ToString());
        foreach (var traderId in E2EQuestData.LoyaltyTraderIds())
        {
            E2EDb.SeedProfileSetting(
                configDir, ProfileService.PvpProfileId, SettingsService.TraderLoyaltyKey(traderId),
                SettingsService.MaxTraderLoyaltyLevel.ToString());
        }

        using var app = LaunchMaximized(configDir);
        OpenMap(app);
        var before = CountOf(app, section);

        // The first quest of the drawer, whose click also selects its first objective's marker.
        var rows = app.GetTextsAndCheckBoxes(DrawerList);
        app.ClickElement(rows.SkipWhile(row => row.Current.ControlType != ControlType.CheckBox).Skip(1).First());
        app.SetScrollPercent(DrawerScroll, 60);

        app.InvokeElement("BtnProfile");
        app.WaitForElementVisibility("BtnLevelUp", visible: true);
        app.InvokeElement("BtnLevelUp");

        WaitUntil(() => CountOf(app, section) > before, $"the {section} chip to count the quest of level {minLevel}");
        Assert.InRange(app.GetScrollPercent(DrawerScroll), 40, 80);
    }

    /// <summary>
    /// A click on an objective centers the map on it, also on a map whose published name is not its
    /// key ("Streets of Tarkov" is the key "StreetsOfTarkov"). The app saves the view when it
    /// closes, so a map that did not move leaves the seeded position here.
    /// </summary>
    [E2EFact]
    public void A_click_on_an_objective_centers_a_map_with_another_published_name()
    {
        foreach (var mapKey in new[] { "StreetsOfTarkov", "GroundZero" })
        {
            var configDir = NewQuietConfigDir(mapKey);
            E2EDb.SeedSetting(configDir, "map.lastZoomLevel", "1.5");
            E2EDb.SeedSetting(configDir, "map.lastTranslateX", "-251");
            E2EDb.SeedSetting(configDir, "map.lastTranslateY", "41");
            E2EDb.SeedProfileSetting(
                configDir, ProfileService.PvpProfileId, SettingsService.KeyPlayerLevel, "30");

            using var app = LaunchMaximized(configDir);
            OpenMap(app);
            var rows = app.GetTextsAndCheckBoxes(DrawerList);
            app.ClickElement(rows.SkipWhile(row => row.Current.ControlType != ControlType.CheckBox).Skip(1).First());
            app.CloseAndWaitForExit();

            var view = (E2EDb.ReadSetting(configDir, "map.lastTranslateX"), E2EDb.ReadSetting(configDir, "map.lastTranslateY"));
            Assert.True(view != ("-251", "41"), $"the click did not move the map {mapKey}");
        }
    }

    /// <summary>
    /// R5: a database without the column. The grouping switch, the headers and the chips are gone,
    /// and the stored selection limits nothing and stays for later.
    /// </summary>
    [E2EFact]
    public void A_database_without_sections_shows_the_flat_list_and_the_whole_map()
    {
        var build = Path.Combine(NewConfigDir(), "app");
        CopyDirectory(Path.GetDirectoryName(AppUnderTest.DllPath!)!, build);
        using (var connection = new SqliteConnection($"Data Source={Path.Combine(build, "Assets", "tarkov_data.db")}"))
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "ALTER TABLE Quests DROP COLUMN LoyaltySection";
            command.ExecuteNonQuery();
        }
        SqliteConnection.ClearAllPools();

        var configDir = NewQuietConfigDir("Customs");
        E2EDb.SeedSetting(configDir, SelectionSetting, nameof(LoyaltySection.LL4));

        using (var app = AppDriver.Launch(Path.Combine(build, "TarkovHelper.dll"), configDir))
        {
            app.SelectTab("TabQuests", "LstQuests");
            QuestTabDriver.SelectStatusChip(app, "All");
            WaitUntil(() => app.GetListItemCount("LstQuests") > 0, "the quest list to fill");
            Assert.False(app.IsElementVisible("ChkGroupBySection"));
            foreach (var section in LoyaltySections.InOrder)
                Assert.Null(app.TryGetName(QuestSectionHeader.AutomationIdOf(section)));

            app.SelectTab("TabMap", DrawerList);
            WaitUntil(() => Progress(app).Total > 0, "the drawer to count every objective of the map");
            Assert.All(LoyaltySections.InOrder, section => Assert.False(app.IsElementVisible(ChipId(section))));
            Assert.False(app.IsElementVisible("TxtSectionHint"));
            app.CloseAndWaitForExit();
        }

        Assert.Equal(nameof(LoyaltySection.LL4), E2EDb.ReadSetting(configDir, SelectionSetting));
    }
}
