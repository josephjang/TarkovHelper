using System.IO;
using TarkovDBEditor.Services;
using TarkovDBEditor.ViewModels;

namespace TarkovHelper.Tests;

/// <summary>
/// The map filters of the two quest editors, against quests whose location is a list of maps.
/// </summary>
public sealed class EditorMapFilterTests : IDisposable
{
    private const string Fixture = """
        DELETE FROM QuestObjectives;
        DELETE FROM Quests;
        INSERT INTO Quests (Id, Name, Location) VALUES
            ('list', 'List quest', 'Ground Zero, Lighthouse, Streets of Tarkov, The Lab'),
            ('tight', 'Tight list quest', 'Woods,Lighthouse'),
            ('single', 'Single quest', 'Lighthouse'),
            ('maze', 'Maze quest', 'The Labyrinth'),
            ('any', 'Any quest', 'Any'),
            ('none', 'No location quest', NULL);
        INSERT INTO QuestObjectives (Id, QuestId, SortOrder, Description, MapName) VALUES
            ('list-null', 'list', 0, 'Names no map', NULL),
            ('list-empty', 'list', 1, 'Has an empty map name', ''),
            ('list-streets', 'list', 2, 'Names its own map', 'Streets of Tarkov'),
            ('list-lab', 'list', 3, 'Names the lab', 'Lab'),
            ('tight-null', 'tight', 0, 'Names no map', NULL),
            ('single-null', 'single', 0, 'Names no map', NULL),
            ('single-customs', 'single', 1, 'Names a map outside the location', 'Customs'),
            ('maze-null', 'maze', 0, 'Names no map', NULL),
            ('any-null', 'any', 0, 'Names no map', NULL),
            ('none-null', 'none', 0, 'Names no map', NULL);
        """;

    private readonly TempStoreRoot _root = new("editor-map-filter");

    public EditorMapFilterTests()
    {
        var path = Path.Combine(_root.Root, "editor.db");
        TestSqlite.BuildDatabaseAt(path, Fixture, File.ReadAllBytes(TestSeed.DatabasePath));
        DatabaseService.Instance.Connect(path);
    }

    public void Dispose() => _root.Dispose();

    // The editor window selects a map by the key of map_configs.json, so the keys here are the
    // ones it passes, "Labs" and "StreetsOfTarkov" included.
    [Theory]
    [InlineData("Lighthouse", "list-empty list-null single-null tight-null")]
    [InlineData("Woods", "tight-null")]
    [InlineData("Customs", "single-customs")]
    [InlineData("GroundZero", "list-empty list-null")]
    [InlineData("StreetsOfTarkov", "list-empty list-null list-streets")]
    [InlineData("Labs", "list-empty list-lab list-null")]
    [InlineData("Labyrinth", "maze-null")]
    [InlineData("Shoreline", "")]
    public async Task The_objective_editor_lists_an_objective_under_each_of_its_maps(string mapKey, string expected)
    {
        var editor = new QuestObjectiveEditorViewModel { SelectedMapKey = mapKey };
        await editor.LoadObjectivesForMapAsync();

        Assert.Equal(expected, string.Join(' ', editor.FilteredObjectives.Select(o => o.Id).Order()));
    }

    [Theory]
    [InlineData("Lighthouse", "list single tight")]
    [InlineData("Woods", "tight")]
    [InlineData("ground zero", "list")]
    // A map that only an objective names still counts.
    [InlineData("Customs", "single")]
    [InlineData("The Lab", "list")]
    [InlineData("The Labyrinth", "maze")]
    // The list itself stays an entry of the filter.
    [InlineData("Ground Zero, Lighthouse, Streets of Tarkov, The Lab", "list")]
    [InlineData("Shoreline", "")]
    public async Task The_quest_filter_lists_a_quest_under_each_of_its_maps(string map, string expected)
    {
        var quests = new QuestRequirementsViewModel();
        await quests.LoadDataAsync();
        quests.SelectedMapFilter = map;

        Assert.Equal(expected, string.Join(' ', quests.FilteredQuests.Select(q => q.Id).Order()));
    }

    [Fact]
    public async Task The_quest_filter_offers_each_list_and_each_of_its_maps()
    {
        var quests = new QuestRequirementsViewModel();
        await quests.LoadDataAsync();

        Assert.Equal(
            new[]
            {
                "Any", "Customs", "Ground Zero", "Ground Zero, Lighthouse, Streets of Tarkov, The Lab", "Lab",
                "Lighthouse", "Streets of Tarkov", "The Lab", "The Labyrinth", "Woods", "Woods,Lighthouse",
            },
            quests.AvailableMaps.Order(StringComparer.Ordinal));
    }
}
