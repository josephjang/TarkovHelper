using System.Text.RegularExpressions;

namespace TarkovHelper.Tests;

/// <summary>
/// The Items page writes its detail pane in one place, asserted structurally against the source.
/// <para>
/// Structurally, because the page cannot be constructed in this suite (see
/// <see cref="SourceGuards"/>). The page once had two writers of this pane. Cross-tab navigation
/// used its own copy, and the two copies had started to differ. Each copy also chose the
/// fulfillment label and its color in two separate switches.
/// </para>
/// </summary>
public sealed class ItemsPageDetailPaneTests
{
    private static readonly string Source =
        SourceGuards.Read("TarkovHelper", "Pages", "ItemsPage.xaml.cs");

    private static string Body(string signature) => SourceGuards.MemberBody(Source, signature);

    /// <summary>Every statement that fills a part of the pane, without the inventory block.</summary>
    public static TheoryData<string> PaneWrites() => new()
    {
        "TxtDetailName.Text =",
        "TxtDetailSubtitle.Text =",
        "TxtDetailSubtitle.Visibility =",
        "ImgDetailIcon.Source =",
        "TxtDetailQuestCount.Text =",
        "TxtDetailHideoutCount.Text =",
        "TxtDetailTotalCount.Text =",
        "BtnWiki.IsEnabled =",
        "QuestRequirementsList.ItemsSource =",
        "QuestSection.Visibility =",
        "HideoutRequirementsList.ItemsSource =",
        "HideoutSection.Visibility =",
    };

    /// <summary>Every statement that fills the pane's inventory and status block.</summary>
    public static TheoryData<string> InventoryWrites() => new()
    {
        "TxtDetailOwnedFir.Text =",
        "TxtDetailOwnedNonFir.Text =",
        "TxtDetailFulfillmentStatus.Text =",
        "TxtDetailFulfillmentStatus.Foreground =",
        "DetailProgressBar.Value =",
    };

    [Theory]
    [MemberData(nameof(PaneWrites))]
    public void Each_part_of_the_pane_is_written_once_by_the_pane_writer(string write)
    {
        Assert.Single(Regex.Matches(Source, Regex.Escape(write)));
        Assert.Contains(write, Body("private void UpdateDetailPanel()"), StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(InventoryWrites))]
    public void Each_part_of_the_inventory_block_is_written_once_by_its_writer(string write)
    {
        Assert.Single(Regex.Matches(Source, Regex.Escape(write)));
        Assert.Contains(write, Body("private void UpdateDetailInventoryDisplay()"), StringComparison.Ordinal);
    }

    [Fact]
    public void The_pane_writer_fills_the_inventory_block_through_its_writer()
    {
        Assert.Contains(
            "UpdateDetailInventoryDisplay();", Body("private void UpdateDetailPanel()"), StringComparison.Ordinal);
    }

    [Fact]
    public void Navigation_sets_the_selection_before_it_calls_the_pane_writer()
    {
        // The writer reads the selection fields. SelectionChanged does not set them here,
        // because its handler returns early during a navigation.
        var navigate = Body("private void SelectItemInternal(string itemId)");

        Assert.Matches(
            @"_selectedItem = itemVm;\s+_selectedItemId = itemVm\.ItemId;\s+UpdateDetailPanel\(\);", navigate);
    }

    [Fact]
    public void One_switch_gives_each_status_its_label_and_its_color()
    {
        Assert.Single(Regex.Matches(Source, @"ItemFulfillmentStatus\.Fulfilled =>"));
        Assert.Contains(
            "var (statusText, statusBrush) = FulfillmentDisplay(_selectedItem.FulfillmentStatus);",
            Body("private void UpdateDetailInventoryDisplay()"), StringComparison.Ordinal);

        var display = Body("private (string Text, Brush Brush) FulfillmentDisplay(ItemFulfillmentStatus status)");

        Assert.Contains(
            @"ItemFulfillmentStatus.Fulfilled => (""Fulfilled"", (Brush)FindResource(""SuccessBrush""))",
            display, StringComparison.Ordinal);
        Assert.Contains(
            @"ItemFulfillmentStatus.PartiallyFulfilled => (""In Progress"", (Brush)FindResource(""WarningBrush""))",
            display, StringComparison.Ordinal);
        Assert.Contains(
            @"_ => (""Not Started"", (Brush)FindResource(""TextSecondaryBrush""))",
            display, StringComparison.Ordinal);
    }
}
