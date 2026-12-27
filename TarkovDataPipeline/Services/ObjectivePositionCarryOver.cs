using System;
using System.Collections.Generic;
using System.Linq;
using TarkovDBEditor.Models;

namespace TarkovDBEditor.Services
{
    /// <summary>
    /// Decides which objective of a refreshed quest keeps each hand-entered map position.
    /// <para>
    /// No source carries these positions, and an objective has no identity of its own: its row key
    /// is its place in the list. The place alone is not enough, because a line that the wiki
    /// inserts or reorders leaves every later position on a different objective. So the text
    /// decides first, and the place only when the text is new. A position whose objective is
    /// unclear is dropped: the player follows the marker, so none is better than a wrong one.
    /// </para>
    /// <para>
    /// The table does not keep places unique, so a row added by hand can repeat one. A place that
    /// several old rows share identifies none of them, and only their text can.
    /// </para>
    /// </summary>
    internal static class ObjectivePositionCarryOver
    {
        /// <param name="Map">The objective's map, or the quest's location when it names none.</param>
        internal sealed record Before(
            int SortOrder, string Description, string? Map, string? LocationPoints, string? OptionalPoints)
        {
            public bool HasPosition => IsPosition(LocationPoints) || IsPosition(OptionalPoints);

            private static bool IsPosition(string? points) =>
                !string.IsNullOrWhiteSpace(points) && points.Trim() != "[]";
        }

        /// <param name="Map">The objective's map, or the quest's location when it names none.</param>
        internal sealed record After(int SortOrder, string Description, string? Map);

        internal enum Outcome
        {
            /// <summary>Same text, same place.</summary>
            Kept,

            /// <summary>Same text, new place.</summary>
            Moved,

            /// <summary>New text at the same place. A person has to read these.</summary>
            Reworded,

            /// <summary>No objective is clearly the same one, or its map changed.</summary>
            Dropped,
        }

        /// <param name="To">
        /// The objective that takes the position. For a dropped position, the objective that would
        /// have taken it on another map, or null when there is none.
        /// </param>
        internal sealed record Decision(Outcome Outcome, Before From, After? To);

        /// <summary>One decision for each position of one quest, in list order.</summary>
        public static List<Decision> Decide(IReadOnlyCollection<Before> before, IReadOnlyCollection<After> after)
        {
            var ambiguous = RepeatedTexts(before.Select(b => b.Description))
                .Union(RepeatedTexts(after.Select(a => a.Description)), StringComparer.Ordinal)
                .ToHashSet(StringComparer.Ordinal);

            var beforeByPlace = before
                .GroupBy(b => b.SortOrder)
                .Where(g => g.Count() == 1)
                .ToDictionary(g => g.Key, g => g.Single());
            var beforeByText = before
                .Where(b => !ambiguous.Contains(TextKey(b.Description)))
                .ToDictionary(b => TextKey(b.Description), StringComparer.Ordinal);

            // By the row itself, because rows can share a place.
            var takenBy = new Dictionary<Before, After>(ReferenceEqualityComparer.Instance);
            var newTexts = new List<After>();

            foreach (var objective in after)
            {
                var text = TextKey(objective.Description);
                if (ambiguous.Contains(text))
                {
                    // Several lines share this text, so only an unmoved one is known to be itself.
                    if (beforeByPlace.TryGetValue(objective.SortOrder, out var samePlace)
                        && TextKey(samePlace.Description) == text)
                    {
                        takenBy[samePlace] = objective;
                    }
                }
                else if (beforeByText.TryGetValue(text, out var sameText))
                {
                    takenBy[sameText] = objective;
                }
                else
                {
                    newTexts.Add(objective);
                }
            }

            // After every match by text, so a new line never takes a position that belongs to an
            // objective further down the list.
            foreach (var objective in newTexts)
            {
                if (beforeByPlace.TryGetValue(objective.SortOrder, out var samePlace)
                    && !ambiguous.Contains(TextKey(samePlace.Description)))
                {
                    takenBy.TryAdd(samePlace, objective);
                }
            }

            return before
                .Where(b => b.HasPosition)
                .OrderBy(b => b.SortOrder)
                .Select(b =>
                {
                    takenBy.TryGetValue(b, out var to);
                    return new Decision(OutcomeOf(b, to), b, to);
                })
                .ToList();
        }

        private static Outcome OutcomeOf(Before from, After? to)
        {
            if (to == null || !MapsOf(from.Map).SetEquals(MapsOf(to.Map)))
                return Outcome.Dropped;
            if (TextKey(from.Description) != TextKey(to.Description))
                return Outcome.Reworded;
            return from.SortOrder == to.SortOrder ? Outcome.Kept : Outcome.Moved;
        }

        private static IEnumerable<string> RepeatedTexts(IEnumerable<string> descriptions) =>
            descriptions.GroupBy(TextKey, StringComparer.Ordinal).Where(g => g.Count() > 1).Select(g => g.Key);

        /// <summary>The text without its case and extra spaces, which a copy edit changes freely.</summary>
        private static string TextKey(string description) =>
            string.Join(' ', description.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
                .ToLowerInvariant();

        /// <summary>
        /// The maps by their standard names, because an objective says "Lab" where the location
        /// of its quest says "The Lab".
        /// </summary>
        private static HashSet<string> MapsOf(string? map) =>
            (map ?? "")
                .Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                .Select(MapConfig.NormalizeMapName)
                .ToHashSet(StringComparer.Ordinal);
    }
}
