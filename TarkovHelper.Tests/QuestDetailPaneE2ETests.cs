using static TarkovHelper.Tests.QuestTabDriver;

namespace TarkovHelper.Tests;

/// <summary>
/// End-to-end coverage for the quest detail pane (2026-12-27-quest-detail-pane.md). It covers the
/// links of R12 with the real mouse and the real keyboard. It also covers the block order and the
/// scroll position of R1 to R4 through the page's own refreshes. The unit suites cover each block
/// and each rule on the real markup. The focus, the click and the refresh after a completion are
/// real in the running app only.
/// </summary>
[Collection("E2E")]
[Trait("Category", "E2E")]
public sealed class QuestDetailPaneE2ETests : E2ETestBase
{
    [E2ETheory]
    [InlineData(false)]
    [InlineData(true)]
    public void Every_kind_of_link_opens_its_quest(bool withKeyboard)
    {
        var (lockedName, prereqName) = E2EQuestData.FindLockedQuestWithActivePrereq();
        var (questName, otherName, _, _) = E2EQuestData.FindQuestWithSingleAlternative();
        using var app = LaunchMaximized();

        // The two quests name each other, one as its prerequisite and one as its next quest.
        ShowQuestDetail(app, lockedName, "All");
        OpenQuestLink(app, prereqName, "PrerequisitesList", withKeyboard);
        OpenQuestLink(app, lockedName, "NextQuestsList", withKeyboard);

        // Completing either of these two fails the other one, so both have the warning.
        ShowNextQuestDetail(app, questName);
        OpenQuestLink(app, otherName, "FailsWarningList", withKeyboard);
        OpenQuestLink(app, questName, "FailsWarningList", withKeyboard);

        // The completion turns the warning into a row of Other Choices.
        CompleteAndConfirm(app);
        OpenQuestLink(app, otherName, "AlternativeQuestsList", withKeyboard);
    }

    /// <summary>
    /// One quest through Locked, Done and Active, and then its prerequisite. The window is low, so
    /// that the pane of either quest needs its scrollbar. A pane that does not scroll reports no
    /// position, and the waits below would time out.
    /// </summary>
    [E2EFact]
    public void The_blocks_follow_the_status_and_the_position_follows_the_quest()
    {
        var (questName, prereqName) = E2EQuestData.FindLockedQuestWithActivePrereqAndLongPanes();
        using var app = AppDriver.Launch(NewFlatListConfigDir());
        app.ResizeWindow(1100, 560);

        ShowQuestDetail(app, questName, "All");
        WaitForPosition(app, percent: 0);
        Assert.True(TopOf(app, "TxtPrerequisitesHeader") < TopOf(app, "TxtObjectivesHeader"),
            "a locked quest does not show first what holds it");

        // The completion changes the order, so the pane goes to the top.
        ScrollToTheEnd(app);
        CompleteAndConfirm(app);
        WaitUntil(() => TopOf(app, "TxtObjectivesHeader") < TopOf(app, "TxtPrerequisitesHeader"),
            "the objectives to come first for a completed quest");
        WaitForPosition(app, percent: 0);

        // Active has the order of Done, so the pane stays where the player scrolled it.
        ScrollToTheEnd(app);
        app.InvokeElement("BtnReset");
        WaitUntil(() => app.GetElementText("TxtDetailStatus") == "Active", "the reset quest to be Active");
        Assert.True(Position(app) > 50, $"the refresh moved the pane to {Position(app)} percent");

        ScrollToTheEnd(app);
        ShowNextQuestDetail(app, prereqName);
        WaitForPosition(app, percent: 0);
    }

    /// <summary>
    /// Shows a quest after another one. The list still has the one row of the search before, so
    /// it must widen first. Otherwise the wait for one row ends at once and selects the wrong
    /// quest.
    /// </summary>
    private static void ShowNextQuestDetail(AppDriver app, string questName)
    {
        app.SetTextBoxValue("TxtSearch", "");
        WaitUntil(() => app.GetListItemCount("LstQuests") > 1, "the cleared search to widen the quest list");
        ShowQuestDetail(app, questName, "All");
    }

    private static double TopOf(AppDriver app, string automationId)
        => app.WaitForElement(automationId).Current.BoundingRectangle.Top;

    private static double Position(AppDriver app) => app.GetScrollPercent("DetailScrollViewer");

    private static void WaitForPosition(AppDriver app, double percent)
        => WaitUntil(() => Math.Abs(Position(app) - percent) < 0.5,
            $"the detail pane to be scrolled to {percent} percent of its content");

    private static void ScrollToTheEnd(AppDriver app)
    {
        app.SetScrollPercent("DetailScrollViewer", 100);
        WaitForPosition(app, percent: 100);
    }
}
