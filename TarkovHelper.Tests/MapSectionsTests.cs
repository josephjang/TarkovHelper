using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Xml.Linq;
using TarkovHelper.Models;
using TarkovHelper.Models.Map;
using TarkovHelper.Pages.Map;
using TarkovHelper.Pages.Map.Components;
using TarkovHelper.Services;
using TarkovHelper.Services.Map;
using TarkovHelper.Services.Settings;
// The test project also references WinForms (for TarkovDBEditor); disambiguate.
using Button = System.Windows.Controls.Button;
using ButtonBase = System.Windows.Controls.Primitives.ButtonBase;
using Ellipse = System.Windows.Shapes.Ellipse;

namespace TarkovHelper.Tests;

/// <summary>
/// The loyalty sections on the map (R13 to R18, R21, R22): which objectives count, what the
/// selection leaves out, the hint, and the order of the drawer's list.
/// </summary>
// The marker and layout cases join an STA thread.
[Collection(SchedulingSensitiveCollection.Name)]
public sealed class MapSectionsTests
{
    private static readonly IReadOnlySet<LoyaltySection> NoSelection = new HashSet<LoyaltySection>();

    /// <summary>The map configuration that the app ships, which holds the aliases.</summary>
    internal static readonly List<MapConfig> Maps = JsonSerializer.Deserialize<MapConfigList>(
        SourceGuards.Read("TarkovHelper", "Assets", "DB", "Data", "map_configs.json"),
        new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!.Maps;

    private static MapConfig Map(string key) => Maps.Single(m => m.Key == key);

    private static IReadOnlySet<LoyaltySection> Select(params LoyaltySection[] sections) => sections.ToHashSet();

    /// <summary>An objective of <paramref name="quest"/>. A null map means no known position.</summary>
    private static TaskObjectiveWithLocation Objective(
        string quest, LoyaltySection section, string? map = "Customs", bool done = false, string id = "")
        => new()
        {
            ObjectiveId = $"{quest}-{id}",
            QuestId = quest,
            TaskName = quest,
            TaskNormalizedName = quest,
            Section = section,
            IsCompleted = done,
            Locations = map == null
                ? new List<QuestObjectiveLocation>()
                : new List<QuestObjectiveLocation> { new() { MapName = map, MapNormalizedName = map.ToLowerInvariant() } },
        };

    // ---- On this map ---------------------------------------------------------------------

    /// <summary>
    /// The published data says "Lab", "The Lab" and "The Labyrinth"; the map keys are "Labs" and
    /// "Labyrinth". A comparison with the key alone hid these objectives in the drawer while the
    /// map drew them.
    /// </summary>
    [Theory]
    [InlineData("Lab", "Labs")]
    [InlineData("The Lab", "Labs")]
    [InlineData("The Labyrinth", "Labyrinth")]
    [InlineData("Streets of Tarkov", "StreetsOfTarkov")]
    [InlineData("Ground Zero", "GroundZero")]
    [InlineData("Customs", "Customs")]
    public void An_objective_is_on_the_map_that_goes_by_its_name(string publishedName, string mapKey)
    {
        var objective = Objective("quest", LoyaltySection.LL1, publishedName);

        Assert.Equal(new[] { mapKey }, Maps.Where(map => MapObjectives.IsOnMap(objective, map)).Select(map => map.Key));
    }

    /// <summary>
    /// An objective can have positions on more than one map. The page looks up the position on the
    /// current map for the floor badge, the floor change and the centering, by the same names.
    /// </summary>
    [Theory]
    [InlineData("Lab", "lab", "Labs")]
    [InlineData("The Lab", "the-lab", "Labs")]
    [InlineData("The Labyrinth", "the-labyrinth", "Labyrinth")]
    [InlineData("Streets of Tarkov", "streets-of-tarkov", "StreetsOfTarkov")]
    [InlineData("Ground Zero", "ground-zero", "GroundZero")]
    public void A_position_is_on_the_map_that_goes_by_its_name(string publishedName, string normalizedName, string mapKey)
    {
        var elsewhere = new QuestObjectiveLocation { MapName = "Woods", MapNormalizedName = "woods" };
        var here = new QuestObjectiveLocation { MapName = publishedName, MapNormalizedName = normalizedName };

        var onMap = new[] { elsewhere, here }.Where(location => MapObjectives.IsOnMap(location, Map(mapKey)));

        Assert.Same(here, Assert.Single(onMap));
    }

    /// <summary>
    /// A comparison of a position with the raw map key misses these maps: the drawer listed the
    /// objective, but a click did not center the map on it. The page cannot be built in a unit
    /// test, so this reads its source.
    /// </summary>
    [Fact]
    public void The_page_never_compares_a_position_with_the_raw_map_key()
    {
        var page = SourceGuards.Read("TarkovHelper", "Pages", "Map", "MapPage.xaml.cs");

        Assert.DoesNotMatch(@"\.Map(Normalized)?Name\??\.Equals\(", page);
        Assert.Equal(4, Regex.Matches(page, @"MapObjectives\.IsOnMap\(l, (config|currentMap)\)").Count);
    }

    [Fact]
    public void An_objective_without_a_position_is_on_no_map()
    {
        var objective = Objective("quest", LoyaltySection.LL1, map: null);

        Assert.DoesNotContain(Maps, map => MapObjectives.IsOnMap(objective, map));
    }

    // ---- What the page collects ----------------------------------------------------------

    /// <summary>One map objective per quest, unless the test names more.</summary>
    private sealed record Quest(
        string Id, LoyaltySection Section, string? Map = "Customs", QuestStatus? Recorded = null, params string[] DoneObjectives)
    {
        /// <summary>The map of the objective "b" when it is not on <see cref="Map"/>.</summary>
        public string? MapOfB { get; init; }
    }

    /// <summary>
    /// The page's marker manager over real services with seeded data: no database, no map files.
    /// Each quest has two objectives, "a" and "b", at a position when the quest has a map.
    /// Returns the manager and the canvas that it draws on. Needs an STA thread.
    /// </summary>
    private static (MapQuestMarkerManager Manager, Canvas Canvas) Manager(params Quest[] quests)
    {
        var (objectiveService, progressService) = Services(quests);
        var tracker = TestReflection.Uninitialized<MapTrackerService>();
        TestReflection.SetPrivateField(tracker, "_settings", new MapTrackerSettings());
        TestReflection.SetPrivateField(tracker, "_transformer", new MapCoordinateTransformer(Maps));

        var canvas = new Canvas();
        var manager = new MapQuestMarkerManager(
            canvas, tracker, objectiveService, progressService, TestLocalization.WithLanguage(AppLanguage.EN));
        // Without names the manager does not ask the running application to group the markers.
        manager.SetQuestMarkerStyle(QuestMarkerStyle.Default);
        manager.SetCurrentMap("Customs");
        return (manager, canvas);
    }

    /// <summary>The services behind <see cref="Manager"/>, which the drawer reads too.</summary>
    private static (QuestObjectiveService Objectives, QuestProgressService Progress) Services(params Quest[] quests)
    {
        var tasks = quests.Select(q => new TarkovTask
        {
            Ids = new List<string> { q.Id },
            Name = q.Id,
            NormalizedName = q.Id,
            Trader = "Prapor",
            LoyaltySection = q.Section,
        }).ToArray();
        var snapshot = ProgressSnapshot.From(
            "pve", 1,
            quests.Where(q => q.Recorded != null).ToDictionary(q => q.Id, q => q.Recorded!.Value),
            quests.SelectMany(q => q.DoneObjectives.Select(o => $"id:{q.Id}-{o}")).ToDictionary(k => k, _ => true));

        var objectives = quests.SelectMany(q => new[] { "a", "b" }.Select(suffix => new QuestObjective
        {
            Id = $"{q.Id}-{suffix}",
            QuestId = q.Id,
            QuestName = q.Id,
            Description = suffix,
            // The map alone is no position: the published data names a map for many objectives
            // whose place nobody has recorded.
            MapName = (suffix == "b" ? q.MapOfB : null) ?? q.Map ?? "Customs",
            LocationPoints = q.Map == null
                ? new List<LocationPoint>()
                : new List<LocationPoint> { new() { X = 1, Y = 0, Z = 1 } },
        })).ToList();
        var objectiveDb = TestReflection.Uninitialized<QuestObjectiveDbService>();
        TestReflection.SetPrivateField(objectiveDb, "_allObjectives", objectives);
        TestReflection.SetPrivateField(objectiveDb, "_isLoaded", true);
        var objectiveService = TestReflection.Uninitialized<QuestObjectiveService>();
        TestReflection.SetPrivateField(objectiveService, "_objectiveService", objectiveDb);

        return (objectiveService, ProgressServiceHarness.Create(new ProgressStoreFake(), snapshot, tasks));
    }

    private static string[] QuestsOf(MapQuestMarkerManager manager)
        => manager.GetCurrentMapObjectives().Select(o => o.QuestId).Distinct().ToArray();

    /// <summary>R13: the number on a chip.</summary>
    [Fact]
    public void A_chip_counts_the_quests_with_an_unfinished_objective_on_the_map()
    {
        var counts = StaThread.Run(() =>
        {
            var (manager, _) = Manager(
                new Quest("two-open", LoyaltySection.LL1),
                new Quest("one-open", LoyaltySection.LL1, DoneObjectives: "a"),
                new Quest("all-done", LoyaltySection.LL1, DoneObjectives: new[] { "a", "b" }),
                new Quest("no-position", LoyaltySection.LL2, Map: null),
                new Quest("other-map", LoyaltySection.LL3, Map: "Woods"),
                new Quest("finished-quest", LoyaltySection.LL4, Recorded: QuestStatus.Done),
                new Quest("main", LoyaltySection.Main),
                new Quest("no-section", LoyaltySection.Other));
            manager.RefreshMarkers();
            return manager.UnfinishedQuestsBySection!;
        });

        Assert.Equal(
            new Dictionary<LoyaltySection, int>
            {
                [LoyaltySection.LL1] = 2, [LoyaltySection.Main] = 1, [LoyaltySection.Other] = 1,
            },
            counts.ToDictionary(c => c.Key, c => c.Value));
    }

    /// <summary>R14, R22: the drawer and the markers hold the selected sections, the counts all of them.</summary>
    [Fact]
    public void A_selection_limits_the_objectives_and_the_markers_but_not_the_counts()
    {
        var (all, allMarkers, selected, selectedMarkers, counted) = StaThread.Run(() =>
        {
            var (manager, canvas) = Manager(
                new Quest("one", LoyaltySection.LL1), new Quest("two", LoyaltySection.LL2),
                new Quest("three", LoyaltySection.LL3), new Quest("main", LoyaltySection.Main));
            manager.RefreshMarkers();
            var before = (QuestsOf(manager), canvas.Children.Count);
            manager.SetSelectedSections(Select(LoyaltySection.LL3, LoyaltySection.LL1));
            manager.RefreshMarkers();
            return (before.Item1, before.Count, QuestsOf(manager), canvas.Children.Count,
                manager.UnfinishedQuestsBySection!.Count);
        });

        Assert.Equal(new[] { "one", "two", "three", "main" }, all);
        Assert.Equal(8, allMarkers);
        Assert.Equal(new[] { "one", "three" }, selected);
        Assert.Equal(4, selectedMarkers);
        Assert.Equal(4, counted);
    }

    /// <summary>
    /// R18: the markers combine the selection with "hide completed objectives". The drawer keeps
    /// the completed objective, because its own status filter decides there.
    /// </summary>
    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 2)]
    public void Only_the_markers_follow_the_setting_that_hides_completed_objectives(bool hide, int markers)
    {
        var (listed, drawn) = StaThread.Run(() =>
        {
            var (manager, canvas) = Manager(new Quest("quest", LoyaltySection.LL1, DoneObjectives: "a"));
            manager.SetHideCompletedObjectives(hide);
            manager.RefreshMarkers();
            return (manager.GetCurrentMapObjectives().Count, canvas.Children.Count);
        });

        Assert.Equal(2, listed);
        Assert.Equal(markers, drawn);
    }

    /// <summary>R21: the drawer follows a map change while the quest markers are switched off.</summary>
    [Fact]
    public void The_objectives_follow_the_map_while_the_markers_are_off()
    {
        var (quests, counts, whileOff, whenOn) = StaThread.Run(() =>
        {
            var (manager, canvas) = Manager(
                new Quest("customs", LoyaltySection.LL1), new Quest("lab", LoyaltySection.LL4, Map: "The Lab"));
            manager.RefreshMarkers();
            manager.SetShowQuestMarkers(false);
            manager.SetCurrentMap("Labs");
            manager.RefreshMarkers();
            var off = (QuestsOf(manager), manager.UnfinishedQuestsBySection!, canvas.Children.Count);
            manager.SetShowQuestMarkers(true);
            manager.RefreshMarkers();
            return (off.Item1, off.Item2, off.Count, canvas.Children.Count);
        });

        Assert.Equal(new[] { "lab" }, quests);
        Assert.Equal(new[] { LoyaltySection.LL4 }, counts.Keys);
        Assert.Equal(0, whileOff);
        Assert.Equal(2, whenOn);
    }

    /// <summary>
    /// The drawer lists every objective of the quests on the map, also those on another map or
    /// without a position, with the same completion and section as the markers.
    /// </summary>
    [Fact]
    public void The_drawer_reads_every_objective_of_the_active_quests_it_names()
    {
        var (objectives, progress) = Services(
            new Quest("two-maps", LoyaltySection.LL3, DoneObjectives: "b") { MapOfB = "Woods" },
            new Quest("finished", LoyaltySection.LL1, Recorded: QuestStatus.Done),
            new Quest("not-asked-for", LoyaltySection.LL2),
            new Quest("no-position", LoyaltySection.Main, Map: null));

        // The page passes one id per map objective, so an id can come twice.
        var listed = objectives.GetActiveObjectivesForQuests(
            new[] { "no-position", "TWO-MAPS", "two-maps", "finished", "unknown" }, progress);

        Assert.Equal(
            new[]
            {
                ("two-maps-a", LoyaltySection.LL3, false), ("two-maps-b", LoyaltySection.LL3, true),
                ("no-position-a", LoyaltySection.Main, false), ("no-position-b", LoyaltySection.Main, false),
            },
            listed.Select(o => (o.ObjectiveId, o.Section, o.IsCompleted)));
        Assert.Equal(
            new[] { "Customs", "Woods" }, listed.SelectMany(o => o.Locations).Select(location => location.MapName));
        Assert.Empty(objectives.GetActiveObjectivesForQuests(Array.Empty<string>(), progress));

        // The markers take the same quest, without its objective on the other map.
        Assert.Equal(
            new[] { "two-maps-a", "not-asked-for-a", "not-asked-for-b" },
            objectives.GetActiveObjectivesForMap(Map("Customs"), progress).Select(o => o.ObjectiveId));
    }

    /// <summary>
    /// A refresh draws new markers. The drawer still shows the objective as selected then, so its
    /// marker must have the ring again, whatever asked for the refresh.
    /// </summary>
    [Fact]
    public void A_refresh_keeps_the_ring_on_the_marker_of_the_selected_objective()
    {
        var (selected, refreshed, leftOut, back) = StaThread.Run(() =>
        {
            var (manager, canvas) = Manager(
                new Quest("one", LoyaltySection.LL1), new Quest("two", LoyaltySection.LL2));
            manager.RefreshMarkers();
            manager.SetSelectedObjective(manager.GetCurrentMapObjectives().Single(o => o.ObjectiveId == "two-b"));
            var before = RingedObjectives(canvas);

            string[] RingsWith(params LoyaltySection[] sections)
            {
                manager.SetSelectedSections(Select(sections));
                manager.RefreshMarkers();
                return RingedObjectives(canvas);
            }

            return (before, RingsWith(LoyaltySection.LL2), RingsWith(LoyaltySection.LL1), RingsWith());
        });

        Assert.Equal(new[] { "two-b" }, selected);
        Assert.Equal(new[] { "two-b" }, refreshed);
        Assert.Empty(leftOut);
        Assert.Equal(new[] { "two-b" }, back);
    }

    /// <summary>The objective of each highlight ring on the canvas.</summary>
    private static string[] RingedObjectives(Canvas canvas)
        => canvas.Children.OfType<Canvas>()
            .SelectMany(marker => marker.Children.OfType<Ellipse>()
                .Where(shape => shape.Tag as string == "HighlightRing")
                .Select(_ => ((TaskObjectiveWithLocation)marker.Tag).ObjectiveId))
            .ToArray();

    // ---- Chips and hint ------------------------------------------------------------------

    private static Dictionary<LoyaltySection, int> Counts(params (LoyaltySection Section, int Quests)[] counts)
        => counts.ToDictionary(c => c.Section, c => c.Quests);

    private static MapSectionFilter Filter(
        IReadOnlySet<LoyaltySection> selected, IReadOnlyDictionary<LoyaltySection, int>? counts, bool hasSections = true)
    {
        var filter = new MapSectionFilter();
        filter.Update(hasSections, selected, counts, AppLanguage.EN);
        return filter;
    }

    [Fact]
    public void There_is_one_chip_per_section_in_the_order_of_the_quest_list()
    {
        var filter = Filter(Select(LoyaltySection.LL2), Counts((LoyaltySection.LL2, 11), (LoyaltySection.Other, 1)));

        Assert.True(filter.IsAvailable);
        Assert.Equal(
            new[] { "LL1 0", "LL2 11", "LL3 0", "LL4 0", "Main tasks 0", "Other 1" },
            filter.Chips.Select(c => c.AccessibleName));
        Assert.Equal(new[] { LoyaltySection.LL2 }, filter.Chips.Where(c => c.IsSelected).Select(c => c.Section));
        Assert.Equal(
            new[] { LoyaltySection.LL2, LoyaltySection.Other }, filter.Chips.Where(c => !c.IsEmpty).Select(c => c.Section));
        Assert.True(filter.HasSelection);
        Assert.False(filter.ShowsHint);
    }

    /// <summary>R16.</summary>
    [Fact]
    public void The_hint_names_each_section_that_has_unfinished_markers_and_a_click_adds_it()
    {
        var counts = Counts((LoyaltySection.Main, 1), (LoyaltySection.LL3, 6));
        var selected = Select(LoyaltySection.LL1, LoyaltySection.LL2);

        var filter = Filter(selected, counts);

        Assert.True(filter.ShowsHint);
        Assert.Equal(
            "The selected sections have no unfinished markers on this map. These sections have some:", filter.Hint);
        Assert.Equal(new[] { "Add LL3 (6 quests)", "Add Main tasks (1 quest)" }, filter.Offers.Select(o => o.Text));

        // The click: the section joins the selection, and with it the hint is gone.
        var added = MapSectionFilter.Toggled(selected, filter.Offers[0].Section);
        Assert.Equal(Select(LoyaltySection.LL1, LoyaltySection.LL2, LoyaltySection.LL3), added);
        filter.Update(true, added, counts, AppLanguage.EN);
        Assert.False(filter.ShowsHint);
        Assert.Empty(filter.Offers);
        Assert.True(filter.HasSelection);
    }

    [Fact]
    public void The_hint_stands_alone_when_no_section_has_unfinished_markers()
    {
        var filter = Filter(Select(LoyaltySection.LL1), Counts());

        Assert.Equal("The selected sections have no unfinished markers on this map.", filter.Hint);
        Assert.Empty(filter.Offers);
    }

    /// <summary>
    /// R16: the hint counts unfinished objectives, whatever the setting that hides completed ones
    /// says. With the setting off the map still draws markers, so the text must not deny them.
    /// </summary>
    [Theory]
    [InlineData(true, 0)]
    [InlineData(false, 2)]
    public void The_hint_speaks_of_unfinished_markers_whether_completed_ones_are_drawn_or_not(bool hide, int drawn)
    {
        var (markers, counts) = StaThread.Run(() =>
        {
            var (manager, canvas) = Manager(
                new Quest("done", LoyaltySection.LL1, DoneObjectives: new[] { "a", "b" }),
                new Quest("open", LoyaltySection.LL3));
            manager.SetHideCompletedObjectives(hide);
            manager.SetSelectedSections(Select(LoyaltySection.LL1));
            manager.RefreshMarkers();
            return (canvas.Children.Count, manager.UnfinishedQuestsBySection!);
        });

        var filter = Filter(Select(LoyaltySection.LL1), counts);

        Assert.Equal(drawn, markers);
        Assert.Contains("no unfinished markers", filter.Hint);
        Assert.Equal(new[] { LoyaltySection.LL3 }, filter.Offers.Select(o => o.Section));
    }

    /// <summary>R16: the Korean and Japanese texts say "unfinished" too.</summary>
    [Theory]
    [InlineData(AppLanguage.KO, "이 맵에는 선택한 섹션의 미완료 마커가 없습니다.", " 미완료 마커가 있는 섹션:")]
    [InlineData(AppLanguage.JA, "選択したセクションの未完了のマーカーは、このマップにありません。", "未完了のマーカーがあるセクション:")]
    public void The_hint_says_unfinished_in_every_language(AppLanguage language, string hint, string namesSections)
    {
        Assert.Equal(hint, LocalizationService.GetMapSectionHint(language, namesSections: false));
        Assert.Equal(hint + namesSections, LocalizationService.GetMapSectionHint(language, namesSections: true));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void There_is_no_hint_without_a_selection_or_before_the_objectives_are_loaded(bool isLoaded)
    {
        var filter = isLoaded
            ? Filter(NoSelection, Counts((LoyaltySection.LL3, 6)))
            : Filter(Select(LoyaltySection.LL1), counts: null);

        Assert.False(filter.ShowsHint);
    }

    /// <summary>
    /// R5: a database without the column hides the chips and applies no selection. R21: a data
    /// update that adds the column brings both back, with the selection that stayed stored.
    /// </summary>
    [Fact]
    public void Without_the_column_a_stored_selection_does_nothing_until_the_data_has_sections()
    {
        var stored = Select(LoyaltySection.LL2);
        var everythingInOther = Counts((LoyaltySection.Other, 9));

        Assert.Empty(MapSectionFilter.AppliedSelection(stored, hasSections: false));
        var filter = Filter(
            MapSectionFilter.AppliedSelection(stored, hasSections: false), everythingInOther, hasSections: false);
        Assert.False(filter.IsAvailable);
        Assert.False(filter.HasSelection);
        Assert.False(filter.ShowsHint);
        Assert.DoesNotContain(filter.Chips, c => c.IsSelected);

        filter.Update(
            hasSections: true, MapSectionFilter.AppliedSelection(stored, hasSections: true),
            Counts((LoyaltySection.LL2, 4)), AppLanguage.EN);
        Assert.True(filter.IsAvailable);
        Assert.True(filter.HasSelection);
        Assert.Equal(new[] { "LL2 4" }, filter.Chips.Where(c => c.IsSelected).Select(c => c.AccessibleName));
    }

    /// <summary>A refresh must not replace the button that has the keyboard focus.</summary>
    [Fact]
    public void A_refresh_changes_the_chips_in_place_and_tells_the_drawer()
    {
        var filter = Filter(NoSelection, Counts((LoyaltySection.LL1, 1)));
        var chips = filter.Chips.ToArray();
        var changed = new List<string?>();
        chips[0].PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        filter.Update(true, Select(LoyaltySection.LL1), Counts(), AppLanguage.EN);
        var offers = filter.Offers;
        filter.Update(true, Select(LoyaltySection.LL1), Counts(), AppLanguage.EN);

        Assert.Equal(chips, filter.Chips);
        Assert.Equal(new[] { "Count", "IsEmpty", "AccessibleName", "IsSelected" }, changed);
        Assert.Same(offers, filter.Offers);
    }

    [Fact]
    public void A_chip_click_adds_a_section_and_a_second_click_removes_it()
    {
        var once = MapSectionFilter.Toggled(NoSelection, LoyaltySection.LL4);
        Assert.Equal(new[] { LoyaltySection.LL4 }, once);
        Assert.Empty(MapSectionFilter.Toggled(once, LoyaltySection.LL4));
        Assert.Empty(NoSelection);
    }

    // ---- The drawer's list ---------------------------------------------------------------

    private static QuestObjectiveViewModel Row(TaskObjectiveWithLocation objective, string? label = null)
        => new(objective, TestLocalization.WithLanguage(AppLanguage.EN), progressService: null, isSelected: false,
            isOnCurrentMap: true, currentFloorId: null, floorIndicator: null, sectionLabel: label);

    /// <summary>R17: the section decides first, with the "Group" checkbox on or off.</summary>
    [Fact]
    public void The_drawer_orders_quests_by_section_before_its_own_order()
    {
        var objectives = new[]
        {
            Objective("a-other", LoyaltySection.Other), Objective("b-main", LoyaltySection.Main),
            Objective("z-one", LoyaltySection.LL1), Objective("y-one", LoyaltySection.LL1),
            Objective("a-one-elsewhere", LoyaltySection.LL1, map: "Woods"), Objective("c-four", LoyaltySection.LL4),
        };
        var expected = new[] { "y-one", "z-one", "a-one-elsewhere", "c-four", "b-main", "a-other" };

        var flat = MapObjectives.InDrawerOrder(objectives, Map("Customs")).ToList();
        Assert.Equal(expected, flat.Select(o => o.QuestId));

        // The groups sort by quest name and section, whatever order the objectives come in.
        var grouped = MapPage.ApplyQuestGrouping(
            objectives.Select(o => Row(o, label: $"[{o.Section}]")).ToList(), id => $"wiki/{id}");
        Assert.Equal(
            new[] { "a-one-elsewhere", "y-one", "z-one", "c-four", "b-main", "a-other" },
            grouped.OfType<QuestGroupHeader>().Select(h => h.QuestName));
        Assert.Equal(
            new[] { "[LL1]", "[LL1]", "[LL1]", "[LL4]", "[Main]", "[Other]" },
            grouped.OfType<QuestGroupHeader>().Select(h => h.SectionLabel));
        Assert.Equal("wiki/a-one-elsewhere", grouped.OfType<QuestGroupHeader>().First().WikiLink);
    }

    [Fact]
    public void Without_sections_the_drawer_keeps_its_old_order()
    {
        var objectives = new[]
        {
            Objective("b", LoyaltySection.Other), Objective("a-elsewhere", LoyaltySection.Other, map: "Woods"),
            Objective("a", LoyaltySection.Other),
        };

        Assert.Equal(
            new[] { "a", "b", "a-elsewhere" },
            MapObjectives.InDrawerOrder(objectives, Map("Customs")).Select(o => o.QuestId));
    }

    // ---- Texts and layout ----------------------------------------------------------------

    /// <summary>R19: the chips use LL1 to LL4 in every language, and the headers' words for the rest.</summary>
    [Theory]
    [InlineData(AppLanguage.EN, "LL1,LL2,LL3,LL4,Main tasks,Other")]
    [InlineData(AppLanguage.KO, "LL1,LL2,LL3,LL4,주요 임무,기타")]
    [InlineData(AppLanguage.JA, "LL1,LL2,LL3,LL4,メインタスク,その他")]
    public void The_chips_have_short_names(AppLanguage language, string names)
        => Assert.Equal(
            names.Split(','),
            LoyaltySections.InOrder.Select(s => LocalizationService.GetLoyaltySectionShortName(language, s)));

    [Fact]
    public void Every_new_text_of_the_drawer_exists_in_three_languages()
    {
        var texts = new Func<AppLanguage, string>[]
        {
            LocalizationService.GetMapSectionSelectionNote,
            language => LocalizationService.GetMapSectionHint(language, namesSections: true),
            language => LocalizationService.GetMapSectionHint(language, namesSections: false),
            language => LocalizationService.FormatAddMapSection(language, LoyaltySection.LL3, 6),
        };

        Assert.All(texts, text =>
        {
            var perLanguage = new[] { AppLanguage.EN, AppLanguage.KO, AppLanguage.JA }.Select(text).ToList();
            Assert.Equal(3, perLanguage.Distinct().Count());
            Assert.All(perLanguage, t => Assert.False(string.IsNullOrWhiteSpace(t)));
        });
        Assert.All(new[] { AppLanguage.EN, AppLanguage.KO, AppLanguage.JA }, language =>
        {
            var offer = LocalizationService.FormatAddMapSection(language, LoyaltySection.LL3, 6);
            Assert.Contains("LL3", offer);
            Assert.Contains("6", offer);
        });
    }

    /// <summary>The page's own markup, at the smallest width that the splitter allows the drawer.</summary>
    [Theory]
    [InlineData(AppLanguage.EN)]
    [InlineData(AppLanguage.KO)]
    [InlineData(AppLanguage.JA)]
    public void The_chips_and_the_hint_fit_the_narrowest_drawer(AppLanguage language)
    {
        // QuestDrawerColumn.MinWidth less the padding of the drawer's header.
        const double width = 250 - 20;

        var bounds = StaThread.Run(() =>
        {
            var page = XDocument.Parse(SourceGuards.Read("TarkovHelper", "Pages", "Map", "MapPage.xaml"));
            XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
            XElement ByName(string attribute, string name)
            {
                var element = page.Descendants().Single(e => (string?)e.Attribute(x + attribute) == name);
                element.DescendantsAndSelf().Attributes()
                    .Where(a => a.Name.LocalName is "Click" or "Checked" or "Unchecked").Remove();
                return element;
            }

            var panel = new XElement(XName.Get("StackPanel", "http://schemas.microsoft.com/winfx/2006/xaml/presentation"),
                ByName("Name", "SectionFilterPanel"), ByName("Name", "SectionHintPanel"));
            var root = QuestListFitTests.Parse(ByName("Key", "SectionChipStyle"), panel);
            QuestListFitTests.Dress(root, language, SettingsService.MaxFontSize);

            var filter = new MapSectionFilter();
            filter.Update(true, Select(LoyaltySection.LL1),
                LoyaltySections.InOrder.Skip(1).ToDictionary(s => s, _ => 88), language);
            root.DataContext = filter;
            QuestListFitTests.Arrange(root, width);

            return QuestListFitTests.Descendants<ButtonBase>(root)
                .Select(b => (
                    Name: b is Button ? "offer" : "chip",
                    Bounds: QuestListFitTests.BoundsOf(b, root),
                    // Text that does not fit is clipped inside its button.
                    TextFits: QuestListFitTests.Descendants<TextBlock>(b).All(t =>
                        QuestListFitTests.BoundsOf(b, root).Contains(QuestListFitTests.BoundsOf(t, root))
                        && t.DesiredSize.Width <= t.ActualWidth + t.Margin.Left + t.Margin.Right + 0.5)))
                .ToList();
        });

        Assert.Equal(6, bounds.Count(b => b.Name == "chip"));
        Assert.Equal(5, bounds.Count(b => b.Name == "offer"));
        Assert.All(bounds, b => Assert.True(
            b.Bounds.Left >= 0 && b.Bounds.Right <= width + 0.5 && b.TextFits,
            $"a {b.Name} spans {b.Bounds.Left:F0} to {b.Bounds.Right:F0} of {width:F0}, text fits: {b.TextFits}"));
    }

    // ---- What refreshes the page ---------------------------------------------------------

    /// <summary>
    /// R21: the map listens to the profile values that the quest list listens to. The page cannot
    /// be built in a unit test, so this compares the two subscription lists.
    /// </summary>
    [Fact]
    public void The_map_follows_the_same_profile_values_as_the_quest_list()
    {
        static string[] Subscriptions(string source, char sign) => Regex
            .Matches(source, @"(?:SettingsService\.Instance|\bsettings)\.(\w+Changed) \" + sign + "=")
            .Select(m => m.Groups[1].Value).Order().ToArray();
        var list = SourceGuards.Read("TarkovHelper", "Pages", "QuestListPage.xaml.cs");
        var map = SourceGuards.Read("TarkovHelper", "Pages", "Map", "MapPage.xaml.cs");

        Assert.Equal(8, Subscriptions(list, '+').Length);
        Assert.Equal(Subscriptions(list, '+'), Subscriptions(map, '+'));
        Assert.Equal(Subscriptions(list, '+'), Subscriptions(map, '-'));
    }

    /// <summary>
    /// R21: the sections come from QuestDbService, whose reload can end after the objectives'.
    /// The request goes through the coalescer, so it runs after MainWindow has republished the
    /// tasks.
    /// </summary>
    [Fact]
    public void The_map_refreshes_when_the_quests_reload()
    {
        var map = SourceGuards.Read("TarkovHelper", "Pages", "Map", "MapPage.xaml.cs");

        Assert.Contains("QuestDbService.Instance.DataRefreshed += OnQuestDataRefreshed;", map);
        Assert.Contains(
            "private void OnQuestDataRefreshed(object? sender, EventArgs e) => _mapQuestsRefresh.Request();", map);
        Assert.Contains("RefreshCoalescer.OnDispatcher(this, RefreshMapQuestsIfLoaded)", map);
    }

    /// <summary>
    /// One data update runs the reload twice, once for each of two services, and the quests book a
    /// refresh too. A reload that refreshes by itself rebuilds the markers and the drawer each time.
    /// </summary>
    [Fact]
    public void A_reload_of_the_map_data_books_the_shared_refresh_and_runs_none_itself()
    {
        var map = SourceGuards.Read("TarkovHelper", "Pages", "Map", "MapPage.xaml.cs");
        var reload = BodyOf(map, "ReloadMarkerDataAsync");
        var load = BodyOf(map, "LoadQuestObjectivesAsync");

        Assert.Contains("_mapQuestsRefresh.Request();", reload);
        Assert.Contains("EnsureLoadedAsync", load);
        Assert.DoesNotMatch(@"Refresh(MapQuests|QuestMarkers|QuestDrawer)\(", reload + load);
    }

    /// <summary>
    /// A language change sorts the drawer again, and the quests can change while the user is on
    /// another tab. Both must bring the selected objective back into view. A data update must not
    /// move the list, so neither the reload nor the shared refresh scrolls.
    /// </summary>
    [Fact]
    public void A_language_change_and_a_return_to_the_tab_scroll_to_the_selected_objective()
    {
        var map = SourceGuards.Read("TarkovHelper", "Pages", "Map", "MapPage.xaml.cs");

        Assert.Contains("RefreshDrawerForUser();", BodyOf(map, "UpdateLocalizedText"));
        // The last statement, after both branches: the reload has only booked its refresh.
        Assert.Matches(@"\n        ScrollDrawerAfterBookedRefresh\(\);\s*$", BodyOf(map, "CatchUpAfterTabAwayAsync"));
        Assert.DoesNotContain("ScrollDrawer", BodyOf(map, "ReloadMarkerDataAsync"));
        Assert.DoesNotContain("ScrollDrawer", BodyOf(map, "RefreshMapQuests"));
    }

    /// <summary>
    /// A handler that refreshes the drawer by itself can forget the scroll or the check that the
    /// drawer is open. The two shared methods are the only callers, and the one for the user's
    /// actions scrolls.
    /// </summary>
    [Fact]
    public void Only_the_two_shared_methods_refresh_the_drawer()
    {
        var map = SourceGuards.Read("TarkovHelper", "Pages", "Map", "MapPage.xaml.cs");

        Assert.Matches(
            @"Visibility == Visibility\.Visible\)\s+\{\s+RefreshQuestDrawer\(\);\s+ScrollDrawerToSelectedObjective\(\);",
            BodyOf(map, "RefreshDrawerForUser"));
        Assert.Contains("RefreshQuestDrawer();", BodyOf(map, "RefreshMapQuests"));
        Assert.Equal(2, Regex.Matches(map, @"\bRefreshQuestDrawer\(\);").Count);
    }

    /// <summary>The body of a method of the page that takes no parameters.</summary>
    private static string BodyOf(string source, string method)
    {
        var match = Regex.Match(
            source, $@"private (?:async Task|void) {method}\(\)\r?\n    \{{(.*?)\r?\n    \}}", RegexOptions.Singleline);
        Assert.True(match.Success, $"{method} is not in the page");
        return match.Groups[1].Value;
    }
}

/// <summary>The setting behind the chips, over a store of its own.</summary>
public sealed class MapSectionSettingsTests : IDisposable
{
    private readonly TempStoreRoot _stores = new("map-sections");

    public void Dispose() => _stores.Dispose();

    /// <summary>A settings object over <paramref name="store"/>, as a fresh start would build it.</summary>
    private static MapSettings Open(UserDataDbService store)
    {
        var settings = TestReflection.Uninitialized<MapSettings>();
        TestReflection.SetPrivateField(settings, "_userDataDb", store);
        TestReflection.SetPrivateField(settings, "_selectedSections", new HashSet<LoyaltySection>());
        return settings;
    }

    /// <summary>R15.</summary>
    [Fact]
    public void The_selection_is_empty_at_first_and_survives_a_restart()
    {
        var store = _stores.NewStore();
        var settings = Open(store);
        Assert.Empty(settings.SelectedSections);

        var selected = new HashSet<LoyaltySection> { LoyaltySection.Other, LoyaltySection.LL2 };
        settings.SelectedSections = selected;
        Assert.Equal(selected, Open(store).SelectedSections);
        Assert.Equal("LL2,Other", store.GetSetting("map.selectedSections"));

        // The last deselected chip has to be stored too, and the caller's set stays the caller's.
        selected.Clear();
        Assert.Equal(2, settings.SelectedSections.Count);
        settings.SelectedSections = selected;
        Assert.Empty(Open(store).SelectedSections);
    }
}
