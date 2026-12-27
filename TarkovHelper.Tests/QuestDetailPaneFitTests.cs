using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;
using TarkovHelper.Models;
using TarkovHelper.Pages;
using TarkovHelper.Pages.Components;
using TarkovHelper.Services;
using static TarkovHelper.Tests.QuestDetailPaneMarkup;
using static TarkovHelper.Tests.QuestListFitTests;
// The test project also references WinForms (for TarkovDBEditor); disambiguate the colliding types.
using Brushes = System.Windows.Media.Brushes;
using Button = System.Windows.Controls.Button;
using CheckBox = System.Windows.Controls.CheckBox;
using Orientation = System.Windows.Controls.Orientation;
using ScrollBar = System.Windows.Controls.Primitives.ScrollBar;
using Size = System.Windows.Size;

namespace TarkovHelper.Tests;

/// <summary>
/// The width of the detail pane (2026-12-27-quest-detail-pane.md, R8 and R9). Its objectives
/// wrapped at a fixed 260 units inside a box of 200 units with its own scrollbar. Its other rows
/// did not wrap at all, so a narrow pane cut the badge off first.
/// </summary>
// Each case joins an STA thread to lay the markup out.
[Collection(SchedulingSensitiveCollection.Name)]
public sealed class QuestDetailPaneFitTests
{
    /// <summary>
    /// Every kind of row at the smallest width of the pane, in every language and at every font
    /// size of the settings. The pane's own scrollbar takes its part of the width. The names of
    /// quests, items and traders are the widest ones that the app shows from the published data in
    /// each language. Where the data has no translation, that is the English name.
    /// </summary>
    [Theory]
    [MemberData(nameof(QuestListFitTests.LanguagesAndFontSizes), MemberType = typeof(QuestListFitTests))]
    public void Nothing_in_the_narrowest_pane_is_cut_off(AppLanguage language, double baseFontSize)
    {
        var (cutOff, texts) = StaThread.Run(() =>
        {
            var pane = FilledPane(language, baseFontSize);
            Arrange(pane, MinWidth);
            Assert.Equal(
                Visibility.Visible,
                pane.Find<ScrollViewer>("DetailScrollViewer").ComputedVerticalScrollBarVisibility);
            return (CutOff(pane.Root), VisibleTexts(pane.Root));
        });

        Assert.Empty(cutOff);
        // The case is about nothing unless every kind of row is really there.
        Assert.All(
            new[]
            {
                "FIR", "OR ", LongestItem(language), LongestQuest(language), "Done", "BEAR", "100%",
                TestLocalization.WithLanguage(language).GetNextQuestNote(PrerequisiteCondition.CompletedOrFailed),
                TestLocalization.WithLanguage(language).GetPrerequisiteNote(PrerequisiteCondition.CompletedOrFailed),
            },
            expected => Assert.Contains(texts, text => text.Contains(expected, StringComparison.Ordinal)));
    }

    [Theory]
    [InlineData(AppLanguage.EN)]
    [InlineData(AppLanguage.KO)]
    [InlineData(AppLanguage.JA)]
    public void The_empty_pane_shows_its_whole_text_at_the_smallest_width(AppLanguage language)
    {
        var cutOff = StaThread.Run(() =>
        {
            var pane = Create(language, SettingsService.MaxFontSize);
            pane.Find<FrameworkElement>("DetailPanel").Visibility = Visibility.Collapsed;
            pane.Show("TxtSelectQuest");
            pane.Find<TextBlock>("TxtSelectQuest").Text =
                TestLocalization.WithLanguage(language).QuestDetailEmpty;
            Arrange(pane, MinWidth);
            return CutOff(pane.Root);
        });

        Assert.Empty(cutOff);
    }

    /// <summary>
    /// Wiki and Mark Complete are the buttons of a quest that is not done. Two lines of buttons
    /// would take their height from the part of the pane that scrolls.
    /// </summary>
    [Theory]
    [InlineData(AppLanguage.EN)]
    [InlineData(AppLanguage.KO)]
    [InlineData(AppLanguage.JA)]
    public void Wiki_and_Mark_Complete_share_a_line_in_the_narrowest_pane(AppLanguage language)
    {
        var (wiki, complete) = StaThread.Run(() =>
        {
            var pane = FilledPane(language, SettingsService.DefaultBaseFontSize);
            Arrange(pane, MinWidth);
            return (BoundsOf(pane.Find<Button>("BtnWiki"), pane.Root),
                BoundsOf(pane.Find<Button>("BtnComplete"), pane.Root));
        });

        Assert.Equal(wiki.Top, complete.Top, 0.5);
    }

    /// <summary>
    /// The check for cut-off rows must be able to fail. The row form that the pane had before, one
    /// horizontal StackPanel, loses its badge in it.
    /// </summary>
    [Fact]
    public void A_row_that_does_not_wrap_is_reported()
    {
        var cutOff = StaThread.Run(() =>
        {
            var pane = Create();
            pane.Show("ObjectivesSection");
            pane.Find<StackPanel>("ObjectivesList").Children.Add(new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Children =
                {
                    new TextBlock { Text = LongestQuest(AppLanguage.EN) },
                    new Border { Child = new TextBlock { Text = "Locked" } },
                },
            });
            Arrange(pane, MinWidth);
            return CutOff(pane.Root);
        });

        Assert.Contains(cutOff, report => report.Contains("Locked", StringComparison.Ordinal));
    }

    [Fact]
    public void A_wide_pane_gives_its_width_to_the_objectives()
    {
        const double width = 800;

        var textWidth = StaThread.Run(() =>
        {
            var pane = Create();
            pane.Show("ObjectivesSection");
            pane.Find<StackPanel>("ObjectivesList").Children.Add(Objective(LongObjective));
            Arrange(pane, width);
            return Descendants<TextBlock>(pane.Find<StackPanel>("ObjectivesList")).Single().ActualWidth;
        });

        Assert.InRange(textWidth, 600, width);
    }

    /// <summary>
    /// The pane scrolls as a whole. The objectives had a scrolling box of their own, so the player
    /// worked two scrollbars.
    /// </summary>
    [Fact]
    public void The_pane_has_one_scrollbar_and_no_objective_is_below_an_inner_edge()
    {
        const int objectives = 44; // the Collector quest, which has the most

        var (scrollers, shown, height) = StaThread.Run(() =>
        {
            var pane = Create();
            pane.Show("ObjectivesSection");
            var list = pane.Find<StackPanel>("ObjectivesList");
            for (var i = 0; i < objectives; i++) list.Children.Add(Objective(LongObjective));
            Arrange(pane, MinWidth);
            return (
                Descendants<ScrollViewer>(pane.Root).Select(s => s.Name).ToArray(),
                list.Children.OfType<FrameworkElement>().Sum(row => row.ActualHeight),
                pane.Find<FrameworkElement>("ObjectivesSection").ActualHeight);
        });

        Assert.Equal(new[] { "DetailScrollViewer" }, scrollers);
        Assert.True(height > shown, $"the block is {height:F0} high for {shown:F0} of objectives");
    }

    #region One objective

    [Theory]
    [InlineData("Eliminate any 3 targets on [[Woods]]", false)]
    [InlineData("(''Optional'') Obtain the Labrys access keycard", true)]
    public void Checking_an_objective_draws_the_line_and_unchecking_removes_it(
        string objective, bool hasBadge)
    {
        var states = StaThread.Run(() =>
        {
            var row = Objective(objective);
            var checkBox = row.Children.OfType<CheckBox>().Single();
            var text = row.Children.OfType<TextBlock>().Single();
            var reported = new List<bool>();
            row.CompletedChanged += (_, isCompleted) => reported.Add(isCompleted);
            bool HasLine() => text.TextDecorations?.Any(d => d.Location == TextDecorationLocation.Strikethrough) == true;

            var before = HasLine();
            checkBox.IsChecked = true;
            var after = (HasLine(), text.Opacity);
            checkBox.IsChecked = false;
            return (before, after, Back: (HasLine(), text.Opacity), reported, Badges: row.Children.OfType<Border>().Count());
        });

        Assert.False(states.before);
        Assert.Equal((true, 0.6), states.after);
        Assert.Equal((false, 1.0), states.Back);
        Assert.Equal(new[] { true, false }, states.reported);
        Assert.Equal(hasBadge ? 1 : 0, states.Badges);
    }

    [Fact]
    public void An_objective_that_was_checked_before_opens_with_the_line()
    {
        var (isChecked, line) = StaThread.Run(() =>
        {
            var row = new ObjectiveRow(LongObjective, true, "Optional", Brushes.White, Brushes.Gold);
            return (row.Children.OfType<CheckBox>().Single().IsChecked,
                row.Children.OfType<TextBlock>().Single().TextDecorations.Single().Location);
        });

        Assert.True(isChecked);
        Assert.Equal(TextDecorationLocation.Strikethrough, line);
    }

    [Fact]
    public void The_optional_badge_has_the_word_it_is_given_and_the_text_loses_the_marker()
    {
        var (badge, text) = StaThread.Run(() =>
        {
            var row = new ObjectiveRow(
                "(''Optional'') Obtain the keycard", false, "선택 사항", Brushes.White, Brushes.Gold);
            return (((TextBlock)row.Children.OfType<Border>().Single().Child).Text,
                QuestListFitTests.TextOf(row.Children.OfType<TextBlock>().Single()));
        });

        Assert.Equal("선택 사항", badge);
        Assert.Equal("Obtain the keycard", text);
    }

    private static ObjectiveRow Objective(string objective)
        => new(objective, false, "Optional", Brushes.White, Brushes.Gold);

    #endregion

    #region Filling the pane

    private const string LongObjective =
        "Locate and mark the first [[LAV III]] with an [[MS2000 Marker]] near the destroyed "
        + "<font color=\"red\">reconnaissance</font> outpost while wearing the required equipment on Reserve";

    private static string LongestQuest(AppLanguage language) => language switch
    {
        AppLanguage.KO => "더 높은 곳을 향해! - 파트 6 [PVP ZONE]",
        _ => "The Survivalist Path - Unprotected but Dangerous",
    };

    private static string LongestItem(AppLanguage language) => language switch
    {
        AppLanguage.KO => "에이스소 엑스프레스 반자동 생화학 분석기 (Aceso Xpress semi-automatic biochemical analyzer)",
        AppLanguage.JA => "Accuracy International AXMC .338 LM ボルトアクション スナイパーライフル",
        _ => "Accuracy International AXMC .338 LM bolt-action sniper rifle",
    };

    private static string LongestTrader(AppLanguage language) => language switch
    {
        AppLanguage.KO => "BTR 조종수",
        _ => "Peacekeeper",
    };

    /// <summary>
    /// The pane with every block shown and a row of every kind in it, written the way the page
    /// writes them.
    /// </summary>
    private static QuestDetailPaneMarkup FilledPane(AppLanguage language, double baseFontSize)
    {
        var loc = TestLocalization.WithLanguage(language);
        var pane = Create(language, baseFontSize);
        void Text(string name, string text) => pane.Find<TextBlock>(name).Text = text;
        void Button(string name, string text) => pane.Find<Button>(name).Content = text;
        void Rows(string name, params object[] rows) => pane.Find<ItemsControl>(name).ItemsSource = rows;

        var quest = LongestQuest(language);
        var trader = LongestTrader(language);
        var loyaltyBadge = $"{trader} LL3";

        // The fixed part.
        pane.Show("PnlFilteredOutNotice");
        Text("TxtFilteredOutNotice", loc.QuestHiddenByFilters);
        Button("BtnShowInList", loc.ShowInList);
        // In the app the application's TextBlock style reaches into a button and sets the base
        // font size, whatever the button asks for. This tree has no application.
        pane.Find<Button>("BtnShowInList").SetResourceReference(TextElement.FontSizeProperty, "BaseFontSize");
        Text("TxtDetailName", quest);
        Text("TxtDetailSubtitle", LongestQuest(AppLanguage.EN));
        Button("BtnWiki", loc.QuestDetailWikiButton);
        Button("BtnComplete", loc.QuestDetailCompleteButton);
        Button("BtnReset", loc.QuestDetailResetButton);
        pane.Show("PnlFailsWarning");
        Text("TxtFailsWarning", loc.QuestDetailFailsWarning);
        Rows("FailsWarningList", Link(quest, loyaltyBadge, trader));
        Text("TxtDetailTraderLabel", loc.QuestDetailTraderLabel);
        Text("TxtDetailTrader", trader);
        Text("TxtDetailStatusLabel", loc.QuestDetailStatusLabel);
        Text("TxtDetailStatus", loyaltyBadge);
        Text("TxtDetailMapLabel", loc.QuestDetailMapLabel);
        Text("TxtDetailMap", "Customs, Lighthouse, Reserve, Streets of Tarkov, Woods");

        // The blocks.
        pane.Show("RequiredItemsSectionWrapper");
        Text("TxtRequiredItemsHeader", loc.QuestDetailRequiredItems);
        Rows("RequiredItemsList",
            new RequiredItemViewModel
            {
                DisplayText = $"{LongestItem(language)} x1", FoundInRaid = true,
                RequirementType = loc.GetQuestItemKind("Handover"),
            },
            new RequiredItemViewModel
            {
                DisplayText = "MS2000 Marker x3", RequirementType = loc.GetQuestItemKind("Required"), IsFulfilled = true,
            });

        pane.Show("KappaProgressSection");
        Text("TxtKappaProgressHeading", loc.KappaProgressHeading);
        Text("TxtKappaProgress", string.Format(loc.KappaCountFormat, 13, 13));
        Text("TxtKappaProgressPercent", "100%");
        Button("BtnShowKappaQuests", loc.ShowKappaQuests);

        pane.Show("RequirementsSectionWrapper");
        Text("TxtRequirementsHeader", loc.QuestDetailRequirements);
        Rows("RequirementsList", RequirementLines(loc, trader).ToArray<object>());

        pane.Show("ObjectivesSection");
        Text("TxtObjectivesHeader", loc.QuestDetailObjectives);
        var objectives = pane.Find<StackPanel>("ObjectivesList");
        foreach (var objective in new[] { LongObjective, "(''Optional'') " + LongObjective })
            objectives.Children.Add(new ObjectiveRow(
                objective, true, loc.QuestDetailOptional, Brushes.White, Brushes.Gold));

        pane.Show("PrerequisitesSectionWrapper");
        Text("TxtPrerequisitesHeader", loc.QuestDetailPrerequisites);
        Rows("PrerequisitesList",
            new PrerequisiteGroupViewModel { Items = { Link(quest, "Done", lead: QuestLinkLead.Bullet) } },
            new PrerequisiteGroupViewModel
            {
                GroupId = 1, OrGroupLabel = loc.QuestDetailOrGroup,
                Items =
                {
                    Link(quest, "Locked", lead: QuestLinkLead.Bullet),
                    Link(quest, loyaltyBadge, lead: QuestLinkLead.Or,
                        note: loc.GetPrerequisiteNote(PrerequisiteCondition.CompletedOrFailed)),
                },
            });

        pane.Show("NextQuestsSectionWrapper");
        Text("TxtNextQuestsHeader", loc.QuestDetailNextQuests);
        Rows("NextQuestsList",
            Link(quest, loyaltyBadge, lead: QuestLinkLead.Bullet),
            Link(quest, "Active", lead: QuestLinkLead.Bullet,
                note: loc.GetNextQuestNote(PrerequisiteCondition.CompletedOrFailed)));

        pane.Show("AlternativeQuestsSectionWrapper");
        Text("TxtOtherChoicesHeader", loc.QuestDetailOtherChoices);
        Text("TxtMutuallyExclusive", loc.QuestDetailMutuallyExclusive);
        Rows("AlternativeQuestsList", Link(quest, "Failed", trader));

        return pane;
    }

    private static List<RequirementLineViewModel> RequirementLines(LocalizationService loc, string trader)
    {
        var task = LoyaltyFixtures.Quest(trader, (LoyaltyFixtures.Peacekeeper, trader, 4));
        task.RequiredEdition = "EOD";
        task.ExcludedEdition = "Unheard";
        task.RequiredPrestigeLevel = 2;
        task.Faction = "Bear";
        task.RequiredLevel = 65;
        task.RequiredScavKarma = -0.25;
        return RequirementLineViewModel.BuildFor(
            task, LoyaltyFixtures.Settings(playerLevel: 15, scavRep: 1.25), loc,
            _ => trader, new RequirementLineBrushes(Brushes.White, Brushes.Orange));
    }

    #endregion

    #region Measuring

    /// <summary>
    /// Lays the pane out in a low window, so that it needs its scrollbar: that is when the rows
    /// have the least width.
    /// </summary>
    private static void Arrange(QuestDetailPaneMarkup pane, double width)
    {
        var size = new Size(width, 4000);
        pane.Root.Measure(size);
        pane.Root.Arrange(new Rect(size));
        pane.Root.UpdateLayout();

        var scroller = pane.Find<ScrollViewer>("DetailScrollViewer");
        if (scroller.ActualHeight <= 0) return;

        size.Height -= scroller.ActualHeight - Math.Min(scroller.ExtentHeight, 200) / 2;
        pane.Root.Measure(size);
        pane.Root.Arrange(new Rect(size));
        pane.Root.UpdateLayout();
    }

    /// <summary>
    /// The texts, badges and controls that reach past an element around them, or that got less
    /// width than they asked for. Heights do not count: the pane scrolls.
    /// </summary>
    private static List<string> CutOff(Grid root)
    {
        var reports = new List<string>();
        foreach (var element in Descendants<FrameworkElement>(root).Where(IsContent))
        {
            var bounds = BoundsOf(element, root);
            for (var parent = VisualTreeHelper.GetParent(element); parent != null && parent != root;
                 parent = VisualTreeHelper.GetParent(parent))
            {
                if (parent is not FrameworkElement around) continue;
                var limits = BoundsOf(around, root);
                if (bounds.Left >= limits.Left - 0.5 && bounds.Right <= limits.Right + 0.5) continue;

                reports.Add(
                    $"{element.GetType().Name} '{Label(element)}' spans {bounds.Left:F0} to {bounds.Right:F0} "
                    + $"in a {around.GetType().Name} from {limits.Left:F0} to {limits.Right:F0}");
                break;
            }

            if (element is TextBlock { ActualWidth: < 1 } empty && Label(empty).Trim().Length > 0)
                reports.Add($"'{Label(empty)}' has no width");
            // A text that may not wrap keeps its full width and is cut at the edge of its slot.
            if (element is TextBlock && LayoutInformation.GetLayoutClip(element) != null)
                reports.Add($"'{Label(element)}' is clipped");
        }
        return reports;
    }

    private static bool IsContent(FrameworkElement element)
        => element is TextBlock or Border or Button or CheckBox
           && element.IsVisibleIn()
           && Ancestors(element).All(a => a is not ScrollBar);

    private static string Label(FrameworkElement element)
        => string.Join(" ", Descendants<TextBlock>(element).Prepend(element as TextBlock)
            .OfType<TextBlock>().Select(AllText));

    private static List<string> VisibleTexts(Grid root)
        => Descendants<TextBlock>(root).Where(t => t.IsVisibleIn()).Select(AllText).ToList();

    /// <summary>The text of a block with the text of its links, which a TextRange leaves out.</summary>
    private static string AllText(TextBlock block)
        => string.Concat(block.Inlines.Select(inline => inline switch
        {
            Hyperlink link => QuestDetailPaneMarkup.TextOf(link),
            Run run => run.Text,
            _ => string.Empty,
        }));

    private static IEnumerable<DependencyObject> Ancestors(DependencyObject element)
    {
        for (var parent = VisualTreeHelper.GetParent(element); parent != null; parent = VisualTreeHelper.GetParent(parent))
            yield return parent;
    }

    #endregion
}

internal static class VisibilityWithoutAWindow
{
    /// <summary>
    /// Whether neither the element nor an element around it is hidden. IsVisible needs a window,
    /// which these trees do not have.
    /// </summary>
    internal static bool IsVisibleIn(this FrameworkElement element)
    {
        for (DependencyObject? e = element; e != null; e = VisualTreeHelper.GetParent(e))
            if (e is UIElement { Visibility: not Visibility.Visible }) return false;
        return true;
    }
}
