using System;
using System.Collections.Generic;
using System.Linq;

namespace TarkovDBEditor.Services
{
    /// <summary>
    /// Decides the section of the trader's task screen that each quest sits in, which is what
    /// <c>Quests.LoyaltySection</c> publishes, and checks the result against the JSON API.
    /// <para>
    /// It runs over the finished rows, after all of them are built, because the rule for a main
    /// task needs the other quests of the trader. See
    /// 2026-12-26-quest-loyalty-sections.requirements.md, R1, R2 and R4.
    /// </para>
    /// </summary>
    internal static class QuestLoyaltySections
    {
        /// <summary>The published value of a quest in the "Main tasks" section.</summary>
        public const string Main = "Main";

        /// <summary>The published value of a quest in the section of a loyalty level.</summary>
        public static string ForLevel(int level) => $"LL{level}";

        /// <param name="Field">What the quest's wiki page says.</param>
        /// <param name="Task">The JSON API's record, or null for a quest that it does not serve.</param>
        internal sealed record Source(DbQuest Row, WikiLoyaltyRequirement Field, TarkovDevQuestCacheItem? Task);

        /// <summary>
        /// Sets the section of every row. A level places the quest by itself. An empty field makes
        /// a main task only when the JSON API serves the quest and another quest of the trader has
        /// a level: a removed quest and a quest of a trader without sections have an empty field
        /// too. Every other quest gets no value.
        /// </summary>
        public static void Assign(IReadOnlyCollection<Source> quests)
        {
            var tradersWithLevels = quests
                .Where(q => q.Field.Level.HasValue && !string.IsNullOrEmpty(q.Row.Trader))
                .Select(q => q.Row.Trader!)
                .ToHashSet(StringComparer.Ordinal);

            foreach (var quest in quests)
            {
                if (quest.Field.Level is { } level)
                {
                    quest.Row.LoyaltySection = ForLevel(level);
                    continue;
                }

                var isMain = quest.Field.IsEmptyField
                    && quest.Task != null
                    && quest.Row.Trader != null
                    && tradersWithLevels.Contains(quest.Row.Trader);
                quest.Row.LoyaltySection = isMain ? Main : null;
            }
        }

        /// <summary>
        /// Compares the assigned sections with the JSON API. A game variable counts the completed
        /// tasks of one section, so the quests that wait for the same variable must share one
        /// trader and one section. The published value does not change: people correct the wiki.
        /// <para>
        /// A variable is comparable when two or more quests wait for it and at least one of them
        /// has a section. The other quests are not counted as compared. Otherwise a run whose
        /// variables were read wrongly, or whose pages all lost the field, would report a check
        /// that compared nothing with anything.
        /// </para>
        /// </summary>
        public static LoyaltySectionCheck Check(IReadOnlyCollection<Source> quests)
        {
            var check = new LoyaltySectionCheck();
            var withVariable = new HashSet<DbQuest>();
            var compared = new HashSet<DbQuest>();

            var groups = quests
                .SelectMany(q => (q.Task?.GlobalVariableIds ?? new List<string>()).Select(id => (Variable: id, q.Row)))
                .GroupBy(x => x.Variable, x => x.Row, StringComparer.Ordinal)
                .OrderBy(g => g.Key, StringComparer.Ordinal);

            foreach (var group in groups)
            {
                var rows = group.ToList();
                withVariable.UnionWith(rows);
                if (rows.Count < 2 || rows.All(r => r.LoyaltySection == null))
                    continue;

                compared.UnionWith(rows);
                check.GroupsCompared++;

                var places = rows
                    .GroupBy(r => (r.Trader, r.LoyaltySection))
                    .OrderByDescending(p => p.Count())
                    .ToList();
                if (places.Count == 1)
                    continue;

                // A tie has no majority, so no side of it is the one to correct: all are named.
                var majority = places[0].Count() > places[1].Count() ? places[0] : null;
                check.Disagreements.Add(new LoyaltySectionDisagreement
                {
                    VariableId = group.Key,
                    MajorityTrader = majority?.Key.Trader,
                    MajoritySection = majority?.Key.LoyaltySection,
                    HasMajority = majority != null,
                    Quests = places
                        .Where(p => p != majority)
                        .SelectMany(p => p)
                        .OrderBy(r => r.Name, StringComparer.Ordinal)
                        .Select(r => new LoyaltySectionOutlier
                        {
                            Quest = r.Name,
                            Trader = r.Trader,
                            Section = r.LoyaltySection,
                        })
                        .ToList(),
                });
            }

            check.QuestsCompared = compared.Count;
            check.QuestsNotCompared = withVariable.Count - compared.Count;
            return check;
        }
    }

    /// <summary>What the comparison of the wiki's sections with the JSON API found.</summary>
    public class LoyaltySectionCheck
    {
        public int QuestsCompared { get; set; }
        public int GroupsCompared { get; set; }

        /// <summary>Quests that wait for a variable which no other quest can confirm.</summary>
        public int QuestsNotCompared { get; set; }

        public List<LoyaltySectionDisagreement> Disagreements { get; set; } = new();
    }

    /// <summary>Quests that wait for one game variable and do not share one trader and section.</summary>
    public class LoyaltySectionDisagreement
    {
        public string VariableId { get; set; } = "";

        /// <summary>False when the group is split evenly. Then every quest of it is listed.</summary>
        public bool HasMajority { get; set; }

        public string? MajorityTrader { get; set; }
        public string? MajoritySection { get; set; }

        /// <summary>The quests that differ from the majority.</summary>
        public List<LoyaltySectionOutlier> Quests { get; set; } = new();
    }

    public class LoyaltySectionOutlier
    {
        public string Quest { get; set; } = "";
        public string? Trader { get; set; }
        public string? Section { get; set; }
    }

    /// <summary>A quest page whose <c>LL requirement</c> field holds text that is not a level.</summary>
    public class UnexpectedLoyaltyField
    {
        public string Quest { get; set; } = "";
        public string Text { get; set; } = "";
    }
}
