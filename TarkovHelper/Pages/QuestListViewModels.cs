using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using TarkovHelper.Models;
using TarkovHelper.Services;
using TarkovHelper.Services.Settings;

namespace TarkovHelper.Pages
{
    /// <summary>
    /// Quest list view model for display
    /// </summary>
    public class QuestViewModel
    {
        public TarkovTask Task { get; set; } = null!;
        public string DisplayName { get; set; } = string.Empty;
        public string SubtitleName { get; set; } = string.Empty;
        public Visibility SubtitleVisibility { get; set; } = Visibility.Collapsed;
        public string TraderInitial { get; set; } = string.Empty;
        public QuestStatus Status { get; set; }
        public string StatusText { get; set; } = string.Empty;
        public Brush StatusBackground { get; set; } = Brushes.Gray;
        public Visibility CompleteButtonVisibility { get; set; } = Visibility.Visible;
        public bool IsKappaRequired { get; set; }
        public Visibility KappaBadgeVisibility => IsKappaRequired ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>
    /// Required item view model
    /// </summary>
    public class RequiredItemViewModel
    {
        public string DisplayText { get; set; } = string.Empty;
        public bool FoundInRaid { get; set; }
        public Visibility FirVisibility => FoundInRaid ? Visibility.Visible : Visibility.Collapsed;
        public BitmapImage? IconSource { get; set; }
        /// <summary>What the quest does with the item, in the app's language.</summary>
        public string RequirementType { get; set; } = string.Empty;
        public Visibility RequirementTypeVisibility =>
            string.IsNullOrEmpty(RequirementType) ? Visibility.Collapsed : Visibility.Visible;

        // Navigation identifier (use ItemId for cross-tab navigation)
        public string ItemId { get; set; } = string.Empty;

        // Fulfillment status
        public bool IsFulfilled { get; set; }
        public TextDecorationCollection? TextDecorations => IsFulfilled ? System.Windows.TextDecorations.Strikethrough : null;
        public double ItemOpacity => IsFulfilled ? 0.6 : 1.0;
        public Visibility FulfilledVisibility => IsFulfilled ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>
    /// One line in the detail pane's Requirements section: what the quest asks for against what
    /// the profile carries, in the unmet colour while it is not satisfied.
    /// <para>
    /// One shape for every requirement kind: edition, prestige level, faction, player level, Scav
    /// karma and each trader loyalty row. So the section is one list bound to one ItemsControl.
    /// The level and karma lines used to be named TextBlocks with their own inline if/else, their
    /// own visibility bool and their own copy of the "met" rule, which is what made adding loyalty
    /// a third mechanism and grew the section wrapper's visibility a term at a time.
    /// </para>
    /// </summary>
    public class RequirementLineViewModel
    {
        public string DisplayText { get; set; } = string.Empty;
        public Brush Foreground { get; set; } = Brushes.White;

        /// <summary>
        /// The lines one quest shows under Requirements, against the values
        /// <paramref name="settings"/> carries. The edition it needs, the edition it bars, the
        /// prestige level and the faction come first. The player level, the Scav karma and one line
        /// per trader the quest names follow. Empty when it carries none of them, which is what
        /// collapses the section.
        /// The DSP decode count is the one condition of the status walk without a line, because no
        /// published quest has it (2026-12-27-quest-detail-pane.md, D11).
        /// <para>
        /// The order is the badge's own precedence order, so the first unmet line here is the
        /// requirement <c>QuestRequirementBadge</c> names and the top of the list and the badge
        /// tell one story. The loyalty rows keep the order the quest carries them in, established
        /// once by <see cref="QuestDbService.SortIntoBadgeOrder"/> at load: the quest's own trader
        /// first, then the game's trader order. That order does not depend on what the player has
        /// entered, so the list never reshuffles itself as levels are typed in; the met/unmet
        /// colouring is what tells a satisfied line from the one still holding the quest.
        /// </para>
        /// <para>
        /// Every "met" answer comes from <see cref="QuestProgressService"/>, never from a
        /// comparison written here. A line rendered in the met colour beside a locked badge is
        /// exactly what a second copy of the rule produces once the two drift, and the level line
        /// carried such a copy.
        /// </para>
        /// </summary>
        /// <param name="traderDisplayName">
        /// The trader's name in the app's language, given the requirement row. Injected for the
        /// reason the badge injects it: this stays a pure function of its arguments.
        /// </param>
        /// <param name="brushes">
        /// The met and unmet colours, as one value (see <see cref="RequirementLineBrushes"/>).
        /// Injected for the same reason as the resolver, and so a case can hand in two sentinels
        /// and assert by reference which colour a line got.
        /// </param>
        internal static List<RequirementLineViewModel> BuildFor(
            TarkovTask task,
            ProfileSettingsSnapshot settings,
            LocalizationService loc,
            Func<QuestTraderRequirement, string> traderDisplayName,
            RequirementLineBrushes brushes)
        {
            var lines = new List<RequirementLineViewModel>();

            void Add(string text, bool isMet) => lines.Add(new RequirementLineViewModel
            {
                DisplayText = text,
                Foreground = isMet ? brushes.Met : brushes.Unmet,
            });

            // An edition that the app does not know gates nothing, so it has no name and no line.
            if (QuestRequirementBadge.EditionName(task.RequiredEdition) is { } requiredEdition)
            {
                Add(
                    string.Format(loc.RequirementEditionFormat, requiredEdition),
                    QuestProgressService.IsRequiredEditionMet(task, settings));
            }

            if (QuestRequirementBadge.EditionName(task.ExcludedEdition) is { } excludedEdition)
            {
                Add(
                    string.Format(loc.RequirementExcludedEditionFormat, excludedEdition),
                    QuestProgressService.IsExcludedEditionMet(task, settings));
            }

            if (task.RequiredPrestigeLevel.HasValue && task.RequiredPrestigeLevel.Value > 0)
            {
                Add(
                    string.Format(
                        loc.RequirementPrestigeFormat,
                        task.RequiredPrestigeLevel.Value, settings.PrestigeLevelOrDefault),
                    QuestProgressService.IsPrestigeLevelRequirementMet(task, settings));
            }

            if (!string.IsNullOrEmpty(task.Faction))
            {
                // Unlike an unknown edition, an unknown faction does bar the quest, so its line
                // shows the name that the data gives.
                Add(
                    string.Format(
                        loc.RequirementFactionFormat,
                        QuestRequirementBadge.FactionName(task.Faction) ?? task.Faction),
                    QuestProgressService.IsFactionRequirementMet(task, settings));
            }

            if (task.RequiredLevel.HasValue && task.RequiredLevel.Value > 0)
            {
                Add(
                    string.Format(
                        loc.RequirementLevelFormat,
                        task.RequiredLevel.Value, settings.PlayerLevelOrDefault),
                    QuestProgressService.IsLevelRequirementMet(task, settings));
            }

            if (task.RequiredScavKarma.HasValue)
            {
                var requiredKarma = task.RequiredScavKarma.Value;
                // A negative requirement is an upper bound (a "bad karma" quest), so the line
                // shows which way the comparison runs.
                var comparison = requiredKarma < 0 ? "≤" : "≥";
                Add(
                    string.Format(
                        loc.RequirementScavKarmaFormat,
                        comparison, requiredKarma.ToString("0.#"),
                        settings.ScavRepOrDefault.ToString("0.#")),
                    QuestProgressService.IsScavKarmaRequirementMet(task, settings));
            }

            if (task.HasTraderLoyaltyRequirements)
            {
                foreach (var requirement in task.TraderLoyaltyRequirements!)
                {
                    Add(
                        string.Format(
                            loc.RequirementLoyaltyFormat,
                            traderDisplayName(requirement), requirement.Level,
                            settings.TraderLoyalty.LevelOf(requirement.TraderId)),
                        QuestProgressService.IsTraderLoyaltyMet(requirement, settings));
                }
            }

            return lines;
        }
    }

    /// <summary>What a row of the detail pane that names a quest starts with.</summary>
    public enum QuestLinkLead
    {
        /// <summary>Nothing, as in the warning and in Other Choices.</summary>
        None,

        /// <summary>A bullet, as the rows of a list block have.</summary>
        Bullet,

        /// <summary>The word OR, for the second and each later row of an OR group.</summary>
        Or,
    }

    /// <summary>
    /// One quest that the detail pane names: a prerequisite, a next quest or an other choice. All
    /// of them have one shape and one row template (QuestLinkRow in QuestListPage.xaml). Every
    /// quest name of the pane is therefore the same link (2026-12-27-quest-detail-pane.md, R12).
    /// </summary>
    public class QuestLinkViewModel
    {
        public TarkovTask Task { get; set; } = null!;
        public string DisplayName { get; set; } = string.Empty;

        /// <summary>The quest's trader, or empty in a block that does not name one.</summary>
        public string TraderName { get; set; } = string.Empty;

        /// <summary>
        /// The trader as it follows the name, with the space before it: the two are one text, so
        /// they wrap as one.
        /// </summary>
        public string TraderSuffix => TraderName.Length > 0 ? $" ({TraderName})" : string.Empty;

        public string StatusText { get; set; } = string.Empty;
        public Brush StatusBackground { get; set; } = Brushes.Gray;

        public QuestLinkLead Lead { get; set; }
        public Visibility BulletVisibility => Lead == QuestLinkLead.Bullet ? Visibility.Visible : Visibility.Collapsed;
        public Visibility OrSeparatorVisibility => Lead == QuestLinkLead.Or ? Visibility.Visible : Visibility.Collapsed;

        /// <summary>
        /// The line under the name when the prerequisite is not a plain completion, in the app's
        /// language. Empty for a plain one.
        /// </summary>
        public string Note { get; set; } = string.Empty;
        public Visibility NoteVisibility => Note.Length > 0 ? Visibility.Visible : Visibility.Collapsed;

        /// <summary>
        /// The rows of the Next Quests block: the quests that name <paramref name="shown"/> as a
        /// prerequisite, in the order of the flat quest list. The note says what must happen to
        /// the shown quest when that is not its completion.
        /// </summary>
        /// <param name="followUps">The quests that the shown quest leads to directly.</param>
        /// <param name="resolve">The quest that a requirement row names, or null.</param>
        /// <param name="link">The row for one quest, with its name and badge of this pass.</param>
        internal static List<QuestLinkViewModel> NextQuests(
            TarkovTask shown,
            IEnumerable<TarkovTask> followUps,
            Func<TaskRequirement, TarkovTask?> resolve,
            Func<TarkovTask, QuestLinkViewModel> link,
            IReadOnlyDictionary<string, int> unlockRank,
            LocalizationService loc)
            => followUps
                .OrderBy(quest => QuestListRows.RankOf(quest, unlockRank))
                .Select(quest =>
                {
                    var requirement = quest.TaskRequirements?.FirstOrDefault(row => string.Equals(
                        resolve(row)?.NormalizedName, shown.NormalizedName, StringComparison.OrdinalIgnoreCase));
                    var item = link(quest);
                    item.Lead = QuestLinkLead.Bullet;
                    item.Note = loc.GetNextQuestNote(
                        requirement?.Condition ?? PrerequisiteCondition.Completed);
                    return item;
                })
                .ToList();
    }

    /// <summary>
    /// Prerequisite group view model for displaying OR/AND grouped prerequisites
    /// </summary>
    public class PrerequisiteGroupViewModel
    {
        public int GroupId { get; set; }
        public bool IsOrGroup => GroupId > 0;
        /// <summary>The heading of an OR group, in the app's language.</summary>
        public string OrGroupLabel { get; set; } = string.Empty;
        public Visibility OrLabelVisibility => IsOrGroup ? Visibility.Visible : Visibility.Collapsed;
        public Brush OrGroupBackground => IsOrGroup ? new SolidColorBrush(Color.FromArgb(30, 33, 150, 243)) : Brushes.Transparent;
        public List<QuestLinkViewModel> Items { get; set; } = new();

        /// <summary>
        /// The groups of the Prerequisites block for one quest, in the order the pane has always
        /// had. Each requirement that must be met on its own comes first, then the OR groups. A row
        /// whose quest is not in the loaded data has nothing to open and is left out.
        /// </summary>
        /// <param name="resolve">The quest that a requirement row names, or null.</param>
        /// <param name="link">The row for one quest, with its name and badge of this pass.</param>
        internal static List<PrerequisiteGroupViewModel> BuildFor(
            TarkovTask task,
            Func<TaskRequirement, TarkovTask?> resolve,
            Func<TarkovTask, QuestLinkViewModel> link,
            LocalizationService loc)
        {
            var requirements = task.TaskRequirements ?? new List<TaskRequirement>();
            var groups = new List<PrerequisiteGroupViewModel>();

            void Add(int groupId, IEnumerable<TaskRequirement> rows)
            {
                var items = new List<QuestLinkViewModel>();
                foreach (var row in rows)
                {
                    if (resolve(row) is not { } quest) continue;

                    var item = link(quest);
                    item.Lead = items.Count > 0 ? QuestLinkLead.Or : QuestLinkLead.Bullet;
                    item.Note = loc.GetPrerequisiteNote(row.Condition);
                    items.Add(item);
                }

                if (items.Count == 0) return;
                groups.Add(new PrerequisiteGroupViewModel
                {
                    GroupId = groupId,
                    OrGroupLabel = loc.QuestDetailOrGroup,
                    Items = items,
                });
            }

            // GroupId 0 is AND, so each of these is a group of its own.
            foreach (var requirement in requirements.Where(r => r.GroupId == 0))
                Add(0, new[] { requirement });

            // An OR group of one row offers no choice, so it shows as a plain requirement.
            foreach (var group in requirements.Where(r => r.GroupId > 0).GroupBy(r => r.GroupId))
                Add(group.Count() == 1 ? 0 : group.Key, group);

            return groups;
        }
    }
}
