using System.Reflection;
using System.Windows.Controls;
using TarkovHelper.Pages;
using TarkovHelper.Pages.Components;
using TarkovHelper.Services;
using TarkovHelper.Services.Settings;
using static TarkovHelper.Tests.QuestListFitTests;

namespace TarkovHelper.Tests;

/// <summary>
/// What the quest page does with its map filter (2026-12-27-quest-map-multi-select.md, R3, R10,
/// R13, R14): the stored selection, a database update, "reset filters" and the texts. The cases run
/// the page's own methods on the filter bar of its markup, without its constructor.
/// </summary>
// Each case joins an STA thread to build the filter bar.
[Collection(SchedulingSensitiveCollection.Name)]
public sealed class QuestListMapFilterTests : IDisposable
{
    private const string MapSetting = "questList.map";

    private static readonly FieldInfo SettingsInstance =
        typeof(QuestListSettings).GetField("_instance", BindingFlags.NonPublic | BindingFlags.Static)!;

    private readonly TempStoreRoot _stores = new("quest-map-filter");
    private readonly object? _settingsBefore = SettingsInstance.GetValue(null);

    public void Dispose()
    {
        SettingsInstance.SetValue(null, _settingsBefore);
        _stores.Dispose();
    }

    /// <summary>
    /// The stored value goes through the page twice, as in a start and the first filter pass after
    /// it. Each name that the data has is selected. The rest is gone from the new value.
    /// </summary>
    [Theory]
    [InlineData("", "", "All Maps")]
    [InlineData("customs", "customs", "Customs")] // a released build stored one map
    [InlineData("any", "any", "Any location")]
    [InlineData("any,customs,woods", "any,customs,woods", "3 selected")]
    [InlineData("customs,terminal,woods", "customs,woods", "2 selected")] // no map "terminal" in the data
    [InlineData("terminal", "", "All Maps")]
    public void The_stored_selection_restores_what_the_data_has(string stored, string storedAgain, string closedText)
    {
        var store = _stores.NewStore();
        store.SetSetting(MapSetting, stored);
        SettingsInstance.SetValue(null, QuestListGroupingSettingsTests.Open(store));

        var shown = StaThread.Run(() =>
        {
            var page = new PageFilterBar("customs", "woods");
            page.Suppressed("RestoreFilterSettings");
            page.Call("SaveFilterSettings", new QuestFilterCriteria(
                "", false, false, "", page.MapFilter.SelectedKeys, QuestStatusTags.All, null));
            return page.ClosedText;
        });

        Assert.Equal(closedText, shown);
        Assert.Equal(storedAgain, store.GetSetting(MapSetting));
        Assert.Equal(storedAgain, QuestListGroupingSettingsTests.Open(store).Map);
    }

    /// <summary>
    /// The page repopulates the filter without a filter pass of its own: a pass in the middle would
    /// store the half-built state. Such a pass throws here, because the page is built without its
    /// constructor and has no localization service.
    /// </summary>
    [Fact]
    public void A_database_update_drops_only_the_selected_map_that_is_gone()
    {
        var log = StaThread.Run(() =>
        {
            var page = new PageFilterBar("customs", "woods");
            page.Select("customs", "woods");
            var shown = new List<string> { page.ClosedText };

            foreach (var maps in new[] { new[] { "factory", "woods" }, new[] { "factory" } })
            {
                page.PopulateMapFilter(maps);
                shown.Add($"{page.ClosedText}: {string.Join(" ", page.MapFilter.OptionKeys)}");
            }
            return shown;
        });

        Assert.Equal(new[] { "2 selected", "Woods: any factory woods", "All Maps: any factory" }, log);
    }

    [Fact]
    public void Reset_filters_deselects_every_option()
    {
        var (before, after) = StaThread.Run(() =>
        {
            var page = new PageFilterBar("customs", "woods");
            page.Select("any", "customs", "woods");
            var selected = page.ClosedText;
            page.Call("ResetFilters");
            return (selected, page.ClosedText);
        });

        Assert.Equal("3 selected", before);
        Assert.Equal("All Maps", after);
    }

    [Theory]
    [InlineData(AppLanguage.EN, "All Maps", "Any location", "3 selected", "Clear")]
    [InlineData(AppLanguage.KO, "모든 맵", "위치 무관", "3개 선택", "선택 해제")]
    [InlineData(AppLanguage.JA, "すべてのマップ", "場所指定なし", "3件選択", "選択解除")]
    public void The_texts_exist_in_every_language(
        AppLanguage language, string allMaps, string anyLocation, string severalSelected, string clear)
    {
        var loc = TestLocalization.WithLanguage(language);

        Assert.Equal(allMaps, loc.MapFilterAllMaps);
        Assert.Equal(anyLocation, loc.MapFilterAnyLocation);
        Assert.Equal(severalSelected, string.Format(loc.MapFilterSelectedFormat, 3));
        Assert.Equal(clear, loc.MapFilterClear);
    }

    /// <summary>
    /// The places of the page that keep the control up to date. They need the services of the
    /// running app, so this reads the source.
    /// </summary>
    [Fact]
    public void The_page_writes_the_texts_and_the_counts_whenever_they_change()
    {
        var source = SourceGuards.Read("TarkovHelper", "Pages", "QuestListPage.xaml.cs");
        string Body(string member) => SourceGuards.MemberBody(source, member);
        const string texts = "UpdateFixedTexts();";

        Assert.Contains("MapFilter.UpdateTexts(_loc);", Body("void UpdateFixedTexts("));
        Assert.Contains(texts, Body("void OnLanguageChanged("));

        // A return to the tab ends in the middle of Loaded, and a selection needs its options.
        var loaded = Body("void QuestListPage_Loaded(");
        Assert.InRange(loaded.IndexOf(texts, StringComparison.Ordinal), 0, loaded.IndexOf("return;", StringComparison.Ordinal));
        Assert.InRange(loaded.IndexOf("PopulateMapFilter();", StringComparison.Ordinal),
            0, loaded.IndexOf("RestoreFilterSettings();", StringComparison.Ordinal));

        // A database update reaches the page through its event, or on the return to the tab. The
        // page does not hear the event while another tab shows.
        const string reload = "ReloadFromDatabase";
        Assert.Contains($"Dispatcher.InvokeAsync({reload});", Body("void OnDatabaseRefreshed("));
        Assert.Contains($"{reload}();", SourceGuards.MemberBody(loaded, "if (_isUnloaded)"));
        Assert.Contains("ReloadAllForDataChange();", Body($"void {reload}("));
        Assert.Matches(
            @"LoadQuests\(\);[^}]*PopulateMapFilter\(\);[^}]*ApplyFilters\(\);", Body("void ReloadAllForDataChange("));

        // Every refresh runs ApplyFilters, and it updates the status chips and the options together.
        var apply = Body("void ApplyFilters(");
        Assert.Contains("UpdateStatusChips(criteria);", apply);
        Assert.Contains("MapFilter.ShowCounts(", apply);
        Assert.Contains("QuestListFilter.CountByMapOption(_allQuestViewModels, criteria, MapFilter.OptionKeys)", apply);
    }

    /// <summary>
    /// A page that has only its filter bar. Its map filter raises the page's own handler, the one
    /// that the markup names.
    /// </summary>
    private sealed class PageFilterBar
    {
        private readonly QuestListPage _page = TestReflection.Uninitialized<QuestListPage>();

        public PageFilterBar(params string[] maps)
        {
            var bar = FilterBar(AppLanguage.EN, SettingsService.DefaultBaseFontSize);
            foreach (var field in typeof(QuestListPage).GetFields(BindingFlags.NonPublic | BindingFlags.Instance))
                if (bar.FindName(field.Name) is { } control)
                    field.SetValue(_page, control);

            MapFilter = (MapFilterBox)bar.FindName("MapFilter")!;
            var handler = Page().Descendants().Single(e => e.Name.LocalName == nameof(MapFilterBox))
                .Attribute(nameof(MapFilterBox.SelectionChanged))!.Value;
            MapFilter.SelectionChanged += (SelectionChangedEventHandler)Delegate.CreateDelegate(
                typeof(SelectionChangedEventHandler), _page, handler);

            PopulateMapFilter(maps);
        }

        public MapFilterBox MapFilter { get; }

        public string ClosedText => ((TextBlock)MapFilter.Template.FindName("SelectionText", MapFilter)).Text;

        public void PopulateMapFilter(params string[] maps)
        {
            TestReflection.SetPrivateField(_page, "_maps", maps.ToList());
            Call("PopulateMapFilter");
        }

        /// <summary>Selects options as if the user had done it earlier, without the filter pass.</summary>
        public void Select(params string[] options) => WhileInitializing(() => MapFilter.Select(options));

        /// <summary>Calls a method of the page that Loaded runs before the filters are live.</summary>
        public void Suppressed(string method) => WhileInitializing(() => Call(method));

        public void Call(string method, params object[] arguments)
        {
            var info = typeof(QuestListPage).GetMethod(
                method, BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static);
            Assert.True(info != null, $"QuestListPage has no method '{method}'");
            info!.Invoke(info.IsStatic ? null : _page, arguments);
        }

        private void WhileInitializing(Action action)
        {
            TestReflection.SetPrivateField(_page, "_isInitializing", true);
            action();
            TestReflection.SetPrivateField(_page, "_isInitializing", false);
        }
    }
}
