using System.IO;
using Microsoft.Data.Sqlite;
using TarkovHelper.Pages;

namespace TarkovHelper.Tests;

/// <summary>
/// The item filter groups the wiki's categories, and the wiki renames them. A name the app does
/// not know becomes a filter group of its own, so both the old and the new name have to resolve.
/// </summary>
public sealed class ItemCategoryGroupTests
{
    // These categories have no group on purpose. No quest and no hideout level needs an item of
    // them, and the item list holds only needed items, so none of them reaches the filter.
    private static readonly string[] UngroupedCategories =
    [
        "Audio tapes",
        "BattlePass documents",
        "Notes",
        "Season 1 BattlePass documents",
    ];

    [Theory]
    [InlineData("Ammo boxes", "Ammo")]
    [InlineData("Ammo packs", "Ammo")]
    [InlineData("Ammunition", "Ammo")]
    [InlineData("Money", "Money")]
    [InlineData("Currency", "Money")]
    [InlineData("Valuables", "Barter")]
    [InlineData("Tarko figurines", "Barter")]
    [InlineData("A category of a later patch", "A category of a later patch")]
    public void A_category_belongs_to_its_group(string category, string group) =>
        Assert.Equal(group, ItemsPage.GetParentCategory(category));

    /// <summary>
    /// Data ships without an app release, so a category that the wiki renamed has to fail here,
    /// before a publish, and not appear in the filter of an installed build.
    /// </summary>
    [Fact]
    public void Every_published_category_has_a_group_or_is_ungrouped_on_purpose()
    {
        var published = PublishedCategories();
        Assert.True(published.Count > 0, "the published items have no category");

        var strays = published
            .Except(UngroupedCategories)
            .Where(category => !ItemsPage.CategoryGroups.Contains(ItemsPage.GetParentCategory(category)))
            .ToList();

        Assert.True(strays.Count == 0,
            "These published categories have no group in the item filter. Add each one to CategoryMapping in "
            + "ItemsPage, or to UngroupedCategories in this test if no needed item has it:\n  "
            + string.Join("\n  ", strays));
    }

    private static List<string> PublishedCategories()
    {
        var databasePath = Path.Combine(TestRepo.Root(), "data", "v1", "tarkov_data.db");
        Assert.True(File.Exists(databasePath), $"{databasePath} is missing, so there are no categories to check");

        var categories = new List<string>();
        using (var connection = new SqliteConnection($"Data Source={databasePath};Mode=ReadOnly"))
        {
            connection.Open();
            using var command = new SqliteCommand(
                "SELECT DISTINCT Category FROM Items WHERE Category <> '' ORDER BY Category", connection);
            using var reader = command.ExecuteReader();
            while (reader.Read())
                categories.Add(reader.GetString(0));
        }

        SqliteConnection.ClearAllPools();

        return categories;
    }
}
