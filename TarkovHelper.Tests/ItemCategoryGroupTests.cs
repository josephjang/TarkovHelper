using TarkovHelper.Pages;

namespace TarkovHelper.Tests;

/// <summary>
/// The item filter groups the wiki's categories, and the wiki renames them. A name the app does
/// not know becomes a filter group of its own, so both the old and the new name have to resolve.
/// </summary>
public sealed class ItemCategoryGroupTests
{
    [Theory]
    [InlineData("Ammo boxes", "Ammo")]
    [InlineData("Ammo packs", "Ammo")]
    [InlineData("Ammunition", "Ammo")]
    [InlineData("Valuables", "Barter")]
    [InlineData("Tarko figurines", "Barter")]
    [InlineData("A category of a later patch", "A category of a later patch")]
    public void A_category_belongs_to_its_group(string category, string group) =>
        Assert.Equal(group, ItemsPage.GetParentCategory(category));
}
