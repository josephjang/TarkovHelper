using TarkovHelper.Models;
using TarkovHelper.Pages;

namespace TarkovHelper.Tests;

/// <summary>
/// End-to-end coverage for the sections of the quest list
/// (2026-12-26-quest-loyalty-sections.requirements.md, R10 to R12): what stays collapsed, and
/// what expands a section. The unit suites cover the rows, their order and their numbers. A
/// selection, a scroll into view and a stored setting are real in the running app only.
/// <para>
/// A header and the rows below it are items of one list, so a section's header is found by its
/// button (<see cref="QuestSectionHeader.AutomationIdOf"/>) and never by its position.
/// </para>
/// </summary>
[Collection("E2E")]
[Trait("Category", "E2E")]
public sealed class QuestSectionsE2ETests : E2ETestBase
{
    private const string CollapsedSetting = "questList.collapsedSections";
    private const string GroupingSetting = "questList.groupBySection";

    /// <summary>
    /// A quiet config dir with these sections collapsed. The base qualifier is required: without
    /// it, a call with no arguments is a call of this method.
    /// </summary>
    private string NewQuietConfigDir(params LoyaltySection[] collapsed)
    {
        var configDir = base.NewQuietConfigDir();
        E2EDb.SeedSetting(configDir, CollapsedSetting, LoyaltySections.FormatSet(collapsed.ToHashSet()));
        return configDir;
    }

    private static void WaitForSection(AppDriver app, LoyaltySection section, bool expanded)
        => WaitUntil(
            () => app.TryGetExpanded(QuestSectionHeader.AutomationIdOf(section)) == expanded,
            $"the {section} header to report {(expanded ? "expanded" : "collapsed")}");

    /// <summary>
    /// Clicks the header of a section. The list creates only the rows near its viewport, so the
    /// header has to be in view: at the top of the list, or next to the only quest of a search.
    /// </summary>
    private static void ClickHeader(AppDriver app, LoyaltySection section)
        => app.InvokeElement(QuestSectionHeader.AutomationIdOf(section));

    private static HashSet<LoyaltySection> StoredCollapsed(string configDir)
        => LoyaltySections.ParseSet(E2EDb.ReadSetting(configDir, CollapsedSetting)).ToHashSet();

    /// <summary>Opens a quest whose section is expanded: the row below the only header.</summary>
    private static void OpenQuest(AppDriver app, string questName, string statusFilter)
    {
        app.SelectTab("TabQuests", "LstQuests");
        QuestTabDriver.SelectStatusChip(app, statusFilter);
        app.SetTextBoxValue("TxtSearch", questName);
        WaitUntil(() => app.GetListItemCount("LstQuests") == 2,
            $"the list to hold one header and '{questName}'");
        app.SelectListItemAt("LstQuests", 1);
        WaitForDetail(app, questName);
    }

    private static void WaitForDetail(AppDriver app, string questName)
        => WaitUntil(() => app.TryGetName("TxtDetailName") == questName, $"the detail pane to show '{questName}'");

    /// <summary>R10 and R11: a collapse and the switch take effect at once and survive a restart.</summary>
    [E2EFact]
    public void A_collapsed_section_and_the_grouping_switch_survive_a_restart()
    {
        var configDir = NewQuietConfigDir();

        using (var app = LaunchMaximized(configDir))
        {
            app.SelectTab("TabQuests", "LstQuests");
            QuestTabDriver.SelectStatusChip(app, "All");
            WaitForSection(app, LoyaltySection.LL1, expanded: true);

            // The header is an item of the list that a click cannot select.
            ClickHeader(app, LoyaltySection.LL1);
            WaitForSection(app, LoyaltySection.LL1, expanded: false);
            Assert.False(app.ListHasSelection("LstQuests"));
            // Its rows are gone: the next section starts right below it.
            WaitForSection(app, LoyaltySection.LL2, expanded: true);
            app.CloseAndWaitForExit();
        }

        Assert.Equal(new[] { LoyaltySection.LL1 }, StoredCollapsed(configDir));

        using (var app = LaunchMaximized(configDir))
        {
            app.SelectTab("TabQuests", "LstQuests");
            QuestTabDriver.SelectStatusChip(app, "All");
            WaitForSection(app, LoyaltySection.LL1, expanded: false);

            app.ToggleElement("ChkGroupBySection");
            WaitUntil(() => app.TryGetName(QuestSectionHeader.AutomationIdOf(LoyaltySection.LL1)) == null,
                "the headers to leave the flat list");
            app.SelectListItemAt("LstQuests", 0);
            app.WaitForListSelection("LstQuests", hasSelection: true);
            app.CloseAndWaitForExit();
        }

        Assert.Equal("False", E2EDb.ReadSetting(configDir, GroupingSetting));
        Assert.Equal(new[] { LoyaltySection.LL1 }, StoredCollapsed(configDir));
    }

    /// <summary>
    /// R12: a link to a quest in a collapsed section expands it and selects the quest. A collapse
    /// of the section that holds the shown quest leaves the detail pane alone, and progress does
    /// not expand it again.
    /// </summary>
    [E2EFact]
    public void A_link_expands_the_section_of_its_quest_and_progress_expands_nothing()
    {
        var (questName, _, prereqName, prereqSection) =
            E2EQuestData.FindLockedQuestWithActivePrereqInAnotherSection();
        var configDir = NewQuietConfigDir(prereqSection);
        using var app = LaunchMaximized(configDir);

        OpenQuest(app, questName, "All");
        app.SetTextBoxValue("TxtSearch", "");
        WaitUntil(() => app.GetListItemCount("LstQuests") > 2, "the cleared search to widen the list");

        app.ClickTextElementWithScroll(prereqName, "PrerequisitesList", "DetailScrollViewer");
        WaitForDetail(app, prereqName);
        app.WaitForListSelection("LstQuests", hasSelection: true);
        Assert.False(app.IsElementVisible("BtnShowInList"), "a collapsed section is not a filter");
        WaitUntil(() => StoredCollapsed(configDir).Count == 0, "the expansion to persist like a click");

        // The search brings the header next to its quest, whatever the list was scrolled to.
        app.SetTextBoxValue("TxtSearch", prereqName);
        WaitForSection(app, prereqSection, expanded: true);
        var before = app.TryGetName(QuestSectionHeader.AutomationIdOf(prereqSection));

        ClickHeader(app, prereqSection);
        WaitForSection(app, prereqSection, expanded: false);
        app.WaitForListSelection("LstQuests", hasSelection: false);
        Assert.Equal(prereqName, app.GetElementText("TxtDetailName"));
        Assert.False(app.IsElementVisible("BtnShowInList"), "a collapsed section is not a filter");

        app.InvokeElement("BtnComplete");
        app.WaitForElementVisibility("BtnReset", visible: true);
        WaitUntil(
            () => app.TryGetName(QuestSectionHeader.AutomationIdOf(prereqSection)) is { } after && after != before,
            "the header to count the completed quest");
        WaitForSection(app, prereqSection, expanded: false);
        Assert.Equal(prereqName, app.GetElementText("TxtDetailName"));
    }

    /// <summary>
    /// R12: a quest that the filters hide keeps the notice and expands nothing. "Show in list"
    /// clears the filters, and then the section expands.
    /// </summary>
    [E2EFact]
    public void A_quest_that_the_filters_hide_expands_its_section_only_for_show_in_list()
    {
        var (questName, _, prereqName, prereqSection) =
            E2EQuestData.FindLockedQuestWithActivePrereqInAnotherSection();
        var configDir = NewQuietConfigDir(prereqSection);
        using var app = LaunchMaximized(configDir);

        OpenQuest(app, questName, "Locked");
        app.ClickTextElementWithScroll(prereqName, "PrerequisitesList", "DetailScrollViewer");
        WaitForDetail(app, prereqName);
        app.WaitForElementVisibility("BtnShowInList", visible: true);
        Assert.Equal(new[] { prereqSection }, StoredCollapsed(configDir));

        app.InvokeElement("BtnShowInList");
        app.WaitForElementVisibility("BtnShowInList", visible: false);
        app.WaitForListSelection("LstQuests", hasSelection: true);
        Assert.Equal(prereqName, app.GetElementText("TxtDetailName"));
        WaitUntil(() => StoredCollapsed(configDir).Count == 0, "the section to expand");
    }
}
