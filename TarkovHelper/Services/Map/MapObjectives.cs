using TarkovHelper.Models;
using TarkovHelper.Models.Map;

namespace TarkovHelper.Services.Map;

/// <summary>
/// The rules that the map's quest markers and its quest drawer share: which objectives are on the
/// map, and which loyalty sections they belong to. Pure, so they are unit-testable without WPF.
/// <para>
/// A "map objective" is an objective of an Active quest that has a position on the selected map.
/// </para>
/// </summary>
public static class MapObjectives
{
    /// <summary>
    /// Whether the objective has a position on the map. The data and the map configuration name
    /// some maps differently ("Lab" and "The Lab" are the key "Labs"), so this compares with the
    /// map's aliases and display name too. An objective without a position is on no map.
    /// </summary>
    public static bool IsOnMap(TaskObjectiveWithLocation objective, MapConfig map)
        => objective.Locations.Any(location => IsOnMap(location, map));

    /// <summary>Whether one position of an objective is on the map.</summary>
    public static bool IsOnMap(QuestObjectiveLocation location, MapConfig map)
        => map.MatchesMapName(location.MapName) || map.MatchesMapName(location.MapNormalizedName);

    /// <summary>
    /// For each section, how many of its quests have an unfinished objective among these. A
    /// section without one is not in the result.
    /// </summary>
    public static IReadOnlyDictionary<LoyaltySection, int> CountUnfinishedQuests(
        IEnumerable<TaskObjectiveWithLocation> mapObjectives)
        => mapObjectives
            .Where(objective => !objective.IsCompleted)
            .GroupBy(objective => objective.Section)
            .ToDictionary(
                section => section.Key,
                section => section.Select(objective => objective.QuestId)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .Count());

    /// <summary>
    /// The objectives of the selected sections. An empty selection selects nothing out: it means
    /// every section.
    /// </summary>
    public static List<TaskObjectiveWithLocation> InSections(
        IEnumerable<TaskObjectiveWithLocation> objectives, IReadOnlySet<LoyaltySection> selected)
        => objectives
            .Where(objective => selected.Count == 0 || selected.Contains(objective.Section))
            .ToList();

    /// <summary>
    /// The order of the drawer's list: by section, then the objectives of this map before the
    /// other maps', then by quest name.
    /// </summary>
    public static IOrderedEnumerable<TaskObjectiveWithLocation> InDrawerOrder(
        IEnumerable<TaskObjectiveWithLocation> objectives, MapConfig? map)
        => objectives
            .OrderBy(objective => LoyaltySections.Rank(objective.Section))
            .ThenBy(objective => map != null && IsOnMap(objective, map) ? 0 : 1)
            .ThenBy(objective => objective.TaskName);
}
