using TarkovHelper.Models;
using TarkovHelper.Services;

namespace TarkovHelper.Pages
{
    /// <summary>
    /// The status chip counts of one section: the numbers the Done, All and Active chips would
    /// show if the list held only this section's quests.
    /// </summary>
    public readonly record struct QuestSectionCounts(int Done, int Total, int Active);

    /// <summary>
    /// A header row of the grouped quest list. It is an item of the same flat list the quest rows
    /// are in (see <see cref="QuestListRows"/>), drawn by its own template and never selected.
    /// </summary>
    public sealed class QuestSectionHeader
    {
        public QuestSectionHeader(
            LoyaltySection section, QuestSectionCounts counts, bool isExpanded, AppLanguage language)
        {
            Section = section;
            Counts = counts;
            IsExpanded = isExpanded;
            Title = LocalizationService.GetLoyaltySectionName(language, section);
            DoneLabel = LocalizationService.GetSectionDoneLabel(language);
            ActiveLabel = LocalizationService.GetSectionActiveLabel(language);
        }

        public LoyaltySection Section { get; }
        public QuestSectionCounts Counts { get; }
        public bool IsExpanded { get; }

        public string Title { get; }
        public string DoneLabel { get; }
        public string DoneText => $"{Counts.Done}/{Counts.Total}";
        public string ActiveLabel { get; }
        public string ActiveText => Counts.Active.ToString();

        /// <summary>The filled part of the header's progress bar, from 0 to 1.</summary>
        public double DoneRatio => Counts.Total == 0 ? 0 : (double)Counts.Done / Counts.Total;

        /// <summary>What a screen reader says for the row: everything the header shows as text.</summary>
        public string AccessibleName => $"{Title}, {DoneLabel} {DoneText}, {ActiveLabel} {ActiveText}";

        public string AutomationId => AutomationIdOf(Section);

        /// <summary>The automation id of a section's header button, for the end-to-end tests.</summary>
        public static string AutomationIdOf(LoyaltySection section) => $"QuestSection_{section}";
    }

    /// <summary>
    /// Builds the rows of the quest list. Pure, so the order, the headers and the collapsed
    /// sections are unit-testable without WPF, for the reason <see cref="QuestListFilter"/> is.
    /// <para>
    /// The list stays one flat, virtualized ListBox, and a section header is a row of it rather
    /// than a WPF group. A group keeps its collapsed state in containers that virtualization
    /// recycles, and needs its own virtualization setting.
    /// </para>
    /// </summary>
    public static class QuestListRows
    {
        private static readonly string[] CountedTags =
            { QuestStatusTags.Done, QuestStatusTags.All, QuestStatusTags.Active };

        /// <summary>
        /// The numbers of the section headers. They are the status chips' own count
        /// (<see cref="QuestListFilter.CountByStatusTag"/>) run once per section with the chips'
        /// criteria. The counts of all sections therefore add up to the chips whatever the filter
        /// bar says. The headers on screen can add up to less, because <see cref="Build"/> shows no
        /// header for a section without a quest to show.
        /// </summary>
        public static IReadOnlyDictionary<LoyaltySection, QuestSectionCounts> CountSections(
            IReadOnlyList<QuestViewModel> viewModels, QuestFilterCriteria criteria)
            => viewModels
                .GroupBy(vm => vm.Task.LoyaltySection)
                .ToDictionary(section => section.Key, section =>
                {
                    var counts = QuestListFilter.CountByStatusTag(section.ToList(), criteria, CountedTags);
                    return new QuestSectionCounts(
                        Done: counts[QuestStatusTags.Done],
                        Total: counts[QuestStatusTags.All],
                        Active: counts[QuestStatusTags.Active]);
                });

        /// <summary>
        /// The rows for the quests that pass the filters.
        /// </summary>
        /// <param name="filtered">The quests that pass the filter bar, in any order.</param>
        /// <param name="unlockRank">
        /// Each quest's progression rank by normalized name. It orders the flat list, and the
        /// quests inside each section. A quest without a rank comes last.
        /// </param>
        /// <param name="sectionCounts">
        /// The header numbers from <see cref="CountSections"/>, or null for the flat list:
        /// grouping is off, or the database publishes no sections.
        /// </param>
        /// <param name="collapsed">
        /// The sections whose quests are left out. Their header stays, with the same numbers.
        /// </param>
        public static List<object> Build(
            IEnumerable<QuestViewModel> filtered,
            IReadOnlyDictionary<string, int> unlockRank,
            IReadOnlyDictionary<LoyaltySection, QuestSectionCounts>? sectionCounts,
            IReadOnlySet<LoyaltySection> collapsed,
            AppLanguage language)
        {
            var ordered = filtered.OrderBy(vm => RankOf(vm.Task, unlockRank));

            if (sectionCounts == null) return ordered.ToList<object>();

            var bySection = ordered.ToLookup(vm => vm.Task.LoyaltySection);
            var rows = new List<object>();
            foreach (var section in LoyaltySections.InOrder)
            {
                // A section none of whose quests pass the filters gets no header, whatever its
                // counts say: an empty section would only push the others down.
                if (!bySection.Contains(section)) continue;

                var isExpanded = !collapsed.Contains(section);
                rows.Add(new QuestSectionHeader(
                    section, sectionCounts.GetValueOrDefault(section), isExpanded, language));
                if (isExpanded) rows.AddRange(bySection[section]);
            }
            return rows;
        }

        /// <summary>
        /// A quest's place in the flat list, the last one for a quest without a rank. The Next
        /// Quests block of the detail pane sorts by it too, so both show one order.
        /// </summary>
        internal static int RankOf(TarkovTask quest, IReadOnlyDictionary<string, int> unlockRank)
            => unlockRank.TryGetValue(quest.NormalizedName ?? string.Empty, out var rank)
                ? rank
                : int.MaxValue;
    }
}
