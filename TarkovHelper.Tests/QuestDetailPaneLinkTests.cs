using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using TarkovHelper.Models;
using TarkovHelper.Pages;
using TarkovHelper.Pages.Components;
using TarkovHelper.Services;
using static TarkovHelper.Tests.QuestDetailPaneMarkup;
using static TarkovHelper.Tests.QuestListFitTests;
// The test project also references WinForms (for TarkovDBEditor); disambiguate the colliding types.
using Brush = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;
using Button = System.Windows.Controls.Button;
using CheckBox = System.Windows.Controls.CheckBox;
using Cursors = System.Windows.Input.Cursors;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using Rectangle = System.Windows.Shapes.Rectangle;
using TextBox = System.Windows.Controls.TextBox;

namespace TarkovHelper.Tests;

/// <summary>
/// The quest names of the detail pane as links (2026-12-27-quest-detail-pane.md, R12). A
/// prerequisite used to look like a link under the mouse only and could not take the keyboard
/// focus. An other choice was plain text. The cases also cover the keyboard focus on the other
/// elements of the pane, and after a refresh.
/// </summary>
// Each case joins an STA thread to build the markup.
[Collection(SchedulingSensitiveCollection.Name)]
public sealed class QuestDetailPaneLinkTests
{
    /// <summary>The lists of the pane that name quests, with the block that each one is in.</summary>
    public static TheoryData<string, string> QuestLists() => new()
    {
        { "PrerequisitesList", "PrerequisitesSectionWrapper" },
        { "NextQuestsList", "NextQuestsSectionWrapper" },
        { "FailsWarningList", "PnlFailsWarning" },
        { "AlternativeQuestsList", "AlternativeQuestsSectionWrapper" },
    };

    [Theory]
    [MemberData(nameof(QuestLists))]
    public void Every_quest_name_is_a_link_that_shows_it_and_takes_the_focus(string list, string block)
    {
        var link = StaThread.Run(() =>
        {
            var pane = PaneWithOneQuest(list, block);
            var name = LinksIn(pane.Find<ItemsControl>(list)).Single();
            return (
                Text: QuestDetailPaneMarkup.TextOf(name),
                Underlined: name.TextDecorations.SequenceEqual(TextDecorations.Underline),
                TextColor: name.Foreground == pane.Root.FindResource("TextPrimaryBrush"),
                name.Cursor,
                name.Focusable,
                IsTabStop: KeyboardNavigation.GetIsTabStop(name));
        });

        Assert.Equal("Hidden Layer", link.Text);
        Assert.True(link.Underlined, "the name has no underline while the mouse is elsewhere");
        Assert.True(link.TextColor);
        Assert.Equal(Cursors.Hand, link.Cursor);
        Assert.True(link.Focusable && link.IsTabStop, "Tab does not reach the name");
    }

    /// <summary>
    /// An ItemsControl is a stop of the Tab key by default. The player would press Tab and see
    /// nothing move before each block that has a list, the ones without links included.
    /// </summary>
    [Fact]
    public void Tab_stops_at_the_links_and_not_at_the_lists_around_them()
    {
        var (lists, stops) = StaThread.Run(() =>
        {
            // The list of a prerequisite group exists only with a row in the block.
            var pane = PaneWithOneQuest("PrerequisitesList", "PrerequisitesSectionWrapper");
            var all = Descendants<ItemsControl>(pane.Root).ToList();
            string[] Names(IEnumerable<ItemsControl> items) => items.Select(i => i.Name).Order().ToArray();
            return (Names(all), Names(all.Where(items => items.Focusable)));
        });

        // The one without a name is the list of the group.
        Assert.Equal(
            new[]
            {
                "", "AlternativeQuestsList", "FailsWarningList", "NextQuestsList", "PrerequisitesList",
                "RequiredItemsList", "RequirementsList",
            },
            lists);
        Assert.Empty(stops);
    }

    [Theory]
    [MemberData(nameof(QuestLists))]
    public void Enter_on_a_link_does_what_a_click_does(string list, string block)
    {
        var clicks = StaThread.Run(() =>
        {
            var pane = PaneWithOneQuest(list, block);
            var name = LinksIn(pane.Find<ItemsControl>(list)).Single();
            var opened = new List<string?>();
            name.Click += (sender, _) => opened.Add(
                ((sender as FrameworkContentElement)?.DataContext as QuestLinkViewModel)?.Task.NormalizedName);

            name.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, new NoWindow(name), 0, Key.Enter)
            {
                RoutedEvent = Keyboard.KeyDownEvent,
            });
            return opened;
        });

        Assert.Equal(new[] { "Hidden Layer" }, clicks);
    }

    /// <summary>
    /// The mouse and the keyboard mark a link in the same way. The frame around the focused one has
    /// a color that shows on the dark pane. WPF draws a black frame by default.
    /// </summary>
    [Fact]
    public void A_link_answers_the_mouse_and_the_focus_with_the_accent_color()
    {
        var (marks, frame) = StaThread.Run(() =>
        {
            var pane = Create();
            var accent = pane.Root.FindResource("AccentBrush");
            var style = (Style)pane.Root.FindResource("QuestLink");
            var triggers = style.Triggers.OfType<Trigger>()
                .Where(t => t.Setters.OfType<Setter>().Any(
                    s => s.Property == TextElement.ForegroundProperty && s.Value == accent))
                .Select(t => t.Property.Name)
                .ToArray();

            var focus = (Style)style.Setters.OfType<Setter>()
                .Single(s => s.Property == FrameworkContentElement.FocusVisualStyleProperty).Value;
            return (triggers, FrameBrush(focus) == accent);
        });

        Assert.Equal(new[] { "IsMouseOver", "IsKeyboardFocused" }, marks);
        Assert.True(frame, "the frame of the focused link is not in the accent color");
    }

    /// <summary>
    /// The other elements of the pane that take the focus have the same frame. Theirs was the black
    /// one, so the player lost sight of the focus between two quest links.
    /// </summary>
    [Fact]
    public void Everything_in_the_pane_that_takes_the_focus_shows_it_in_the_accent_color()
    {
        var (elements, unseen) = StaThread.Run(() =>
        {
            var pane = PaneWithOneQuest("NextQuestsList", "NextQuestsSectionWrapper");
            pane.Show("ObjectivesSection");
            pane.Find<StackPanel>("ObjectivesList").Children.Add(
                new ObjectiveRow("Find the [[Salewa]]", false, "Optional", Brushes.White, Brushes.White));
            Arrange(pane.Root, MinWidth);

            var accent = pane.Root.FindResource("AccentBrush");
            var all = Descendants<FrameworkElement>(pane.Root).Where(e => e.Focusable)
                .Select(e => (Name: e is CheckBox ? "objective" : e.Name, e.FocusVisualStyle))
                .Concat(LinksIn(pane.Root)
                    .Select(link => (Name: QuestDetailPaneMarkup.TextOf(link), link.FocusVisualStyle)))
                .ToList();
            return (
                all.Select(e => e.Name).Order(StringComparer.Ordinal).ToArray(),
                all.Where(e => FrameBrush(e.FocusVisualStyle) != accent).Select(e => e.Name).ToArray());
        });

        Assert.Equal(
            new[]
            {
                "BtnComplete", "BtnReset", "BtnShowInList", "BtnShowKappaQuests", "BtnWiki",
                "DetailScrollViewer", "Hidden Layer", "Salewa", "objective",
            },
            elements);
        Assert.Empty(unseen);
    }

    /// <summary>The color of the frame, or null for a style that leaves it to WPF.</summary>
    private static Brush? FrameBrush(Style focusVisual)
        => focusVisual.Setters.OfType<Setter>().SingleOrDefault()?.Value is ControlTemplate template
            ? ((Rectangle)template.LoadContent()).Stroke
            : null;

    /// <summary>
    /// The handler is stripped from the markup that the cases above parse, so its name is pinned
    /// here. There is one template, one handler, and the same way in as every other navigation.
    /// That way in is what keeps the filters and opens a collapsed section.
    /// </summary>
    [Fact]
    public void Every_link_opens_its_quest_through_the_shared_navigation()
    {
        var link = Assert.Single(
            Named("QuestLinkRow").Descendants(), e => e.Name.LocalName == "Hyperlink");
        Assert.Equal("QuestLink_Click", (string?)link.Attribute("Click"));

        var page = SourceGuards.Read("TarkovHelper", "Pages", "QuestListPage.xaml.cs");
        Assert.Matches(
            @"_detailBlocks\.OpenFromLink\(\w+, \(\) => SelectQuestInternal\(\w+\)\);",
            SourceGuards.MemberBody(page, "void QuestLink_Click("));
    }

    #region The focus when the rows are replaced

    /// <summary>
    /// The link that opened a quest is gone with the rows of the quest before. The focus went to
    /// the window then, and the next Tab reached the first control before the pane.
    /// </summary>
    [Theory]
    [MemberData(nameof(QuestLists))]
    public void After_a_link_opens_a_quest_the_focus_stays_in_the_pane(string list, string block)
        => InWindow(list, block, (pane, blocks, link, _, source) =>
        {
            link.Click += (_, _) => blocks.OpenFromLink(link, () => ShowOtherQuest(pane, blocks, list));
            Assert.True(link.Focus());

            link.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, Key.Enter)
            {
                RoutedEvent = Keyboard.KeyDownEvent,
            });

            var scroller = pane.Find<ScrollViewer>("DetailScrollViewer");
            Assert.Same(scroller, FocusedElement());
            Assert.DoesNotContain(link, LinksIn(pane.Root));
            // What Tab does. The first stop of this pane is the only prerequisite.
            Assert.True(scroller.MoveFocus(new TraversalRequest(FocusNavigationDirection.Next)));
            Assert.Same(LinksIn(pane.Find<ItemsControl>("PrerequisitesList")).Single(), FocusedElement());
        });

    /// <summary>
    /// A selection in the list and a navigation from another tab show a quest without a link. A
    /// screen reader opens a link without the focus on it.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_quest_that_opens_in_another_way_takes_no_focus(bool throughLink)
        => InWindow("NextQuestsList", "NextQuestsSectionWrapper", (pane, blocks, link, elsewhere, _) =>
        {
            Assert.True(elsewhere.Focus());

            void Open() => ShowOtherQuest(pane, blocks, "NextQuestsList");
            if (throughLink) blocks.OpenFromLink(link, Open);
            else Open();

            Assert.Same(elsewhere, FocusedElement());
        });

    /// <summary>
    /// A progress event or a profile setting gives the pane new rows for the same quest, and the
    /// focused link is not among them. The focus went to the window then.
    /// </summary>
    [Theory]
    [MemberData(nameof(QuestLists))]
    public void A_refresh_that_replaces_the_focused_link_keeps_the_focus_in_the_pane(string list, string block)
        => InWindow(list, block, (pane, blocks, link, _, _) =>
        {
            Assert.True(link.Focus());

            Refresh(pane, blocks, list);

            Assert.Same(pane.Find<ScrollViewer>("DetailScrollViewer"), FocusedElement());
            Assert.DoesNotContain(link, LinksIn(pane.Root));
        });

    [Fact]
    public void A_refresh_that_replaces_the_focused_checkbox_keeps_the_focus_in_the_pane()
        => InWindow("NextQuestsList", "NextQuestsSectionWrapper", (pane, blocks, _, _, _) =>
        {
            Refresh(pane, blocks, "NextQuestsList");
            Assert.True(ObjectiveCheckBox(pane).Focus());

            Refresh(pane, blocks, "NextQuestsList");

            Assert.Same(pane.Find<ScrollViewer>("DetailScrollViewer"), FocusedElement());
        });

    /// <summary>The buttons are not built again, also not when the blocks change their order.</summary>
    [Theory]
    [InlineData("BtnWiki", QuestStatus.Locked)]
    [InlineData("BtnShowKappaQuests", QuestStatus.Locked)]
    [InlineData("BtnShowKappaQuests", QuestStatus.Active)]
    public void A_refresh_leaves_the_focus_on_a_button_of_the_pane(string name, QuestStatus status)
        => InWindow("NextQuestsList", "NextQuestsSectionWrapper", (pane, blocks, _, _, _) =>
        {
            pane.Show("KappaProgressSection");
            pane.Root.UpdateLayout();
            var button = pane.Find<Button>(name);
            Assert.True(button.Focus());

            Refresh(pane, blocks, "NextQuestsList", status);

            Assert.Same(button, FocusedElement());
        });

    /// <summary>A refresh builds the rows of the quest list again too, and one can have the focus.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_refresh_takes_no_focus_from_outside_the_pane(bool isReplaced)
        => InWindow("NextQuestsList", "NextQuestsSectionWrapper", (pane, blocks, _, elsewhere, _) =>
        {
            Assert.True(elsewhere.Focus());

            Refresh(pane, blocks, "NextQuestsList");
            if (isReplaced) ((StackPanel)elsewhere.Parent).Children.Remove(elsewhere);

            var focused = FocusedElement();
            if (!isReplaced) Assert.Same(elsewhere, focused);
            Assert.NotSame(pane.Find<ScrollViewer>("DetailScrollViewer"), focused);
        });

    /// <summary>The player reads on where they were: the focus alone scrolls nothing (R4).</summary>
    [Fact]
    public void A_refresh_that_moves_the_focus_keeps_the_scroll_position()
        => InWindow("NextQuestsList", "NextQuestsSectionWrapper", (pane, blocks, _, _, _) =>
        {
            var scroller = pane.Find<ScrollViewer>("DetailScrollViewer");
            scroller.Height = 60;
            pane.Find<FrameworkElement>("NextQuestsSectionWrapper").Height = 400;
            Refresh(pane, blocks, "NextQuestsList");
            Assert.True(ObjectiveCheckBox(pane).Focus());
            FocusedElement();
            scroller.ScrollToVerticalOffset(120);
            pane.Root.UpdateLayout();
            Assert.Equal(120, scroller.VerticalOffset);

            Refresh(pane, blocks, "NextQuestsList");

            Assert.Same(scroller, FocusedElement());
            Assert.Equal(120, scroller.VerticalOffset);
        });

    /// <summary>
    /// The class of the blocks moves the focus, and the page only calls it. The click handler calls
    /// it for a link. Every other refresh calls it before the first row is replaced. After that,
    /// the element with the focus can be gone.
    /// </summary>
    [Fact]
    public void The_page_leaves_the_focus_to_the_blocks_and_calls_them_before_it_replaces_a_row()
    {
        var page = SourceGuards.Read("TarkovHelper", "Pages", "QuestListPage.xaml.cs");

        Assert.Single(System.Text.RegularExpressions.Regex.Matches(page, @"\bOpenFromLink\("));
        Assert.DoesNotContain("DetailScrollViewer.Focus", page, StringComparison.Ordinal);

        var update = SourceGuards.MemberBody(page, "private void UpdateDetailPanel(");
        var show = update.IndexOf("_detailBlocks.Show(", StringComparison.Ordinal);
        Assert.True(show >= 0);
        Assert.All(
            new[] { ".ItemsSource =", "UpdateObjectivesSection(", "LoadRequiredItems(" },
            rows => Assert.True(
                update.IndexOf(rows, StringComparison.Ordinal) > show, $"'{rows}' comes before the blocks"));
    }

    /// <summary>What the page does with its rows when it shows the same quest again.</summary>
    private static void Refresh(
        QuestDetailPaneMarkup pane, QuestDetailBlocks blocks, string list,
        QuestStatus status = QuestStatus.Locked)
    {
        blocks.Show("shown", status);
        pane.Find<ItemsControl>(list).ItemsSource = RowsOf(list, "Hidden Layer");

        pane.Show("ObjectivesSection");
        var objectives = pane.Find<StackPanel>("ObjectivesList");
        objectives.Children.Clear();
        objectives.Children.Add(new ObjectiveRow("Find it", false, "Optional", Brushes.White, Brushes.White));
        pane.Root.UpdateLayout();
    }

    private static CheckBox ObjectiveCheckBox(QuestDetailPaneMarkup pane)
        => Descendants<CheckBox>(pane.Find<StackPanel>("ObjectivesList")).Single();

    /// <summary>What the page does with its rows when it shows another quest.</summary>
    private static void ShowOtherQuest(QuestDetailPaneMarkup pane, QuestDetailBlocks blocks, string list)
    {
        blocks.Show("other", QuestStatus.Active);
        pane.Find<ItemsControl>(list).ItemsSource = Array.Empty<object>();
        pane.Show("PrerequisitesSectionWrapper");
        pane.Find<ItemsControl>("PrerequisitesList").ItemsSource =
            new[] { new PrerequisiteGroupViewModel { Items = { Link("Other") } } };
        pane.Root.UpdateLayout();
    }

    /// <summary>The element with the focus, after WPF has looked for one that left the window.</summary>
    private static IInputElement FocusedElement()
    {
        Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        return Keyboard.FocusedElement;
    }

    /// <summary>
    /// Runs a case with the pane in a window, which the keyboard focus needs. A control stands
    /// before the pane, as the quest list does. It is a message-only window, which Windows never
    /// shows. It still takes the focus of the desktop while the case runs, so a case fails when
    /// another program takes the focus in that time.
    /// </summary>
    private static void InWindow(
        string list, string block,
        Action<QuestDetailPaneMarkup, QuestDetailBlocks, Hyperlink, TextBox, HwndSource> test)
        => StaThread.Run(() =>
        {
            var pane = PaneWithOneQuest(list, block);
            var blocks = new QuestDetailBlocks(pane.Find<ScrollViewer>("DetailScrollViewer"));
            blocks.Show("shown", QuestStatus.Locked);
            var elsewhere = new TextBox();

            var messageOnly = new IntPtr(-3);
            using var source = new HwndSource(new HwndSourceParameters("pane", 400, 600)
            {
                ParentWindow = messageOnly, WindowStyle = 0,
            });
            var window = new StackPanel { Children = { elsewhere, pane.Root } };
            source.RootVisual = window;
            window.UpdateLayout();

            test(pane, blocks, LinksIn(pane.Find<ItemsControl>(list)).Single(), elsewhere, source);
            return true;
        });

    #endregion

    #region The groups of the Prerequisites block

    private static TaskRequirement Row(string quest, int group = 0, string type = "complete") => new()
    {
        TaskNormalizedName = quest, GroupId = group, Status = new List<string> { type },
    };

    private static List<PrerequisiteGroupViewModel> GroupsOf(params TaskRequirement[] rows)
        => PrerequisiteGroupViewModel.BuildFor(
            new TarkovTask { Name = "shown", TaskRequirements = rows.ToList() },
            // "gone" stands for a quest that the loaded data does not have.
            row => row.TaskNormalizedName == "gone"
                ? null
                : new TarkovTask { Name = row.TaskNormalizedName, NormalizedName = row.TaskNormalizedName },
            quest => Link(quest.Name),
            TestLocalization.WithLanguage(AppLanguage.EN));

    private static string[] Describe(IEnumerable<PrerequisiteGroupViewModel> groups)
        => groups.Select(g => (g.IsOrGroup ? "or: " : "") + string.Join(
            " ", g.Items.Select(i => LeadOf(i) + i.DisplayName))).ToArray();

    /// <summary>What the row shows before the name, read from what the template binds to.</summary>
    private static string LeadOf(QuestLinkViewModel row)
        => (row.OrSeparatorVisibility == Visibility.Visible ? "OR " : "")
            + (row.BulletVisibility == Visibility.Visible ? "* " : "");

    [Theory]
    [InlineData(QuestLinkLead.None, "")]
    [InlineData(QuestLinkLead.Bullet, "* ")]
    [InlineData(QuestLinkLead.Or, "OR ")]
    public void A_row_starts_with_nothing_or_a_bullet_or_the_word_OR(QuestLinkLead lead, string shown)
        => Assert.Equal(shown, LeadOf(Link("next", lead: lead)));

    [Fact]
    public void A_quest_without_requirements_has_no_groups()
        => Assert.Empty(GroupsOf());

    [Fact]
    public void Plain_requirements_come_first_and_each_OR_group_is_one_group()
        => Assert.Equal(
            new[] { "* a", "* b", "or: * x OR y" },
            Describe(GroupsOf(Row("x", 1), Row("a"), Row("y", 1), Row("b"))));

    [Fact]
    public void An_OR_group_of_one_row_shows_as_a_plain_requirement()
        => Assert.Equal(new[] { "* x" }, Describe(GroupsOf(Row("x", 1))));

    [Fact]
    public void A_requirement_on_a_quest_that_is_not_loaded_has_no_row()
    {
        Assert.Empty(GroupsOf(Row("gone")));
        // The first row that shows is the one without the OR before it.
        Assert.Equal(new[] { "or: * y" }, Describe(GroupsOf(Row("gone", 1), Row("y", 1))));
    }

    [Fact]
    public void An_OR_group_has_its_label_in_the_language_of_the_app()
        => Assert.Equal("OR Group", GroupsOf(Row("x", 1), Row("y", 1)).Single().OrGroupLabel);

    #endregion

    private static QuestDetailPaneMarkup PaneWithOneQuest(string list, string block)
    {
        var pane = Create();
        pane.Show(block);
        pane.Find<ItemsControl>(list).ItemsSource = RowsOf(list, "Hidden Layer");
        Arrange(pane.Root, MinWidth);
        return pane;
    }

    /// <summary>One row for a quest with this name, in the form that the list takes.</summary>
    private static object[] RowsOf(string list, string quest)
        => list == "PrerequisitesList"
            ? new object[] { new PrerequisiteGroupViewModel { Items = { Link(quest) } } }
            : new object[] { Link(quest) };

    /// <summary>
    /// A key event must name the source of the input. This one has no window, so the case takes
    /// no focus and no key from the desktop that the tests run on.
    /// </summary>
    private sealed class NoWindow : PresentationSource
    {
        internal NoWindow(DependencyObject link)
            => RootVisual = (Visual)LogicalTreeHelper.GetParent(link);

        public override Visual RootVisual { get; set; }
        public override bool IsDisposed => false;
        protected override CompositionTarget GetCompositionTargetCore() => null!;
    }
}
