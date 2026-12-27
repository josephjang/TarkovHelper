using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Xml.Linq;
using TarkovHelper.Models;
using TarkovHelper.Pages;
using TarkovHelper.Services;
using static TarkovHelper.Tests.QuestListFitTests;

namespace TarkovHelper.Tests;

/// <summary>
/// The quest detail pane as QuestListPage.xaml writes it, parsed out of the page and dressed in
/// App.xaml's resources, for the suites that lay it out. The page itself cannot be constructed
/// here: its constructor reaches the singletons that open the databases. Every caller runs on an
/// STA thread.
/// </summary>
internal sealed class QuestDetailPaneMarkup
{
    private static readonly XNamespace Presentation =
        "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
    private static readonly XNamespace Xaml2006 =
        "http://schemas.microsoft.com/winfx/2006/xaml";

    /// <summary>The smallest width that the splitter leaves the pane (DetailColumn's MinWidth).</summary>
    internal static double MinWidth
        => (double)Page().Descendants(Presentation + "ColumnDefinition")
            .Single(e => (string?)e.Attribute(Xaml2006 + "Name") == "DetailColumn")
            .Attribute("MinWidth")!;

    internal Grid Root { get; }

    private QuestDetailPaneMarkup(Grid root) => Root = root;

    internal static QuestDetailPaneMarkup Create(
        AppLanguage language = AppLanguage.EN,
        double baseFontSize = SettingsService.DefaultBaseFontSize)
    {
        var pane = PaneElement();
        var resources = PaneResources();
        ProfileDrawerFitTests.StripEventHandlers(pane);
        foreach (var resource in resources) ProfileDrawerFitTests.StripEventHandlers(resource);

        var root = Parse(resources.Append(pane).ToArray());
        Dress(root, language, baseFontSize);
        // A text inside a DataTemplate takes the application's TextBlock style, which this tree
        // does not have. It inherits these from the root instead, which gives the same font.
        root.SetResourceReference(TextElement.FontFamilyProperty, "AppFont");
        root.SetResourceReference(TextElement.FontSizeProperty, "BaseFontSize");
        var created = new QuestDetailPaneMarkup(root);
        // What the page does when a quest is selected.
        created.Find<FrameworkElement>("TxtSelectQuest").Visibility = Visibility.Collapsed;
        created.Show("DetailPanel");
        return created;
    }

    /// <summary>The Border that holds the pane and its empty state, as the page has it.</summary>
    internal static XElement PaneElement()
        => Page().Descendants(Presentation + "TextBlock")
            .Single(e => (string?)e.Attribute(Xaml2006 + "Name") == "TxtSelectQuest")
            .Ancestors(Presentation + "Border").First();

    internal T Find<T>(string name) where T : class
        => Root.FindName(name) as T
           ?? throw new InvalidOperationException($"The pane has no {typeof(T).Name} named '{name}'.");

    /// <summary>Shows the block or panel with this name, which the markup collapses.</summary>
    internal void Show(string name) => Find<FrameworkElement>(name).Visibility = Visibility.Visible;

    internal static IEnumerable<Hyperlink> LinksIn(DependencyObject root)
        => Descendants<TextBlock>(root).SelectMany(block => block.Inlines.OfType<Hyperlink>());

    /// <summary>The text of a link. A TextRange leaves the text of a Hyperlink out.</summary>
    internal static string TextOf(Hyperlink link)
        => string.Concat(link.Inlines.OfType<Run>().Select(run => run.Text));

    /// <summary>A row of the pane for a quest with this name.</summary>
    internal static QuestLinkViewModel Link(
        string name, string statusText = "Locked", string trader = "",
        QuestLinkLead lead = QuestLinkLead.None, string note = "")
        => new()
        {
            Task = new TarkovTask { Name = name, NormalizedName = name },
            DisplayName = name,
            StatusText = statusText,
            StatusBackground = QuestStatusBrushes.Locked,
            TraderName = trader,
            Lead = lead,
            Note = note,
        };

    /// <summary>The page's keyed styles and templates that the pane uses, in document order.</summary>
    private static XElement[] PaneResources()
        => Page().Descendants(Presentation + "UserControl.Resources").Single().Elements()
            .Where(e => (string?)e.Attribute(Xaml2006 + "Key") is { } key
                && (key.StartsWith("QuestLink", StringComparison.Ordinal)
                    || key.StartsWith("Detail", StringComparison.Ordinal)))
            .ToArray();
}
