using System.Windows;
using System.Windows.Controls;
using TarkovHelper.Models;

namespace TarkovHelper.Pages
{
    /// <summary>
    /// The scrolling part of the quest detail pane: the order of its blocks, when it goes back to
    /// the top, and the keyboard focus after a link (2026-12-27-quest-detail-pane.md, R1 to R4 and
    /// R12). A quest that the player cannot start shows first what holds it. Any other quest shows
    /// its objectives first.
    /// </summary>
    internal sealed class QuestDetailBlocks
    {
        private static readonly string[] ConditionsFirst =
        {
            nameof(QuestListPage.RequirementsSectionWrapper),
            nameof(QuestListPage.PrerequisitesSectionWrapper),
            nameof(QuestListPage.KappaProgressSection),
            nameof(QuestListPage.ObjectivesSection),
            nameof(QuestListPage.RequiredItemsSectionWrapper),
            nameof(QuestListPage.NextQuestsSectionWrapper),
            nameof(QuestListPage.AlternativeQuestsSectionWrapper),
        };

        private static readonly string[] ObjectivesFirst =
        {
            nameof(QuestListPage.ObjectivesSection),
            nameof(QuestListPage.RequiredItemsSectionWrapper),
            nameof(QuestListPage.RequirementsSectionWrapper),
            nameof(QuestListPage.PrerequisitesSectionWrapper),
            nameof(QuestListPage.KappaProgressSection),
            nameof(QuestListPage.NextQuestsSectionWrapper),
            nameof(QuestListPage.AlternativeQuestsSectionWrapper),
        };

        private readonly ScrollViewer _scroller;
        private readonly Panel _blocks;
        private string? _shownQuest;

        /// <param name="scroller">The scrolling part, with the panel of the blocks in it.</param>
        internal QuestDetailBlocks(ScrollViewer scroller)
        {
            _scroller = scroller;
            _blocks = (Panel)scroller.Content;
        }

        /// <summary>The names of the blocks from top to bottom, for a quest with this status.</summary>
        internal static IReadOnlyList<string> OrderFor(QuestStatus status)
            => status is QuestStatus.Locked or QuestStatus.LevelLocked or QuestStatus.Unavailable
                ? ConditionsFirst
                : ObjectivesFirst;

        /// <summary>
        /// Puts the blocks in the order for this status. The pane goes to the top when it changes
        /// to another quest, and when the order changes, because the same position then shows a
        /// different block. Any other call keeps the position: a progress event from the game log
        /// must not move the pane while the player reads it.
        /// </summary>
        /// <param name="quest">
        /// The normalized name of the quest. A reload of the database replaces the quest objects,
        /// so the name says whether the quest is the same.
        /// </param>
        internal void Show(string? quest, QuestStatus status)
        {
            var isSameQuest = quest != null
                && string.Equals(quest, _shownQuest, StringComparison.OrdinalIgnoreCase);
            _shownQuest = quest;

            if (!Reorder(OrderFor(status)) && isSameQuest) return;
            _scroller.ScrollToTop();
        }

        /// <summary>
        /// The pane shows no quest now, so the next one starts at the top, also when it is the
        /// quest that the pane showed before.
        /// </summary>
        internal void Clear() => _shownQuest = null;

        /// <summary>
        /// Opens a quest through a link of the pane. The pane builds its rows again for the quest,
        /// so the link leaves the window, and WPF then gives the keyboard focus to the window
        /// itself: the next Tab would start before the pane. This part of the pane takes the focus
        /// instead. The arrow keys scroll it, and Tab goes to its first stop. A link that opens
        /// without the focus leaves the focus where it is.
        /// </summary>
        internal void OpenFromLink(IInputElement link, Action open)
        {
            var hadFocus = link.IsKeyboardFocused;
            open();
            if (hadFocus) _scroller.Focus();
        }

        /// <returns>False when the blocks are in this order already.</returns>
        private bool Reorder(IReadOnlyList<string> order)
        {
            var blocks = _blocks.Children.Cast<FrameworkElement>().ToList();
            if (blocks.Select(block => block.Name).SequenceEqual(order)) return false;

            _blocks.Children.Clear();
            foreach (var name in order)
                _blocks.Children.Add(blocks.Single(block => block.Name == name));
            return true;
        }
    }
}
