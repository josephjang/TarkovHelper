using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Markup;
using System.Windows.Media;
using System.Xml.Linq;
using TarkovHelper.Models;
using TarkovHelper.Pages;
using TarkovHelper.Pages.Components;
using TarkovHelper.Services;
// The test project also references WinForms (for TarkovDBEditor); disambiguate the colliding
// types this file measures, as ProfileDrawerFitTests does.
using Point = System.Windows.Point;
using Size = System.Windows.Size;
using ComboBox = System.Windows.Controls.ComboBox;
using ListBox = System.Windows.Controls.ListBox;
using TextBox = System.Windows.Controls.TextBox;

namespace TarkovHelper.Tests;

/// <summary>
/// The width sibling of <see cref="ProfileDrawerFitTests"/>, for the quest page: every control of
/// the filter bar has to stay inside the smallest window the app allows (R11), and a section
/// header has to keep its numbers at the list's minimum width. The markup under test is the
/// page's own, parsed out of QuestListPage.xaml and dressed in App.xaml's resources.
/// </summary>
// Each case joins an STA thread to lay the markup out.
[Collection(SchedulingSensitiveCollection.Name)]
public sealed class QuestListFitTests
{
    private static readonly XNamespace Presentation =
        "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
    private static readonly XNamespace Xaml2006 =
        "http://schemas.microsoft.com/winfx/2006/xaml";

    /// <summary>The page's outer margin (QuestListPage.xaml, the root Grid), both sides.</summary>
    private const double PageMargins = 32;

    /// <summary>Less than this shows too little of a quest name to search by.</summary>
    private const double UsableSearchWidth = 160;

    /// <summary>The quest list column's MinWidth (QuestListPage.xaml).</summary>
    private const double ListMinWidth = 300;

    private static readonly AppLanguage[] Languages = { AppLanguage.EN, AppLanguage.KO, AppLanguage.JA };

    /// <summary>Every base font size of the settings slider, in every language.</summary>
    public static TheoryData<AppLanguage, double> LanguagesAndFontSizes()
    {
        var data = new TheoryData<AppLanguage, double>();
        foreach (var language in Languages)
            for (var size = SettingsService.MinFontSize; size <= SettingsService.MaxFontSize; size += 3)
                data.Add(language, size);
        return data;
    }

    [Theory]
    [MemberData(nameof(LanguagesAndFontSizes))]
    public void Every_filter_bar_control_is_inside_the_minimum_window(AppLanguage language, double baseFontSize)
    {
        var width = ProfileDrawerFitTests.MinimumClientArea().Width - PageMargins;

        var controls = ArrangeFilterBar(language, baseFontSize, width);

        Assert.Equal(
            new[] { "TxtSearch", "ChkKappaOnly", "ChkItemRequired", "CmbTrader", "MapFilter", "ChkGroupBySection", "RbBear", "RbUsec" },
            controls.Select(c => c.Name));
        Assert.All(controls, c =>
        {
            Assert.True(c.Bounds.Left >= 0 && c.Bounds.Right <= width + 0.5,
                $"{c.Name} spans {c.Bounds.Left:F0} to {c.Bounds.Right:F0} of a {width:F0} wide bar");
            Assert.True(c.Bounds.Width >= c.Needed - 0.5,
                $"{c.Name} gets {c.Bounds.Width:F0} of the {c.Needed:F0} it needs");
        });
        // Inside the window is not enough when two controls share a place.
        foreach (var a in controls)
            foreach (var b in controls.Where(b => b != a))
                Assert.False(a.Bounds.IntersectsWith(Rect.Inflate(b.Bounds, -1, -1)), $"{a.Name} covers {b.Name}");
    }

    [Fact]
    public void A_wide_filter_bar_is_one_line_that_the_search_box_fills()
    {
        const double width = 1300;

        var controls = ArrangeFilterBar(AppLanguage.EN, SettingsService.DefaultBaseFontSize, width);

        var search = controls[0];
        // One line: every control overlaps the search box vertically.
        Assert.All(controls, c =>
            Assert.True(c.Bounds.Top < search.Bounds.Bottom && c.Bounds.Bottom > search.Bounds.Top, c.Name));
        Assert.True(search.Bounds.Width > 400, $"the search box is only {search.Bounds.Width:F0} wide");
        // The last control ends where the bar's padding starts, as before the wrap.
        Assert.InRange(controls[^1].Bounds.Right, width - 20, width);
    }

    /// <summary>
    /// The text that a user without a map filter sees at all times, and the name of the option that
    /// is not a map, at the default font size. A long map name may end in an ellipsis.
    /// </summary>
    [Theory]
    [InlineData(AppLanguage.EN)]
    [InlineData(AppLanguage.KO)]
    [InlineData(AppLanguage.JA)]
    public void The_closed_map_filter_shows_its_own_texts_without_a_cut(AppLanguage language)
    {
        var texts = StaThread.Run(() =>
        {
            var root = FilterBar(language, SettingsService.DefaultBaseFontSize);
            var filter = (MapFilterBox)root.FindName("MapFilter")!;
            var text = (TextBlock)filter.Template.FindName("SelectionText", filter);

            return new[] { Array.Empty<string>(), new[] { QuestMapOptions.AnyLocation } }.Select(selection =>
            {
                filter.Select(selection);
                Arrange(root, ProfileDrawerFitTests.MinimumClientArea().Width - PageMargins);
                return (text.Text, text.ActualWidth, Needed: UntrimmedWidth(text));
            }).ToList();
        });

        var loc = TestLocalization.WithLanguage(language);
        Assert.Equal(new[] { loc.MapFilterAllMaps, loc.MapFilterAnyLocation }, texts.Select(t => t.Text));
        Assert.All(texts, t => Assert.True(t.ActualWidth >= t.Needed - 0.5,
            $"'{t.Text}' gets {t.ActualWidth:F0} of the {t.Needed:F0} it needs"));
    }

    /// <summary>
    /// A text box asks for the width of its text. If the bar gave in to that, its other controls
    /// would jump to the next line while the user types.
    /// </summary>
    [Fact]
    public void Typing_a_long_search_text_does_not_move_the_other_controls()
    {
        const double width = 900;

        var before = ArrangeFilterBar(AppLanguage.EN, SettingsService.DefaultBaseFontSize, width);
        var after = ArrangeFilterBar(
            AppLanguage.EN, SettingsService.DefaultBaseFontSize, width, searchText: new string('m', 200));

        Assert.Equal(before.Select(c => c.Bounds), after.Select(c => c.Bounds));
    }

    [Theory]
    [InlineData(AppLanguage.EN)]
    [InlineData(AppLanguage.KO)]
    [InlineData(AppLanguage.JA)]
    public void A_section_header_keeps_its_name_and_numbers_at_the_minimum_list_width(AppLanguage language)
    {
        // The row's own padding (SectionHeaderButtonStyle). Content past it is clipped.
        const double padding = 12;
        var width = ListMinWidth - SystemParameters.VerticalScrollBarWidth;

        var (texts, isExpanded, titleNeeds) = StaThread.Run(() =>
        {
            var root = Parse(Named("SectionHeaderButtonStyle"), HeaderTemplate());
            Dress(root, language, SettingsService.DefaultBaseFontSize);
            var row = new ContentPresenter
            {
                Content = new QuestSectionHeader(
                    // The largest loyalty section holds 93 quests.
                    LoyaltySection.LL1, new QuestSectionCounts(Done: 88, Total: 93, Active: 70),
                    isExpanded: true, language),
            };
            root.Children.Add(row);
            Arrange(root, width);

            var button = Descendants<SectionHeaderButton>(root).Single();
            var title = Descendants<TextBlock>(button)
                .Single(t => t.Text == LocalizationService.GetLoyaltySectionName(language, LoyaltySection.LL1));
            return (Descendants<TextBlock>(button)
                .Select(t => (Text: TextOf(t), Bounds: BoundsOf(t, root))).ToList(),
                button.IsExpanded, UntrimmedWidth(title));
        });

        Assert.True(isExpanded);
        Assert.Equal(3, texts.Count);
        Assert.Contains(texts, t => t.Text.EndsWith("88/93", StringComparison.Ordinal));
        Assert.Contains(texts, t => t.Text.EndsWith("70", StringComparison.Ordinal));
        Assert.All(texts, t => Assert.True(
            t.Bounds.Left >= padding && t.Bounds.Right <= width - padding + 0.5,
            $"'{t.Text}' spans {t.Bounds.Left:F0} to {t.Bounds.Right:F0} of {width:F0}"));
        // The level stands at the end of the title, where trimming starts.
        Assert.True(texts[0].Bounds.Width >= titleNeeds - 0.5,
            $"the title gets {texts[0].Bounds.Width:F0} of the {titleNeeds:F0} it needs");
        foreach (var a in texts)
            foreach (var b in texts.Where(b => b != a))
                Assert.False(a.Bounds.IntersectsWith(Rect.Inflate(b.Bounds, -1, -1)), $"'{a.Text}' covers '{b.Text}'");
    }

    /// <summary>
    /// Both kinds of row set their Width to the viewport's, also after the list got narrower. The
    /// test reads Width because a stretched row has the right ActualWidth too, until the virtualizing
    /// panel remembers an old one. A header still cannot take the focus.
    /// </summary>
    [Fact]
    public void Quest_rows_and_section_headers_are_as_wide_as_the_list()
    {
        const double wide = 600;

        var (rows, isHeaderFocusable, headerName) = StaThread.Run(() =>
        {
            var root = Parse(Named("QuestListBoxItem"), Named("SectionHeaderListBoxItem"));
            Dress(root, AppLanguage.EN, SettingsService.DefaultBaseFontSize);
            var header = new QuestSectionHeader(
                LoyaltySection.LL1, new QuestSectionCounts(Done: 1, Total: 2, Active: 1),
                isExpanded: true, AppLanguage.EN);
            var quest = new ListBoxItem { Content = "quest", Style = (Style)root.FindResource("QuestListBoxItem") };
            var section = new ListBoxItem
            {
                Content = "section", DataContext = header, Style = (Style)root.FindResource("SectionHeaderListBoxItem"),
            };
            var list = new ListBox { Items = { section, quest } };
            root.Children.Add(list);

            var measured = new List<(double Viewport, double Quest, double Section)>();
            foreach (var width in new[] { wide, ListMinWidth })
            {
                Arrange(root, width);
                measured.Add((Descendants<ScrollViewer>(list).Single().ViewportWidth, quest.Width, section.Width));
            }
            return (measured, section.Focusable,
                (Name: System.Windows.Automation.AutomationProperties.GetName(section), Expected: header.AccessibleName));
        });

        Assert.True(rows[1].Viewport < rows[0].Viewport, "the list did not get narrower");
        Assert.All(rows, r =>
        {
            Assert.InRange(r.Viewport, 1, wide);
            Assert.Equal(r.Viewport, r.Quest, 0.5);
            Assert.Equal(r.Viewport, r.Section, 0.5);
        });
        Assert.False(isHeaderFocusable);
        Assert.Equal(headerName.Expected, headerName.Name);
    }

    // ---- Arranging the real markup -------------------------------------------------------

    private sealed record BarControl(string Name, Rect Bounds, double Needed);

    private static List<BarControl> ArrangeFilterBar(
        AppLanguage language, double baseFontSize, double width, string searchText = "")
        => StaThread.Run(() =>
        {
            var root = FilterBar(language, baseFontSize);
            ((TextBox)root.FindName("TxtSearch")!).Text = searchText;
            Arrange(root, width);

            return Descendants<FrameworkElement>(root)
                // TemplatedParent: a combo box has a toggle button of its own.
                .Where(e => e is TextBox or ToggleButton or ComboBox && e.TemplatedParent == null)
                .Select(e => new BarControl(
                    e.Name, BoundsOf(e, root),
                    // The search box asks for the width of its text, which says nothing here.
                    e is TextBox ? UsableSearchWidth : e.DesiredSize.Width - e.Margin.Left - e.Margin.Right))
                .ToList();
        });

    /// <summary>The filter bar of the page, with the texts that the page writes into it.</summary>
    internal static Grid FilterBar(AppLanguage language, double baseFontSize)
    {
        var bar = Page().Descendants().Single(e => (string?)e.Attribute(Xaml2006 + "Name") == "FilterBar").Parent!;
        ProfileDrawerFitTests.StripEventHandlers(bar);
        var root = Parse(MapFilterStyles().Append(Named("FilterCheckBox")).Append(bar).ToArray());
        Dress(root, language, baseFontSize);

        var loc = TestLocalization.WithLanguage(language);
        ((ContentControl)root.FindName("ChkGroupBySection")!).Content = loc.GroupBySection;
        ((MapFilterBox)root.FindName("MapFilter")!).UpdateTexts(loc);
        return root;
    }

    /// <summary>The styles that the markup of the map filter names.</summary>
    internal static IEnumerable<XElement> MapFilterStyles()
        => new[] { "AccentFocusVisual", "MapFilterOptionItem", "MapFilterClearButton", "MapFilterStyle" }.Select(Named);

    /// <summary>The width that the text of a block asks for on one line.</summary>
    private static double UntrimmedWidth(TextBlock block)
    {
        var untrimmed = new TextBlock
        {
            Text = block.Text, FontFamily = block.FontFamily, FontSize = block.FontSize, FontWeight = block.FontWeight,
        };
        untrimmed.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        return untrimmed.DesiredSize.Width;
    }

    /// <summary>
    /// QuestListPage.xaml, with its clr namespaces naming their assembly: loose XAML has none to
    /// fall back to.
    /// </summary>
    internal static XDocument Page()
        => XDocument.Parse(SourceGuards.Read("TarkovHelper", "Pages", "QuestListPage.xaml")
            .Replace("\"clr-namespace:TarkovHelper.Pages\"", $"\"{PagesNamespace}\"")
            .Replace("\"clr-namespace:TarkovHelper.Pages.Components\"", $"\"{ComponentsNamespace}\""),
            LoadOptions.PreserveWhitespace);

    private const string PagesNamespace = "clr-namespace:TarkovHelper.Pages;assembly=TarkovHelper";
    private const string ComponentsNamespace = "clr-namespace:TarkovHelper.Pages.Components;assembly=TarkovHelper";

    internal static XElement Named(string resourceKey)
        => Page().Descendants().Single(e => (string?)e.Attribute(Xaml2006 + "Key") == resourceKey);

    private static XElement HeaderTemplate()
    {
        var template = Page().Descendants(Presentation + "DataTemplate")
            .Single(e => ((string?)e.Attribute("DataType"))?.Contains("QuestSectionHeader") == true);
        // The one handler: loose XAML has no code-behind to resolve it against.
        template.Descendants().Attributes("Click").Remove();
        return template;
    }

    /// <summary>
    /// The page's elements in a Grid that carries App.xaml's resources. Styles and templates go
    /// into the Grid's own resources, everything else becomes its content.
    /// </summary>
    internal static Grid Parse(params XElement[] elements)
    {
        static bool IsResource(XElement e) => e.Name.LocalName is "Style" or "DataTemplate";
        var root = new XElement(Presentation + "Grid",
            new XAttribute(XNamespace.Xmlns + "x", Xaml2006.NamespaceName),
            new XAttribute(XNamespace.Xmlns + "sys", "clr-namespace:System;assembly=mscorlib"),
            new XAttribute(XNamespace.Xmlns + "pages", PagesNamespace),
            new XAttribute(XNamespace.Xmlns + "components", ComponentsNamespace),
            new XElement(Presentation + "Grid.Resources",
                ProfileDrawerFitTests.AppResources(), elements.Where(IsResource)),
            elements.Where(e => !IsResource(e)));
        // As written, without the indentation that ToString adds: white space inside a TextBlock is
        // a character on the screen.
        return (Grid)XamlReader.Parse(root.ToString(SaveOptions.DisableFormatting));
    }

    internal static void Dress(Grid root, AppLanguage language, double baseFontSize)
    {
        ProfileDrawerFitTests.InstallAppFont(root, language);
        ProfileDrawerFitTests.ApplyBaseFontSize(root.Resources, baseFontSize);
    }

    internal static void Arrange(FrameworkElement root, double width)
    {
        root.Measure(new Size(width, double.PositiveInfinity));
        root.Arrange(new Rect(0, 0, width, root.DesiredSize.Height));
        root.UpdateLayout();
    }

    internal static Rect BoundsOf(FrameworkElement element, Visual root)
        => element.TransformToAncestor(root).TransformBounds(new Rect(new Point(0, 0), element.RenderSize));

    internal static string TextOf(TextBlock block)
        => new System.Windows.Documents.TextRange(block.ContentStart, block.ContentEnd).Text;

    internal static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T match) yield return match;
            foreach (var nested in Descendants<T>(child)) yield return nested;
        }
    }
}
