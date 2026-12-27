using System.Windows;
using System.Windows.Controls;
using TarkovHelper.Models;
using TarkovHelper.Pages;
using static TarkovHelper.Tests.QuestDetailPaneMarkup;
// The test project also references WinForms (for TarkovDBEditor); disambiguate the colliding types.
using Panel = System.Windows.Controls.Panel;
using Size = System.Windows.Size;

namespace TarkovHelper.Tests;

/// <summary>
/// The order of the detail pane's blocks and its scroll position
/// (2026-12-27-quest-detail-pane.md, R1 to R4). The pane had one order, with the required items
/// first for a quest that the player cannot start. It also kept the scroll position of the quest
/// before.
/// </summary>
// Each case joins an STA thread to lay the markup out.
[Collection(SchedulingSensitiveCollection.Name)]
public sealed class QuestDetailPaneBlocksTests
{
    private const double BlockHeight = 100;
    private const double WindowHeight = 250;

    #region The order

    [Theory]
    [InlineData(QuestStatus.Locked, true)]
    [InlineData(QuestStatus.LevelLocked, true)]
    [InlineData(QuestStatus.Unavailable, true)]
    [InlineData(QuestStatus.Active, false)]
    [InlineData(QuestStatus.Done, false)]
    [InlineData(QuestStatus.Failed, false)]
    public void The_status_selects_the_order_of_the_blocks(QuestStatus status, bool conditionsFirst)
    {
        var headers = StaThread.Run(() =>
        {
            var pane = new Pane();
            pane.Blocks.Show("quest", status);
            pane.Layout();
            return pane.HeadersFromTopToBottom();
        });

        // The Kappa quests come directly after Prerequisites, and Other Choices comes last.
        Assert.Equal(
            conditionsFirst
                ? new[]
                {
                    "TxtRequirementsHeader", "TxtPrerequisitesHeader", "TxtKappaProgressHeading",
                    "TxtObjectivesHeader", "TxtRequiredItemsHeader", "TxtNextQuestsHeader", "TxtOtherChoicesHeader",
                }
                : new[]
                {
                    "TxtObjectivesHeader", "TxtRequiredItemsHeader", "TxtRequirementsHeader",
                    "TxtPrerequisitesHeader", "TxtKappaProgressHeading", "TxtNextQuestsHeader", "TxtOtherChoicesHeader",
                },
            headers);
    }

    /// <summary>A block that an order leaves out would never show.</summary>
    [Fact]
    public void Every_status_has_every_block_of_the_markup()
    {
        var names = StaThread.Run(() => new Pane().BlockNames().Order().ToArray());

        Assert.All(
            Enum.GetValues<QuestStatus>(),
            status => Assert.Equal(names, QuestDetailBlocks.OrderFor(status).Order()));
    }

    [Fact]
    public void A_block_without_content_stays_hidden_in_the_new_order()
    {
        var hidden = StaThread.Run(() =>
        {
            var pane = new Pane();
            pane.Blocks.Show("quest", QuestStatus.Active);
            var block = pane.Markup.Find<FrameworkElement>("NextQuestsSectionWrapper");
            block.Visibility = Visibility.Collapsed;
            pane.Blocks.Show("quest", QuestStatus.Locked);
            return block.Visibility;
        });

        Assert.Equal(Visibility.Collapsed, hidden);
    }

    #endregion

    #region The scroll position

    [Fact]
    public void Another_quest_shows_from_the_top()
        => Assert.Equal(0, OffsetAfter(blocks => blocks.Show("other", QuestStatus.Active)));

    /// <summary>Entering a level can open a locked quest while the player reads it.</summary>
    [Fact]
    public void A_new_order_shows_from_the_top()
        => Assert.Equal(0, OffsetAfter(blocks => blocks.Show("quest", QuestStatus.Locked)));

    [Theory]
    // A refresh, a selection of the quest that shows already, and a reload of the database.
    [InlineData("quest", QuestStatus.Active)]
    [InlineData("Quest", QuestStatus.Active)]
    // The status changes, and the order does not.
    [InlineData("quest", QuestStatus.Done)]
    [InlineData("quest", QuestStatus.Failed)]
    public void Any_other_refresh_keeps_the_position(string quest, QuestStatus status)
        => Assert.Equal(ScrolledTo, OffsetAfter(blocks => blocks.Show(quest, status)));

    /// <summary>The rows are new objects after every refresh, and that alone moves nothing.</summary>
    [Fact]
    public void New_rows_of_the_same_quest_keep_the_position()
        => Assert.Equal(ScrolledTo, OffsetAfter((pane, blocks) =>
        {
            blocks.Show("quest", QuestStatus.Active);
            var list = pane.Markup.Find<ItemsControl>("NextQuestsList");
            list.ItemsSource = null;
            list.ItemsSource = new[] { Link("next") };
        }));

    [Fact]
    public void A_quest_that_shows_again_after_the_empty_pane_starts_at_the_top()
        => Assert.Equal(0, OffsetAfter(blocks =>
        {
            blocks.Clear();
            blocks.Show("quest", QuestStatus.Active);
        }));

    /// <summary>Two quests without a normalized name are not known to be the same one.</summary>
    [Fact]
    public void A_quest_without_a_name_starts_at_the_top()
        => Assert.Equal(0, OffsetAfter((_, blocks) => blocks.Show(null, QuestStatus.Active), quest: null));

    #endregion

    /// <summary>
    /// The order and the badge must come from one reading, and the pane must forget its quest when
    /// it goes back to the empty state.
    /// </summary>
    [Fact]
    public void The_page_passes_the_status_of_the_badge()
    {
        var page = SourceGuards.Read("TarkovHelper", "Pages", "QuestListPage.xaml.cs");

        var update = SourceGuards.MemberBody(page, "private void UpdateDetailPanel(");
        Assert.Contains("var (status, gate) = pass.StatusOf(task);", update, StringComparison.Ordinal);
        Assert.Contains("TxtDetailStatus.Text = GetStatusText(status, gate, task, pass);", update, StringComparison.Ordinal);
        Assert.Contains("_detailBlocks.Show(task.NormalizedName, status);", update, StringComparison.Ordinal);
        Assert.Contains(
            "_detailBlocks.Clear();",
            SourceGuards.MemberBody(page, "private void ClearDetailPanel("), StringComparison.Ordinal);
    }

    private const double ScrolledTo = 120;

    private static double OffsetAfter(Action<QuestDetailBlocks> change)
        => OffsetAfter((_, blocks) => change(blocks));

    /// <summary>
    /// The scroll position after a change, for a pane that shows an Active quest and that the
    /// player has scrolled down.
    /// </summary>
    private static double OffsetAfter(Action<Pane, QuestDetailBlocks> change, string? quest = "quest")
        => StaThread.Run(() =>
        {
            var pane = new Pane();
            pane.Blocks.Show(quest, QuestStatus.Active);
            pane.Layout();
            pane.Scroller.ScrollToVerticalOffset(ScrolledTo);
            pane.Layout();
            Assert.Equal(ScrolledTo, pane.Scroller.VerticalOffset);

            change(pane, pane.Blocks);
            pane.Layout();
            return pane.Scroller.VerticalOffset;
        });

    /// <summary>The scrolling part of the real markup, with every block shown at one height.</summary>
    private sealed class Pane
    {
        internal QuestDetailPaneMarkup Markup { get; } = Create();
        internal ScrollViewer Scroller { get; }
        internal QuestDetailBlocks Blocks { get; }

        internal Pane()
        {
            Scroller = Markup.Find<ScrollViewer>("DetailScrollViewer");
            Blocks = new QuestDetailBlocks(Scroller);
            foreach (var block in Children())
            {
                block.Visibility = Visibility.Visible;
                block.Height = BlockHeight;
            }
        }

        internal IEnumerable<string> BlockNames() => Children().Select(block => block.Name);

        internal void Layout()
        {
            var size = new Size(MinWidth, WindowHeight);
            Markup.Root.Measure(size);
            Markup.Root.Arrange(new Rect(size));
            Markup.Root.UpdateLayout();
        }

        internal string[] HeadersFromTopToBottom()
            => QuestListFitTests.Descendants<TextBlock>((Panel)Scroller.Content)
                .Where(text => text.Name.StartsWith("Txt", StringComparison.Ordinal)
                    && (text.Name.EndsWith("Header", StringComparison.Ordinal)
                        || text.Name.EndsWith("Heading", StringComparison.Ordinal)))
                .OrderBy(text => text.TranslatePoint(default, Markup.Root).Y)
                .Select(text => text.Name)
                .ToArray();

        private IEnumerable<FrameworkElement> Children()
            => ((Panel)Scroller.Content).Children.Cast<FrameworkElement>();
    }
}
