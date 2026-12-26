using System;
using System.Collections.Generic;
using System.Linq;

namespace TarkovDBEditor.Services
{
    /// <summary>
    /// Decides the section of the trader's task screen that each quest sits in, which is what
    /// <c>Quests.LoyaltySection</c> publishes.
    /// <para>
    /// It runs over the finished rows, after all of them are built, because the rule for a main
    /// task needs the other quests of the trader. See
    /// 2026-12-26-quest-loyalty-sections.requirements.md, R1 and R2.
    /// </para>
    /// </summary>
    internal static class QuestLoyaltySections
    {
        /// <summary>The published value of a quest in the "Main tasks" section.</summary>
        public const string Main = "Main";

        /// <summary>The published value of a quest in the section of a loyalty level.</summary>
        public static string ForLevel(int level) => $"LL{level}";

        /// <param name="Field">What the quest's wiki page says.</param>
        /// <param name="ServedByApi">Whether the JSON API has a record of the quest.</param>
        internal sealed record Source(DbQuest Row, WikiLoyaltyRequirement Field, bool ServedByApi);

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

                var isMain = quest.Field.HasField
                    && quest.ServedByApi
                    && quest.Row.Trader != null
                    && tradersWithLevels.Contains(quest.Row.Trader);
                quest.Row.LoyaltySection = isMain ? Main : null;
            }
        }
    }

    /// <summary>A quest page whose <c>LL requirement</c> field holds text that is not a level.</summary>
    public class UnexpectedLoyaltyField
    {
        public string Quest { get; set; } = "";
        public string Text { get; set; } = "";
    }
}
