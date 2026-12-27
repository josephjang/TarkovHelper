using Microsoft.Data.Sqlite;
using TarkovHelper.Models;
using TarkovHelper.Pages;
using TarkovHelper.Services;

namespace TarkovHelper.Tests;

/// <summary>
/// The Next Quests block and the notes on the rows that need something other than a completion
/// (2026-12-27-quest-detail-pane.md, R10, R11 and R17). Without a note, Hot Wheels - Let's Try
/// Again was Locked beside its only prerequisite, Hot Wheels, which read Done.
/// </summary>
public sealed class QuestDetailPaneNextQuestsTests
{
    private static readonly LocalizationService English = TestLocalization.WithLanguage(AppLanguage.EN);

    private static TarkovTask Quest(string name, params TaskRequirement[] rows)
    {
        var quest = TestTasks.Quest($"{name}-id", name);
        quest.TaskRequirements = rows.ToList();
        return quest;
    }

    /// <summary>A prerequisite row as the loader builds it: the types in lower case.</summary>
    private static TaskRequirement On(string quest, int group = 0, params string[] types) => new()
    {
        TaskId = $"{quest}-id", TaskNormalizedName = quest, GroupId = group,
        Status = (types.Length > 0 ? types : new[] { "complete" }).ToList(),
    };

    private static QuestLinkViewModel LinkTo(TarkovTask quest)
        => new() { Task = quest, DisplayName = quest.Name };

    private static List<QuestLinkViewModel> NextQuestsOf(
        TarkovTask shown, string[] unlockOrder, params TarkovTask[] followUps)
    {
        shown.LeadsTo = followUps.Select(q => q.NormalizedName!).ToList();
        var service = ProgressServiceHarness.Create(
            new ProgressStoreFake(), AppProfile.PvpSeason, followUps.Append(shown).ToArray());
        return QuestLinkViewModel.NextQuests(
            shown, service.GetFollowUpQuests(shown), service.ResolveRequirementTask, LinkTo,
            Ranks(unlockOrder), English);
    }

    private static Dictionary<string, int> Ranks(params string[] order)
        => order.Select((name, rank) => (name, rank))
            .ToDictionary(x => x.name, x => x.rank, StringComparer.OrdinalIgnoreCase);

    #region Next Quests

    [Fact]
    public void A_quest_that_leads_nowhere_has_no_next_quests()
        => Assert.Empty(NextQuestsOf(Quest("shown"), new[] { "shown" }));

    [Fact]
    public void Next_quests_are_the_direct_ones_in_the_order_of_the_flat_list()
    {
        var first = Quest("first", On("shown"));
        var second = Quest("second", On("shown"));
        var unranked = Quest("unranked", On("shown"));
        // It follows a next quest, so it is not one itself.
        var later = Quest("later", On("first"));
        first.LeadsTo = new List<string> { "later" };
        var order = new[] { "shown", "first", "later", "second" };

        var rows = NextQuestsOf(Quest("shown"), order, unranked, second, first);

        Assert.Equal(new[] { "first", "second", "unranked" }, rows.Select(r => r.DisplayName));

        var flat = QuestListRows.Build(
            new[] { unranked, second, later, first }.Select(q => new QuestViewModel { Task = q, DisplayName = q.Name }),
            Ranks(order), sectionCounts: null, new HashSet<LoyaltySection>(), AppLanguage.EN);
        Assert.Equal(
            flat.Cast<QuestViewModel>().Select(vm => vm.DisplayName).Where(name => name != "later"),
            rows.Select(r => r.DisplayName));
    }

    [Fact]
    public void A_next_quest_row_is_a_list_row_without_a_trader()
    {
        var row = NextQuestsOf(Quest("shown"), new[] { "shown", "next" }, Quest("next", On("shown"))).Single();

        Assert.Equal(QuestLinkLead.Bullet, row.Lead);
        Assert.Equal(string.Empty, row.TraderSuffix);
    }

    [Theory]
    [InlineData("", "complete")]
    [InlineData("after this quest is accepted", "accept")]
    [InlineData("after this quest fails", "fail")]
    [InlineData("after this quest is completed or failed", "complete", "fail")]
    [InlineData("after this quest is completed or failed", "fail", "complete")]
    public void A_next_quest_says_what_must_happen_to_the_shown_quest(string note, params string[] types)
    {
        // The other row of the quest has a type of its own, which is not the one to read.
        var next = Quest("next", On("other", 0, "accept"), On("shown", 0, types));

        var row = NextQuestsOf(Quest("shown"), new[] { "shown", "next" }, next).Single();

        Assert.Equal(note, row.Note);
    }

    [Fact]
    public void An_OR_group_gets_no_note_of_its_own()
    {
        var next = Quest("next", On("shown", 1), On("other", 1));

        Assert.Equal(
            string.Empty, NextQuestsOf(Quest("shown"), new[] { "shown", "next" }, next).Single().Note);
    }

    #endregion

    #region Prerequisites

    [Theory]
    [InlineData("", "complete")]
    [InlineData("met when accepted", "accept")]
    [InlineData("met when failed", "fail")]
    [InlineData("met when completed or failed", "complete", "fail")]
    public void A_prerequisite_says_what_must_happen_to_it(string note, params string[] types)
    {
        var prerequisite = Quest("needed");

        var plain = PrerequisiteGroupViewModel.BuildFor(
            Quest("shown", On("needed", 0, types)), _ => prerequisite, LinkTo, English);
        var inGroup = PrerequisiteGroupViewModel.BuildFor(
            Quest("shown", On("other", 1), On("needed", 1, types)), _ => prerequisite, LinkTo, English);

        Assert.Equal(note, plain.Single().Items.Single().Note);
        Assert.Equal(new[] { "", note }, inGroup.Single().Items.Select(i => i.Note));
    }

    #endregion

    #region The types of the data

    [Theory]
    [InlineData(PrerequisiteCondition.Completed)]
    [InlineData(PrerequisiteCondition.Completed, "Complete")]
    [InlineData(PrerequisiteCondition.Accepted, "Start")]
    [InlineData(PrerequisiteCondition.Accepted, "active")]
    // Done means that the quest was accepted before, so Accept alone decides.
    [InlineData(PrerequisiteCondition.Accepted, "active", "complete")]
    [InlineData(PrerequisiteCondition.Failed, "Failed")]
    public void The_condition_reads_the_types_as_the_status_engine_does(
        PrerequisiteCondition expected, params string[] types)
        => Assert.Equal(expected, new TaskRequirement { Status = types.ToList() }.Condition);

    [Fact]
    public void A_row_without_types_means_completion()
        => Assert.Equal(PrerequisiteCondition.Completed, new TaskRequirement().Condition);

    /// <summary>
    /// Every type in the published data is one that the notes know. A new type would read as a
    /// plain completion, while the status engine lets nothing satisfy it.
    /// </summary>
    [Fact]
    public void The_published_types_are_the_three_that_the_notes_know()
    {
        using var connection = new SqliteConnection($"Data Source={TestSeed.DatabasePath};Mode=ReadOnly");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText =
            @"SELECT RequirementType FROM QuestRequirements
              UNION SELECT AltRequirementType FROM QuestRequirements WHERE AltRequirementType IS NOT NULL
              ORDER BY 1";
        var types = new List<string>();
        using var reader = command.ExecuteReader();
        while (reader.Read()) types.Add(reader.GetString(0));

        Assert.Equal(new[] { "Accept", "Complete", "Fail" }, types);
    }

    #endregion
}
