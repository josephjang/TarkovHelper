using System.Text.RegularExpressions;

namespace TarkovHelper.Tests;

/// <summary>
/// The Items page writes each part of its detail pane in one place.
/// <para>
/// This suite cannot construct the page (see <see cref="SourceGuards"/>), so these tests read its
/// source text. The page once had two methods that filled this pane, and cross-tab navigation used
/// its own copy. A change to one copy could miss the other. Each copy also chose the fulfillment
/// label and its color in two separate switches.
/// </para>
/// </summary>
public sealed class ItemsPageDetailPaneTests
{
    /// <summary>
    /// The page's source without its comment lines, so that a commented-out statement does not
    /// count as a statement.
    /// </summary>
    private static readonly string Source = Regex.Replace(
        SourceGuards.Read("TarkovHelper", "Pages", "ItemsPage.xaml.cs"),
        @"^[ \t]*//.*$", "", RegexOptions.Multiline);

    private static string Body(string signature) => SourceGuards.MemberBody(Source, signature);

    /// <summary>
    /// Asserts that the page has <paramref name="write"/> once, in the member with this signature.
    /// A comparison with <c>==</c> is not a write.
    /// </summary>
    private static void AssertWrittenOnceIn(string signature, string write)
    {
        var pattern = Regex.Escape(write) + "(?!=)";

        Assert.Single(Regex.Matches(Source, pattern));
        Assert.Matches(pattern, Body(signature));
    }

    /// <summary>
    /// Every statement that shows, hides or fills a part of the pane, without the inventory block.
    /// The pane and the text shown without a selection have one write for each state, so those
    /// entries are full statements.
    /// </summary>
    public static TheoryData<string> PaneWrites() => new()
    {
        "TxtSelectItem.Visibility = Visibility.Visible;",
        "DetailPanel.Visibility = Visibility.Collapsed;",
        "TxtSelectItem.Visibility = Visibility.Collapsed;",
        "DetailPanel.Visibility = Visibility.Visible;",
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
        => AssertWrittenOnceIn("private void UpdateDetailPanel()", write);

    [Theory]
    [MemberData(nameof(InventoryWrites))]
    public void Each_part_of_the_inventory_block_is_written_once_by_its_writer(string write)
        => AssertWrittenOnceIn("private void UpdateDetailInventoryDisplay()", write);

    [Fact]
    public void The_pane_writer_fills_the_inventory_block_through_its_writer()
    {
        Assert.Contains(
            "UpdateDetailInventoryDisplay();", Body("private void UpdateDetailPanel()"), StringComparison.Ordinal);
    }

    [Fact]
    public void A_quantity_edit_writes_its_box_through_the_inventory_writer()
    {
        // The box is a parameter here, so the search for the two box names above would miss a
        // write to it. The call comes after the if, so invalid text is replaced too.
        Assert.DoesNotMatch(@"\bbox\.Text =(?!=)", Source);
        Assert.Matches(
            @"\}\s+UpdateDetailInventoryDisplay\(\);\s+\}$",
            Body("private void ApplyQuantityFromTextBox(TextBox box, FirKind kind)"));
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
