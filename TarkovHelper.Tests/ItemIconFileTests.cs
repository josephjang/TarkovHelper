using System.IO;
using TarkovDBEditor.Models;
using TarkovDBEditor.Services;
using TarkovDBEditor.ViewModels;

namespace TarkovHelper.Tests;

/// <summary>
/// The item icons of the two quest editors, read through the items that the windows show.
/// <para>
/// In the scheduling-sensitive collection because each test connects the one
/// <see cref="DatabaseService"/> of the process, and another suite that connects it at the same
/// time would move the folder of the icons.
/// </para>
/// </summary>
[Collection(SchedulingSensitiveCollection.Name)]
public sealed class ItemIconFileTests : IDisposable
{
    private readonly TempStoreRoot _root = new("item-icon-file");
    private readonly string _work;

    public ItemIconFileTests() => _work = OpenDatabaseInNewFolder("first");

    public void Dispose() => _root.Dispose();

    [Theory]
    [InlineData(".png")]
    [InlineData(".jpg")]
    [InlineData(".jpeg")]
    [InlineData(".gif")]
    [InlineData(".webp")]
    public void Both_quest_views_find_an_icon_beside_the_open_database(string extension)
    {
        var icon = AddIcon(_work, "bolts" + extension);

        AssertBothViewsShow(icon, "bolts");
    }

    [Fact]
    public void The_first_extension_wins_when_an_item_has_more_than_one_file()
    {
        AddIcon(_work, "bolts.webp");
        AddIcon(_work, "bolts.gif");
        AssertBothViewsShow(AddIcon(_work, "bolts.jpeg"), "bolts");
        AssertBothViewsShow(AddIcon(_work, "bolts.jpg"), "bolts");
        AssertBothViewsShow(AddIcon(_work, "bolts.png"), "bolts");
    }

    [Fact]
    public void The_folder_follows_the_database_that_is_open()
    {
        AddIcon(_work, "bolts.png");

        var second = OpenDatabaseInNewFolder("second");
        AssertBothViewsShow(null, "bolts");

        AssertBothViewsShow(AddIcon(second, "bolts.png"), "bolts");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("nuts")]
    public void An_item_without_an_id_or_a_file_has_no_icon(string? itemId)
    {
        AddIcon(_work, "bolts.png");
        // A file with an extension and no name must not become the icon of an empty id.
        AddIcon(_work, ".png");

        AssertBothViewsShow(null, itemId);
    }

    [Fact]
    public void A_required_item_without_an_id_shows_the_icon_of_its_matched_item()
    {
        var matched = AddIcon(_work, "matched.png");
        AddIcon(_work, "own.png");

        Assert.Equal(matched, new QuestRequiredItemViewModel { MatchedItemId = "matched" }.ItemIconPath);
        Assert.Equal(
            Path.Combine(_work, "wiki_data", "icons", "own.png"),
            new QuestRequiredItemViewModel { ItemId = "own", MatchedItemId = "matched" }.ItemIconPath);
    }

    private static void AssertBothViewsShow(string? expected, string? itemId)
    {
        Assert.Equal(expected, new QuestObjectiveItem { ItemId = itemId }.ItemIconPath);
        Assert.Equal(expected, new QuestRequiredItemViewModel { ItemId = itemId }.ItemIconPath);
    }

    private string OpenDatabaseInNewFolder(string label)
    {
        var folder = _root.NewFolder(label);
        DatabaseService.Instance.Connect(Path.Combine(folder, "tarkov_data.db"));
        return folder;
    }

    private static string AddIcon(string workDirectory, string fileName)
    {
        var folder = Path.Combine(workDirectory, "wiki_data", "icons");
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, fileName);
        File.WriteAllBytes(path, []);
        return path;
    }
}
