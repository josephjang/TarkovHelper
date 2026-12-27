using System.Xml.Linq;
using TarkovHelper.Models;
using TarkovHelper.Pages;
using TarkovHelper.Services;
using TarkovHelper.Services.Settings;

namespace TarkovHelper.Tests;

/// <summary>
/// Where the detail pane shows a quest's other choices, the quests that fail when it is completed
/// (2026-12-27-quest-detail-pane.md, R5 to R7). The pane used to say in its last block that a
/// completion fails all of them. It said so also when they were Done, or when the shown quest was.
/// </summary>
public sealed class QuestDetailPaneChoicesTests
{
    private readonly TarkovTask _shown = TestTasks.Quest("shown-id", "shown");
    private readonly TarkovTask _first = TestTasks.Quest("first-id", "first");
    private readonly TarkovTask _second = TestTasks.Quest("second-id", "second");

    public QuestDetailPaneChoicesTests()
        => _shown.AlternativeQuests = new List<string> { "first", "second" };

    private static ProgressSnapshot Recorded(params (string Id, QuestStatus Status)[] rows)
        => ProgressSnapshot.From(
            "profile", 0, rows.ToDictionary(row => row.Id, row => row.Status), new Dictionary<string, bool>());

    private QuestProgressService ServiceWith(ProgressSnapshot live)
        => ProgressServiceHarness.Create(new ProgressStoreFake(), live, _shown, _first, _second);

    private static RenderPass PassOver(QuestProgressService service, ProgressSnapshot progress)
        => new(service, progress, ProfileSettingsSnapshot.Defaults("profile", 0), new QuestGraphService());

    private (string[] ToFail, string[] Others) ChoicesFor(params (string Id, QuestStatus Status)[] rows)
    {
        var progress = Recorded(rows);
        var (toFail, others) = PassOver(ServiceWith(progress), progress).OtherChoicesOf(_shown);
        return (toFail.Select(q => q.Name).ToArray(), others.Select(q => q.Name).ToArray());
    }

    [Fact]
    public void A_completion_that_fails_both_other_choices_warns_about_both()
    {
        var (toFail, others) = ChoicesFor();

        Assert.Equal(new[] { "first", "second" }, toFail);
        Assert.Empty(others);
    }

    [Theory]
    [InlineData(QuestStatus.Done)]
    [InlineData(QuestStatus.Failed)]
    public void The_warning_leaves_out_a_choice_that_is_settled_and_the_last_block_shows_it(
        QuestStatus settled)
    {
        var (toFail, others) = ChoicesFor(("first-id", settled));

        Assert.Equal(new[] { "second" }, toFail);
        Assert.Equal(new[] { "first" }, others);
    }

    [Fact]
    public void A_done_quest_has_no_warning_although_a_choice_is_still_open()
    {
        // Its plan still names the open choice, but the pane offers no completion for a Done quest.
        var (toFail, others) = ChoicesFor(("shown-id", QuestStatus.Done), ("first-id", QuestStatus.Failed));

        Assert.Empty(toFail);
        Assert.Equal(new[] { "first", "second" }, others);
    }

    [Fact]
    public void A_failed_quest_still_warns_because_the_player_can_complete_it()
    {
        var (toFail, others) = ChoicesFor(("shown-id", QuestStatus.Failed), ("first-id", QuestStatus.Done));

        Assert.Equal(new[] { "second" }, toFail);
        Assert.Equal(new[] { "first" }, others);
    }

    /// <summary>
    /// The plan of a completion takes an entry by name or by Id. A choice listed by Id must not
    /// leave the pane when it leaves the warning.
    /// </summary>
    [Theory]
    [InlineData(QuestStatus.Active, QuestStatus.Active, true)]
    [InlineData(QuestStatus.Active, QuestStatus.Done, false)]
    [InlineData(QuestStatus.Active, QuestStatus.Failed, false)]
    [InlineData(QuestStatus.Done, QuestStatus.Active, false)]
    public void A_choice_that_is_listed_by_Id_is_in_one_place_too(
        QuestStatus shown, QuestStatus choice, bool inWarning)
    {
        _shown.AlternativeQuests = new List<string> { "first-id" };

        var (toFail, others) = ChoicesFor(
            new[] { ("shown-id", shown), ("first-id", choice) }
                .Where(row => row.Item2 != QuestStatus.Active).ToArray());

        Assert.Equal(inWarning ? new[] { "first" } : Array.Empty<string>(), toFail);
        Assert.Equal(inWarning ? Array.Empty<string>() : new[] { "first" }, others);
    }

    [Fact]
    public void A_quest_without_other_choices_shows_neither()
    {
        _shown.AlternativeQuests = null;

        var (toFail, others) = ChoicesFor();

        Assert.Empty(toFail);
        Assert.Empty(others);
    }

    /// <summary>
    /// The rule for every combination of the three statuses that progress records. Each other
    /// choice is in exactly one place, and the warning lists what the confirmation dialog would
    /// list as failed.
    /// </summary>
    [Fact]
    public void Every_choice_is_in_one_place_and_the_warning_agrees_with_the_dialog()
    {
        var statuses = new[] { QuestStatus.Active, QuestStatus.Done, QuestStatus.Failed };
        foreach (var shown in statuses)
            foreach (var first in statuses)
                foreach (var second in statuses)
                {
                    var progress = Recorded(
                        new[] { ("shown-id", shown), ("first-id", first), ("second-id", second) }
                            .Where(row => row.Item2 != QuestStatus.Active).ToArray());
                    var service = ServiceWith(progress);

                    var (toFail, others) = PassOver(service, progress).OtherChoicesOf(_shown);

                    Assert.Equal(new[] { "first", "second" }, toFail.Concat(others).Select(q => q.Name).Order());
                    if (shown == QuestStatus.Done) Assert.Empty(toFail);
                    else Assert.Equal(service.GetCompletionCascade(_shown).AlternativesToFail, toFail);
                }
    }

    /// <summary>
    /// A log event can record a completion while the pane renders. The warning must keep to the
    /// progress that the badges beside it were read from.
    /// </summary>
    [Fact]
    public void The_warning_reads_the_progress_of_the_pass_and_not_the_live_one()
    {
        var service = ServiceWith(live: Recorded(("first-id", QuestStatus.Done)));

        var pass = PassOver(service, Recorded());

        Assert.Equal(new[] { _first, _second }, pass.OtherChoicesOf(_shown).ToFail);
        Assert.Equal(new[] { _second }, service.GetCompletionCascade(_shown).AlternativesToFail);
        Assert.Contains(
            "pass.OtherChoicesOf(task)",
            SourceGuards.MemberBody(
                SourceGuards.Read("TarkovHelper", "Pages", "QuestListPage.xaml.cs"),
                "private void UpdateDetailPanel("),
            StringComparison.Ordinal);
    }

    /// <summary>
    /// Directly below the buttons, so that Mark Complete keeps its place, and above the part that
    /// scrolls, so that the warning stays beside the button.
    /// </summary>
    [Fact]
    public void The_warning_stands_directly_below_the_action_buttons()
    {
        var warning = Named("PnlFailsWarning");

        Assert.Contains(
            warning.ElementsBeforeSelf().Last().Elements(), e => NameOf(e) == "BtnComplete");
        Assert.DoesNotContain(warning.Ancestors(), e => NameOf(e) == "DetailScrollViewer");
    }

    /// <summary>The player sees the warning first and the confirmation after it.</summary>
    [Fact]
    public void The_warning_has_the_colors_of_the_confirmation()
    {
        var dialog = SourceGuards.Read("TarkovHelper", "Windows", "QuestCompleteConfirmDialog.xaml");

        foreach (var (attribute, brush) in new[]
                 {
                     ("Background", "AlternativeQuestBackgroundBrush"), ("BorderBrush", "AlternativeQuestBrush"),
                 })
        {
            Assert.Equal($"{{StaticResource {brush}}}", (string?)Named("PnlFailsWarning").Attribute(attribute));
            Assert.Contains($"{{DynamicResource {brush}}}", dialog, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void The_last_block_has_its_badge_and_no_warning_sentence()
    {
        var names = Named("AlternativeQuestsSectionWrapper").Descendants().Select(NameOf).OfType<string>();

        Assert.Equal(
            new[] { "TxtOtherChoicesHeader", "TxtMutuallyExclusive", "AlternativeQuestsList" }, names);
    }

    private static XElement Named(string name)
        => QuestDetailPaneMarkup.PaneElement().Descendants().Single(e => NameOf(e) == name);

    private static string? NameOf(XElement element)
        => (string?)element.Attribute(XName.Get("Name", "http://schemas.microsoft.com/winfx/2006/xaml"));
}
