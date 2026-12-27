using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using TarkovHelper.Models;
using TarkovHelper.Pages;
using TarkovHelper.Pages.Components;
using TarkovHelper.Services;
using TarkovHelper.Services.Settings;

namespace TarkovHelper.Tests;

/// <summary>
/// The rows of the grouped quest list (R6 to R11): the order of the sections and of the quests in
/// them, the header numbers, collapsed sections, and today's flat list with grouping off.
/// </summary>
// One case builds a button on an STA thread, which joins a thread.
[Collection(SchedulingSensitiveCollection.Name)]
public sealed class QuestListRowsTests
{
    private static readonly IReadOnlySet<LoyaltySection> NoneCollapsed = new HashSet<LoyaltySection>();

    private static QuestViewModel Vm(
        string name, LoyaltySection section, QuestStatus status = QuestStatus.Active, string? faction = null)
        => new()
        {
            Task = new TarkovTask
            {
                Name = name,
                NormalizedName = name,
                Trader = "Prapor",
                LoyaltySection = section,
                Faction = faction,
            },
            Status = status,
        };

    private static QuestFilterCriteria Criteria(string statusTag = QuestStatusTags.All, string? faction = null)
        => new("", KappaOnly: false, ItemRequired: false, Trader: "", MapOptions: Array.Empty<string>(), statusTag, faction);

    /// <summary>Ranks in the order the names are given, as the progression order would.</summary>
    private static Dictionary<string, int> Ranks(params string[] names)
        => names.Select((name, index) => (name, index)).ToDictionary(p => p.name, p => p.index);

    /// <summary>What the page does: filter, count the sections, build the rows.</summary>
    private static List<object> Rows(
        IReadOnlyList<QuestViewModel> quests,
        QuestFilterCriteria criteria,
        IReadOnlyDictionary<string, int> ranks,
        IReadOnlySet<LoyaltySection>? collapsed = null,
        bool grouped = true)
        => QuestListRows.Build(
            quests.Where(vm => QuestListFilter.Matches(vm, criteria)),
            ranks,
            grouped ? QuestListRows.CountSections(quests, criteria) : null,
            collapsed ?? NoneCollapsed,
            AppLanguage.EN);

    /// <summary>The rows as text: "[LL1]" for a header, the name for a quest.</summary>
    private static string[] Text(IEnumerable<object> rows)
        => rows.Select(r => r is QuestSectionHeader h ? $"[{h.Section}]" : ((QuestViewModel)r).Task.Name).ToArray();

    [Fact]
    public void Sections_come_in_the_games_order_and_keep_the_progression_order_inside()
    {
        var quests = new[]
        {
            Vm("other", LoyaltySection.Other), Vm("main-b", LoyaltySection.Main), Vm("main-a", LoyaltySection.Main),
            Vm("four", LoyaltySection.LL4), Vm("three", LoyaltySection.LL3), Vm("two", LoyaltySection.LL2),
            Vm("one-b", LoyaltySection.LL1), Vm("one-a", LoyaltySection.LL1),
        };
        // Main's quests rank first overall: the section decides before the rank does.
        var ranks = Ranks("main-a", "main-b", "one-a", "one-b", "two", "three", "four", "other");

        Assert.Equal(
            new[]
            {
                "[LL1]", "one-a", "one-b", "[LL2]", "two", "[LL3]", "three", "[LL4]", "four",
                "[Main]", "main-a", "main-b", "[Other]", "other",
            },
            Text(Rows(quests, Criteria(), ranks)));
    }

    [Fact]
    public void A_quest_without_a_rank_comes_last_in_its_section()
    {
        var quests = new[]
        {
            Vm("unranked", LoyaltySection.LL1), Vm("b", LoyaltySection.LL1), Vm("a", LoyaltySection.LL1),
        };

        Assert.Equal(new[] { "[LL1]", "a", "b", "unranked" }, Text(Rows(quests, Criteria(), Ranks("a", "b"))));
    }

    [Fact]
    public void A_section_with_no_quest_to_show_has_no_header()
    {
        var quests = new[]
        {
            Vm("active", LoyaltySection.LL2),
            // Counted by a header if there were one, but the Active filter leaves it no row.
            Vm("done", LoyaltySection.LL3, QuestStatus.Done),
        };

        Assert.Equal(
            new[] { "[LL2]", "active" },
            Text(Rows(quests, Criteria(QuestStatusTags.Active), Ranks("active", "done"))));
    }

    [Fact]
    public void Grouping_off_gives_the_flat_list_in_progression_order()
    {
        var quests = new[]
        {
            Vm("c", LoyaltySection.LL1), Vm("a", LoyaltySection.Main), Vm("b", LoyaltySection.Other),
        };

        // The collapsed set is stored and must not leak into the flat list.
        Assert.Equal(
            new[] { "a", "b", "c" },
            Text(Rows(quests, Criteria(), Ranks("a", "b", "c"),
                collapsed: LoyaltySections.InOrder.ToHashSet(), grouped: false)));
    }

    [Fact]
    public void A_collapsed_section_keeps_its_header_and_its_numbers()
    {
        var quests = new[]
        {
            Vm("a", LoyaltySection.LL1), Vm("b", LoyaltySection.LL1, QuestStatus.Done), Vm("c", LoyaltySection.LL2),
        };
        var ranks = Ranks("a", "b", "c");

        var open = Rows(quests, Criteria(), ranks);
        var collapsed = Rows(quests, Criteria(), ranks, new HashSet<LoyaltySection> { LoyaltySection.LL1 });

        Assert.Equal(new[] { "[LL1]", "[LL2]", "c" }, Text(collapsed));
        var (openHeader, header) = ((QuestSectionHeader)open[0], (QuestSectionHeader)collapsed[0]);
        Assert.True(openHeader.IsExpanded);
        Assert.False(header.IsExpanded);
        Assert.Equal(openHeader.Counts, header.Counts);
        Assert.Equal("Loyalty level 1, Done 1/2, Active 1", header.AccessibleName);
    }

    /// <summary>
    /// R9: the headers show the Done, All and Active chips, each limited to its section, so the
    /// counts of all sections add up to the chips. The headers on screen can add up to less: a
    /// section without a quest to show has none. The other-faction quest is the case that a count
    /// written here would get wrong: the chips count it only under Unavailable.
    /// </summary>
    [Theory]
    [InlineData(QuestStatusTags.All)]
    [InlineData(QuestStatusTags.Active)]
    [InlineData(QuestStatusTags.Unavailable)]
    public void The_header_numbers_add_up_to_the_status_chips(string statusTag)
    {
        var quests = new[]
        {
            Vm("a", LoyaltySection.LL1), Vm("b", LoyaltySection.LL1, QuestStatus.Done),
            Vm("c", LoyaltySection.LL1, QuestStatus.LevelLocked), Vm("d", LoyaltySection.Main),
            Vm("bear-only", LoyaltySection.Main, QuestStatus.Active, faction: "bear"),
            Vm("bear-done", LoyaltySection.Other, QuestStatus.Done, faction: "bear"),
            Vm("bear-unavailable", LoyaltySection.LL2, QuestStatus.Unavailable, faction: "bear"),
            Vm("e", LoyaltySection.Other, QuestStatus.Failed),
        };
        var criteria = Criteria(statusTag, faction: "usec");

        var sections = QuestListRows.CountSections(quests, criteria);
        var chips = QuestListFilter.CountByStatusTag(quests, criteria, QuestStatusTags.ChipTags);

        Assert.Equal(chips[QuestStatusTags.Done], sections.Values.Sum(s => s.Done));
        Assert.Equal(chips[QuestStatusTags.All], sections.Values.Sum(s => s.Total));
        Assert.Equal(chips[QuestStatusTags.Active], sections.Values.Sum(s => s.Active));
        Assert.Equal(new QuestSectionCounts(Done: 1, Total: 3, Active: 1), sections[LoyaltySection.LL1]);
        Assert.Equal(new QuestSectionCounts(Done: 0, Total: 1, Active: 1), sections[LoyaltySection.Main]);
    }

    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(0, 5, 0)]
    [InlineData(5, 5, 1)]
    [InlineData(1, 4, 0.25)]
    public void The_progress_bar_is_the_done_share(int done, int total, double expected)
        => Assert.Equal(expected, new QuestSectionHeader(
            LoyaltySection.LL1, new QuestSectionCounts(done, total, Active: 0), isExpanded: true, AppLanguage.EN).DoneRatio);

    /// <summary>R19: the wording of the headers, in the three languages.</summary>
    [Theory]
    [InlineData(LoyaltySection.LL1, "Loyalty level 1", "우호도 레벨 1", "ロイヤルティレベル 1")]
    [InlineData(LoyaltySection.LL2, "Loyalty level 2", "우호도 레벨 2", "ロイヤルティレベル 2")]
    [InlineData(LoyaltySection.LL3, "Loyalty level 3", "우호도 레벨 3", "ロイヤルティレベル 3")]
    [InlineData(LoyaltySection.LL4, "Loyalty level 4", "우호도 레벨 4", "ロイヤルティレベル 4")]
    [InlineData(LoyaltySection.Main, "Main tasks", "주요 임무", "メインタスク")]
    [InlineData(LoyaltySection.Other, "Other", "기타", "その他")]
    public void A_section_is_named_as_the_requirements_say(LoyaltySection section, string en, string ko, string ja)
    {
        Assert.Equal(en, LocalizationService.GetLoyaltySectionName(AppLanguage.EN, section));
        Assert.Equal(ko, LocalizationService.GetLoyaltySectionName(AppLanguage.KO, section));
        Assert.Equal(ja, LocalizationService.GetLoyaltySectionName(AppLanguage.JA, section));
    }

    [Fact]
    public void The_header_button_reports_and_changes_its_expanded_state_for_a_screen_reader()
    {
        var log = StaThread.Run(() =>
        {
            var clicks = 0;
            var button = new SectionHeaderButton { IsExpanded = true };
            button.Click += (_, _) => clicks++;
            var peer = UIElementAutomationPeer.CreatePeerForElement(button);
            var pattern = (IExpandCollapseProvider)peer.GetPattern(PatternInterface.ExpandCollapse);

            var seen = new List<string> { pattern.ExpandCollapseState.ToString() };
            void Do(Action action)
            {
                clicks = 0;
                action();
                // The peer queues the click, as Button's own Invoke does.
                System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(
                    () => { }, System.Windows.Threading.DispatcherPriority.Background);
                seen.Add($"{clicks}");
            }
            Do(pattern.Expand);
            Do(pattern.Collapse);
            button.IsExpanded = false;
            seen.Add(pattern.ExpandCollapseState.ToString());
            Do(pattern.Collapse);
            Do(pattern.Expand);
            return seen;
        });

        // Asking for the state it already has does nothing. A click there would invert it.
        Assert.Equal(
            new[]
            {
                nameof(ExpandCollapseState.Expanded), "0", "1",
                nameof(ExpandCollapseState.Collapsed), "0", "1",
            },
            log);
    }
}

/// <summary>
/// The grouping settings on a real settings store: their defaults, and what a second instance,
/// standing for a restart, reads back.
/// </summary>
public sealed class QuestListGroupingSettingsTests : IDisposable
{
    private readonly TempStoreRoot _stores = new("quest-grouping");

    public void Dispose() => _stores.Dispose();

    /// <summary>A settings object over <paramref name="store"/>, as a fresh start would build it.</summary>
    internal static QuestListSettings Open(UserDataDbService store)
    {
        var settings = TestReflection.Uninitialized<QuestListSettings>();
        TestReflection.SetPrivateField(settings, "_userDataDb", store);
        return settings;
    }

    [Fact]
    public void A_fresh_profile_groups_the_list_with_every_section_expanded()
    {
        var settings = Open(_stores.NewStore());

        Assert.True(settings.GroupBySection);
        Assert.Empty(settings.CollapsedSections);
    }

    [Fact]
    public void Both_settings_survive_a_restart()
    {
        var store = _stores.NewStore();
        var collapsed = new HashSet<LoyaltySection> { LoyaltySection.Other, LoyaltySection.LL3 };
        var settings = Open(store);
        settings.GroupBySection = false;
        settings.CollapsedSections = collapsed;

        var restarted = Open(store);
        Assert.False(restarted.GroupBySection);
        Assert.Equal(collapsed, restarted.CollapsedSections);
        Assert.Equal("LL3,Other", store.GetSetting("questList.collapsedSections"));

        // Expanding the last one has to be stored too, not read as "nothing to save". The page
        // passes the one set it keeps, so the stored value must not follow it.
        collapsed.Clear();
        Assert.Equal(2, settings.CollapsedSections.Count);
        settings.CollapsedSections = collapsed;
        Assert.Empty(Open(store).CollapsedSections);
    }

    [Fact]
    public void An_unknown_stored_section_is_ignored()
    {
        var store = _stores.NewStore();
        store.SetSetting("questList.collapsedSections", "LL2,LL9");

        Assert.Equal(new[] { LoyaltySection.LL2 }, Open(store).CollapsedSections);
    }
}
