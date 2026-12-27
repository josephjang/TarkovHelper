using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using TarkovHelper.Services;

namespace TarkovHelper.Pages.Components;

/// <summary>One option of the map filter: a map, or "Any location" (<see cref="QuestMapOptions"/>).</summary>
public sealed class MapFilterOption : INotifyPropertyChanged
{
    private string _name;
    private int _count;

    public MapFilterOption(string key, string name)
    {
        Key = key;
        _name = name;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>What the filter, the counts and the stored setting name the option by.</summary>
    public string Key { get; }

    public bool IsAnyLocation => Key == QuestMapOptions.AnyLocation;

    public string Name
    {
        get => _name;
        set
        {
            _name = value;
            Notify(nameof(Name));
        }
    }

    /// <summary>How many quests the list would show with this option as the only selected one.</summary>
    public int Count
    {
        get => _count;
        set
        {
            _count = value;
            Notify(nameof(Count));
        }
    }

    /// <summary>What a screen reader says for the option: everything it shows as text.</summary>
    public string AccessibleName => $"{Name}, {Count}";

    public string AutomationId => AutomationIdOf(Key);

    /// <summary>The automation id of an option, for the end-to-end tests.</summary>
    public static string AutomationIdOf(string key) => $"MapOption_{key}";

    private void Notify(string property)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(AccessibleName)));
    }
}

/// <summary>
/// The map filter of the quest page. Closed, it looks like the combo box beside it. Its list has a
/// checkbox and a count for each option, and stays open while the user selects several.
/// <para>
/// It is a ComboBox for the parts that a drop-down needs. A ComboBox gives the button, the return
/// of the focus and the expanded state for UI Automation. Its mouse capture closes the list on a
/// click outside. The list also closes when the focus leaves it, as it does when the page leaves
/// the window. The control has no items of its own, because a ComboBox selects only one. The
/// options are in the ListBox of its template (MapFilterStyle in QuestListPage.xaml). The
/// SelectionChanged event of that list bubbles, so a handler on this control hears every change of
/// the selection.
/// </para>
/// <para>
/// The page decides when a filter pass runs, and hands over the maps, the texts and the counts.
/// They change the options in place, so a refresh leaves an open list, its focused option and its
/// scroll position alone.
/// </para>
/// </summary>
public sealed class MapFilterBox : ComboBox
{
    private readonly ObservableCollection<MapFilterOption> _options = new()
    {
        new MapFilterOption(QuestMapOptions.AnyLocation, string.Empty),
    };

    private LocalizationService _loc = null!;
    private FrameworkElement _button = null!;
    private TextBlock _selectionText = null!;
    private ListBox _list = null!;
    private Button _clear = null!;

    /// <summary>The keys of all options, in the order of the list.</summary>
    public IReadOnlyList<string> OptionKeys => _options.Select(o => o.Key).ToList();

    /// <summary>The keys of the selected options, in the order of the list.</summary>
    public IReadOnlyList<string> SelectedKeys => SelectedOptions.Select(o => o.Key).ToList();

    private IEnumerable<MapFilterOption> SelectedOptions => _options.Where(o => _list.SelectedItems.Contains(o));

    /// <summary>Selects these options and no others. A key without an option is left out.</summary>
    public void Select(IReadOnlyCollection<string> keys)
    {
        _list.UnselectAll();
        foreach (var option in _options.Where(o => keys.Contains(o.Key))) _list.SelectedItems.Add(option);
    }

    /// <summary>
    /// Shows an option for each of these maps, by name, after "Any location". An option that stays
    /// keeps its place in the selection and the focus. A map that is gone leaves the selection.
    /// </summary>
    public void SetMaps(IReadOnlyList<(string Key, string Name)> maps)
    {
        maps = maps.OrderBy(m => m.Key).ToList();

        foreach (var gone in _options.Where(o => !o.IsAnyLocation && maps.All(m => m.Key != o.Key)).ToList())
        {
            if (_list.ItemContainerGenerator.ContainerFromItem(gone) is ListBoxItem { IsKeyboardFocused: true })
                FocusOption(_options[0]);
            _options.Remove(gone);
        }

        for (var i = 0; i < maps.Count; i++)
        {
            var place = i + 1;
            if (place == _options.Count || _options[place].Key != maps[i].Key)
                _options.Insert(place, new MapFilterOption(maps[i].Key, maps[i].Name));
        }
    }

    /// <summary>Shows the counts of <see cref="QuestListFilter.CountByMapOption"/>.</summary>
    public void ShowCounts(IReadOnlyDictionary<string, int> counts)
    {
        foreach (var option in _options) option.Count = counts[option.Key];
    }

    /// <summary>
    /// Writes the texts in the app's language. The page calls it first, and again when the language
    /// changes. The names of the maps are not translated.
    /// </summary>
    public void UpdateTexts(LocalizationService loc)
    {
        _loc = loc;
        _options.Single(o => o.IsAnyLocation).Name = loc.MapFilterAnyLocation;
        _clear.Content = loc.MapFilterClear;
        ShowSelection();
    }

    protected override void OnInitialized(EventArgs e)
    {
        base.OnInitialized(e);
        // The page writes the options and the selection before the first layout does this.
        ApplyTemplate();
    }

    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        _button = (FrameworkElement)GetTemplateChild("DropDownButton");
        _selectionText = (TextBlock)GetTemplateChild("SelectionText");
        _list = (ListBox)GetTemplateChild("OptionList");
        _clear = (Button)GetTemplateChild("ClearButton");

        _list.ItemsSource = _options;
        _list.SelectionChanged += (_, _) => ShowSelection();
        // A list item selects on either button, and an entry of a combo box only on the left one.
        _list.PreviewMouseRightButtonDown += (_, e) => e.Handled = true;
        _clear.Click += (_, _) => _list.UnselectAll();
        ((Popup)GetTemplateChild("DropDown")).Opened += (_, _) => FocusOption(SelectedOptions.FirstOrDefault() ?? _options[0]);
    }

    /// <summary>
    /// A held Space acts once. The first key-down opens the list and moves the focus to an option,
    /// and each repeat would select or deselect that option.
    /// </summary>
    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        if (e.IsRepeat && e.Key == Key.Space) e.Handled = true;
        base.OnPreviewKeyDown(e);
    }

    /// <summary>
    /// A ComboBox opens with Alt+Down, and Enter closes it. Here Enter and Space open the list and
    /// never close it. Space on an option, and both keys on Clear, do not come this far.
    /// </summary>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key is Key.Enter or Key.Space)
        {
            IsDropDownOpen = true;
            e.Handled = true;
            return;
        }
        base.OnKeyDown(e);
    }

    private void ShowSelection()
    {
        var names = SelectedOptions.Select(o => o.Name).ToList();
        _selectionText.Text = names.Count switch
        {
            0 => _loc.MapFilterAllMaps,
            1 => names[0],
            _ => string.Format(_loc.MapFilterSelectedFormat, names.Count),
        };
        var allNames = names.Count == 0 ? null : string.Join(", ", names);
        // On the button and not on this control, whose tooltip would also show over the open list.
        _button.ToolTip = allNames;
        AutomationProperties.SetName(this, allNames ?? _loc.MapFilterAllMaps);

        // A disabled button loses the focus, and the list closes when no part of it has the focus.
        if (names.Count == 0 && _clear.IsKeyboardFocused) FocusOption(_options[0]);
        _clear.IsEnabled = names.Count > 0;
    }

    /// <summary>The focus also scrolls the option into view.</summary>
    private void FocusOption(MapFilterOption option)
    {
        _list.UpdateLayout();
        (_list.ItemContainerGenerator.ContainerFromItem(option) as ListBoxItem)?.Focus();
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    /// <summary>
    /// The peer of a ComboBox reads the selection from the control's own items, and this control has
    /// none. The list of the options gives the selection instead.
    /// </summary>
    private sealed class Peer : ComboBoxAutomationPeer
    {
        public Peer(MapFilterBox owner) : base(owner) { }

        private AutomationPeer List => UIElementAutomationPeer.CreatePeerForElement(((MapFilterBox)Owner)._list);

        public override object GetPattern(PatternInterface patternInterface)
        {
            if (patternInterface != PatternInterface.Selection) return base.GetPattern(patternInterface);

            // A client gets no selected option that has no parent up to the window. The peers get
            // their parents only when the children are asked for.
            GetChildren();
            List.GetChildren();
            return List.GetPattern(patternInterface);
        }

        /// <summary>The popup is the parent of the list only while it is open.</summary>
        protected override List<AutomationPeer> GetChildrenCore()
        {
            var children = base.GetChildrenCore() ?? new List<AutomationPeer>();
            if (!((MapFilterBox)Owner).IsDropDownOpen) children.Add(List);
            return children;
        }
    }
}
