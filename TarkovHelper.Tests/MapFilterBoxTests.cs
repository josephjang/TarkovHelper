using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using TarkovHelper.Pages;
using TarkovHelper.Pages.Components;
using TarkovHelper.Services;
using static TarkovHelper.Tests.QuestListFitTests;
// The test project also references WinForms (for TarkovDBEditor); disambiguate the colliding types.
using Button = System.Windows.Controls.Button;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using ListBox = System.Windows.Controls.ListBox;
using Orientation = System.Windows.Controls.Orientation;
using TextBox = System.Windows.Controls.TextBox;

namespace TarkovHelper.Tests;

/// <summary>
/// The control of the map filter (2026-12-27-quest-map-multi-select.md, R3, R4, R7 to R9, R11).
/// The cases drive the real control with the page's own markup in a hidden window. A key goes
/// through the input system of WPF, so its focus rules apply. Closing the list with a click outside
/// it needs the mouse capture of WPF, which only the end-to-end test has.
/// </summary>
// Each case joins an STA thread to build the control.
[Collection(SchedulingSensitiveCollection.Name)]
public sealed class MapFilterBoxTests
{
    private const string Any = QuestMapOptions.AnyLocation;

    [Fact]
    public void The_closed_control_names_one_option_and_counts_several()
        => Run(filter =>
        {
            void AssertShows(string text, string? toolTip, string accessibleName)
            {
                Assert.Equal(text, filter.ClosedText);
                Assert.Equal(toolTip, filter.DropDownButton.ToolTip);
                Assert.Equal(accessibleName, AutomationProperties.GetName(filter.Box));
            }

            AssertShows("All Maps", null, "All Maps");

            filter.Box.Select(new[] { "customs" });
            AssertShows("Customs", "Customs", "Customs");

            filter.Box.Select(new[] { "woods", "customs", Any });
            AssertShows("3 selected", "Any location, Customs, Woods", "Any location, Customs, Woods");
        });

    [Fact]
    public void The_list_shows_any_location_then_a_line_then_the_maps_with_their_counts()
        => Run(filter =>
        {
            filter.Open();

            Assert.Equal(
                new[] { "Any location 43 line", "Customs 50", "Shoreline 0", "Woods 37" },
                filter.Items.Select(item =>
                {
                    var texts = Descendants<TextBlock>(item).Select(TextOf).Reverse();
                    var line = (UIElement)item.Template.FindName("Line", item);
                    return string.Join(" ", texts) + (line.IsVisible ? " line" : "");
                }));
            // A list item is black by default, and black does not show on the dark list.
            Assert.All(filter.Items.SelectMany(Descendants<TextBlock>),
                text => Assert.Equal(filter.Box.FindResource("TextPrimaryBrush"), text.Foreground));
        });

    [Fact]
    public void An_option_without_quests_is_dimmed_and_can_still_be_selected()
        => Run(filter =>
        {
            double Opacity(string key) => ((UIElement)filter.Item(key).Template.FindName("Option", filter.Item(key))).Opacity;
            filter.Open();

            Assert.Equal(1, Opacity("customs"));
            Assert.InRange(Opacity("shoreline"), 0.2, 0.6);

            filter.Click(filter.Item("shoreline"));
            Assert.Equal(new[] { "shoreline" }, filter.Box.SelectedKeys);
        });

    [Fact]
    public void A_click_on_an_option_selects_or_deselects_it_and_leaves_the_list_open()
        => Run(filter =>
        {
            filter.Open();

            filter.Click(filter.Item("woods"));
            filter.Click(filter.Item(Any));
            Assert.Equal(new[] { Any, "woods" }, filter.Box.SelectedKeys);
            Assert.Equal("2 selected", filter.ClosedText);

            filter.Click(filter.Item("woods"));
            Assert.Equal(new[] { Any }, filter.Box.SelectedKeys);

            // The page hears each click through the event that its markup names.
            Assert.Equal(3, filter.SelectionChanges);
            Assert.True(filter.Box.IsDropDownOpen);
        });

    /// <summary>A list box item selects on either button. An entry of a combo box, as before, does not.</summary>
    [Fact]
    public void A_right_click_on_an_option_changes_nothing()
        => Run(filter =>
        {
            filter.Open();
            filter.Click(filter.Item("customs"));

            filter.Click(filter.Item("woods"), MouseButton.Right);
            filter.Click(filter.Item("customs"), MouseButton.Right);

            Assert.Equal(new[] { "customs" }, filter.Box.SelectedKeys);
            Assert.Equal(1, filter.SelectionChanges);
            Assert.True(filter.Box.IsDropDownOpen);
        });

    [Fact]
    public void Clear_deselects_every_option_and_leaves_the_list_open()
        => Run(filter =>
        {
            filter.Open();
            Assert.False(filter.Clear.IsEnabled);

            filter.Click(filter.Item("woods"));
            filter.Click(filter.Item("customs"));
            Assert.True(filter.Clear.IsEnabled);
            Assert.Equal("Clear", filter.Clear.Content);

            filter.Clear.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Empty(filter.Box.SelectedKeys);
            Assert.Equal("All Maps", filter.ClosedText);
            Assert.False(filter.Clear.IsEnabled);
            Assert.True(filter.Box.IsDropDownOpen);
            // One pass over the quests, not one for each option.
            Assert.Equal(3, filter.SelectionChanges);
        });

    [Theory]
    [InlineData(Key.Enter, false)]
    [InlineData(Key.Space, false)]
    [InlineData(Key.Down, true)]
    public void The_keyboard_opens_the_list_and_moves_to_its_first_option(Key key, bool withAlt)
        => Run(filter =>
        {
            filter.Before.Focus();
            filter.Press(Key.Tab);
            Assert.Same(filter.Box, Keyboard.FocusedElement);
            Assert.False(filter.Box.IsDropDownOpen);

            filter.Press(key, withAlt);

            Assert.True(filter.Box.IsDropDownOpen);
            Assert.Equal(Any, filter.FocusedOption);
        });

    /// <summary>A combo box opens at its selected entry too.</summary>
    [Fact]
    public void The_list_opens_at_the_first_selected_option_and_shows_it()
        => Run(filter =>
        {
            filter.SetMaps(Enumerable.Range(100, 100).Select(i => $"map-{i}").ToArray());
            filter.Box.Select(new[] { "map-198", "map-199" });

            filter.Open();

            Assert.Equal("map-198", filter.FocusedOption);
            var scroller = Descendants<ScrollViewer>(filter.List).Single();
            var option = BoundsOf(filter.Item("map-198"), scroller);
            Assert.True(option.Top >= 0 && option.Bottom <= scroller.ActualHeight,
                $"the option spans {option.Top:F0} to {option.Bottom:F0} of {scroller.ActualHeight:F0}");
        });

    /// <summary>Windows repeats the key-down of a held key, and the opened list has the focus by then.</summary>
    [Fact]
    public void A_held_space_opens_the_list_or_switches_one_option_once()
        => Run(filter =>
        {
            filter.Box.Focus();

            filter.Hold(Key.Space, keyDowns: 6);
            Assert.True(filter.Box.IsDropDownOpen);
            Assert.Equal(Any, filter.FocusedOption);
            Assert.Empty(filter.Box.SelectedKeys);
            Assert.Equal(0, filter.SelectionChanges);
            filter.Release(Key.Space);

            filter.Press(Key.Space);
            Assert.Equal(new[] { Any }, filter.Box.SelectedKeys);

            filter.Hold(Key.Space, keyDowns: 6);
            filter.Release(Key.Space);
            Assert.Empty(filter.Box.SelectedKeys);
            Assert.Equal(2, filter.SelectionChanges);
        });

    [Theory]
    [InlineData(Key.Enter)]
    [InlineData(Key.Space)]
    public void The_keyboard_selects_clears_and_closes(Key clearKey)
        => Run(filter =>
        {
            filter.Open();

            filter.Press(Key.Down);
            Assert.Equal("customs", filter.FocusedOption);
            filter.Press(Key.Space);
            filter.Press(Key.Down);
            filter.Press(Key.Down);
            filter.Press(Key.Space);
            Assert.Equal(new[] { "customs", "woods" }, filter.Box.SelectedKeys);

            filter.Press(Key.Space);
            Assert.Equal(new[] { "customs" }, filter.Box.SelectedKeys);

            // Enter opens the list on the control. In the list it does not select, and it must not
            // close, as it does in a combo box.
            filter.Press(Key.Enter);
            Assert.Equal(new[] { "customs" }, filter.Box.SelectedKeys);
            Assert.True(filter.Box.IsDropDownOpen);

            filter.Press(Key.Tab);
            Assert.Same(filter.Clear, Keyboard.FocusedElement);
            filter.Press(clearKey);
            Assert.Empty(filter.Box.SelectedKeys);
            Assert.True(filter.Box.IsDropDownOpen);
            Assert.Equal(Any, filter.FocusedOption);

            filter.Press(Key.Escape);
            Assert.False(filter.Box.IsDropDownOpen);
            Assert.Same(filter.Box, Keyboard.FocusedElement);
        });

    [Fact]
    public void A_click_on_the_control_opens_the_list_and_the_next_one_closes_it()
        => Run(filter =>
        {
            foreach (var expected in new[] { true, false, true })
            {
                filter.Click(filter.DropDownButton);
                Assert.Equal(expected, filter.Box.IsDropDownOpen);
            }
        });

    /// <summary>The page leaves the window when the user goes to another tab.</summary>
    [Fact]
    public void The_list_closes_when_the_control_leaves_the_window()
        => Run(filter =>
        {
            filter.Open();

            filter.RemoveFromWindow();

            Assert.False(filter.Box.IsDropDownOpen);
        });

    /// <summary>
    /// What each refresh of the page does, with new quest data under an open list: two maps are
    /// selected, one of them goes, and a new one comes.
    /// </summary>
    [Fact]
    public void A_refresh_leaves_the_open_list_and_its_focused_option_alone()
        => Run(filter =>
        {
            filter.Open();
            filter.Click(filter.Item("customs"));
            filter.Click(filter.Item("woods"));
            var focused = Keyboard.FocusedElement;
            Assert.Equal("woods", filter.FocusedOption);

            filter.SetMaps("factory", "shoreline", "woods");
            filter.Box.ShowCounts(filter.Box.OptionKeys.ToDictionary(key => key, key => key.Length));
            filter.Pump();

            Assert.True(filter.Box.IsDropDownOpen);
            Assert.Same(focused, Keyboard.FocusedElement);
            Assert.Equal("woods", filter.FocusedOption);
            Assert.Equal(new[] { "woods" }, filter.Box.SelectedKeys);
            Assert.Equal("Woods", filter.ClosedText);
            Assert.Equal(
                new[] { "Any location, 3", "Factory, 7", "Shoreline, 9", "Woods, 5" },
                filter.Items.Select(AutomationProperties.GetName));
        });

    [Fact]
    public void The_focus_moves_to_the_first_option_when_the_data_drops_the_focused_one()
        => Run(filter =>
        {
            filter.Open();
            filter.Press(Key.Down);
            Assert.Equal("customs", filter.FocusedOption);

            filter.SetMaps("shoreline", "woods");
            filter.Pump();

            Assert.True(filter.Box.IsDropDownOpen);
            Assert.Equal(Any, filter.FocusedOption);
        });

    [Fact]
    public void The_same_maps_in_another_order_change_nothing()
        => Run(filter =>
        {
            filter.Box.Select(new[] { "customs", "woods" });

            filter.SetMaps("woods", "shoreline", "customs");

            Assert.Equal(new[] { Any, "customs", "shoreline", "woods" }, filter.Box.OptionKeys);
            Assert.Equal(new[] { "customs", "woods" }, filter.Box.SelectedKeys);
        });

    [Fact]
    public void More_options_than_the_screen_holds_scroll_above_clear_and_stay_in_place_on_a_refresh()
        => Run(filter =>
        {
            var many = Enumerable.Range(100, 100).Select(i => $"map-{i}").ToArray();
            filter.SetMaps(many);
            filter.Open();

            var panel = (FrameworkElement)filter.Popup.Child;
            Assert.InRange(panel.ActualHeight, 100, SystemParameters.PrimaryScreenHeight);
            var (options, clear) = (BoundsOf(filter.List, panel), BoundsOf(filter.Clear, panel));
            Assert.True(options.Bottom <= clear.Top && clear.Bottom <= panel.ActualHeight,
                $"the options end at {options.Bottom:F0}, Clear spans {clear.Top:F0} to {clear.Bottom:F0} of {panel.ActualHeight:F0}");
            var scroller = Descendants<ScrollViewer>(filter.List).Single();
            Assert.True(scroller.ScrollableHeight > 0, "the options do not scroll");

            scroller.ScrollToVerticalOffset(20);
            filter.Pump();
            Assert.Equal(20, scroller.VerticalOffset);
            filter.SetMaps(many);
            filter.Box.ShowCounts(filter.Box.OptionKeys.ToDictionary(key => key, _ => 7));
            filter.Pump();
            Assert.Equal(20, scroller.VerticalOffset);
        });

    [Fact]
    public void Ui_automation_gets_the_options_and_whether_the_list_is_open()
        => Run(filter =>
        {
            var peer = UIElementAutomationPeer.CreatePeerForElement(filter.Box);
            var list = (IExpandCollapseProvider)peer.GetPattern(PatternInterface.ExpandCollapse);
            Assert.Equal(ExpandCollapseState.Collapsed, list.ExpandCollapseState);
            list.Expand();
            filter.Pump();
            Assert.Equal(ExpandCollapseState.Expanded, list.ExpandCollapseState);

            var woods = UIElementAutomationPeer.CreatePeerForElement(filter.List).GetChildren()
                .Single(option => option.GetAutomationId() == MapFilterOption.AutomationIdOf("woods"));
            Assert.Equal("Woods, 37", woods.GetName());
            var selection = (ISelectionItemProvider)woods.GetPattern(PatternInterface.SelectionItem);
            Assert.False(selection.IsSelected);
            selection.AddToSelection();
            Assert.True(selection.IsSelected);
            Assert.Equal(new[] { "woods" }, filter.Box.SelectedKeys);
        });

    [Fact]
    public void Ui_automation_gets_the_selected_options_with_the_list_closed_or_open()
        => Run(filter =>
        {
            filter.Box.Select(new[] { "customs", "woods" });

            void AssertRead() => Assert.Equal(new[] { "Customs, 50", "Woods, 37" }, filter.SelectionThatAClientReads());

            // Before the first opening the list has never been in a window.
            AssertRead();
            filter.Open();
            AssertRead();
            filter.Press(Key.Escape);
            Assert.False(filter.Box.IsDropDownOpen);
            AssertRead();
        });

    [Fact]
    public void A_language_change_translates_the_control_and_keeps_the_selection()
        => Run(filter =>
        {
            filter.Box.Select(new[] { Any });

            filter.Box.UpdateTexts(TestLocalization.WithLanguage(AppLanguage.KO));
            Assert.Equal("위치 무관", filter.ClosedText);
            Assert.Equal("위치 무관", filter.DropDownButton.ToolTip);
            Assert.Equal("선택 해제", filter.Clear.Content);

            filter.Box.Select(new[] { Any, "woods" });
            Assert.Equal("2개 선택", filter.ClosedText);
            filter.Box.UpdateTexts(TestLocalization.WithLanguage(AppLanguage.JA));
            Assert.Equal("2件選択", filter.ClosedText);
            Assert.Equal("場所指定なし, Woods", AutomationProperties.GetName(filter.Box));

            filter.Box.Select(Array.Empty<string>());
            Assert.Equal("すべてのマップ", filter.ClosedText);
        });

    // ---- The control in its hidden window --------------------------------------------------

    private static void Run(Action<Filter> test)
        => StaThread.Run(() =>
        {
            using var filter = new Filter();
            test(filter);
            return true;
        }, onHiddenDesktop: true);

    /// <summary>The control after a text box, with three maps, their counts and English texts.</summary>
    private sealed class Filter : IDisposable
    {
        private const int VirtualKeyAlt = 0x12;
        private const int VirtualKeyLeftAlt = 0xA4;

        private readonly HwndSource _window;

        public Filter()
        {
            var element = ProfileDrawerFitTests.Named(Page(), "MapFilter");
            ProfileDrawerFitTests.StripEventHandlers(element);
            var root = Parse(MapFilterStyles().Append(element).ToArray());
            Dress(root, AppLanguage.EN, SettingsService.DefaultBaseFontSize);

            Box = (MapFilterBox)root.FindName("MapFilter")!;
            Box.UpdateTexts(TestLocalization.WithLanguage(AppLanguage.EN));
            SetMaps("customs", "shoreline", "woods");
            Box.ShowCounts(new Dictionary<string, int>
            {
                [Any] = 43, ["customs"] = 50, ["shoreline"] = 0, ["woods"] = 37,
            });
            Box.SelectionChanged += (_, _) => SelectionChanges++;

            _window = MessageOnlyWindow.Create(nameof(MapFilterBoxTests), 600, 400);
            _window.RootVisual = new StackPanel { Orientation = Orientation.Vertical, Children = { Before, root } };
            Pump();
        }

        public MapFilterBox Box { get; }
        public TextBox Before { get; } = new();
        public int SelectionChanges { get; private set; }

        public ListBox List => Part<ListBox>("OptionList");
        public Button Clear => Part<Button>("ClearButton");
        public Popup Popup => Part<Popup>("DropDown");
        public ToggleButton DropDownButton => Part<ToggleButton>("DropDownButton");
        public string ClosedText => Part<TextBlock>("SelectionText").Text;

        public IEnumerable<ListBoxItem> Items
            => List.Items.Cast<object>().Select(o => (ListBoxItem)List.ItemContainerGenerator.ContainerFromItem(o));

        public ListBoxItem Item(string key) => Items.Single(item => ((MapFilterOption)item.DataContext).Key == key);

        /// <summary>The option with the keyboard focus, or null when something else has it.</summary>
        public string? FocusedOption
            => Keyboard.FocusedElement is ListBoxItem { DataContext: MapFilterOption option } ? option.Key : null;

        public void SetMaps(params string[] maps)
            => Box.SetMaps(maps.Select(map => (map, char.ToUpperInvariant(map[0]) + map[1..])).ToList());

        /// <summary>Opens the list as the keyboard does, with the focus on an option.</summary>
        public void Open()
        {
            Box.Focus();
            Press(Key.Enter);
            Assert.True(Box.IsDropDownOpen, "Enter did not open the list");
        }

        public void Press(Key key, bool withAlt = false)
        {
            SetAlt(withAlt);
            Send(Keyboard.PreviewKeyDownEvent, key);
            Send(Keyboard.PreviewKeyUpEvent, key);
            SetAlt(false);
            Pump();
        }

        /// <summary>Each key-down goes to the element that has the focus at that time.</summary>
        public void Hold(Key key, int keyDowns)
        {
            for (var i = 0; i < keyDowns; i++)
            {
                Send(Keyboard.PreviewKeyDownEvent, key);
                Pump();
            }
        }

        public void Release(Key key)
        {
            Send(Keyboard.PreviewKeyUpEvent, key);
            Pump();
        }

        public void Click(UIElement target, MouseButton button = MouseButton.Left)
        {
            // As in WPF, a control that handles the preview event keeps the event from the target.
            if (!IsHandledAfter(Mouse.PreviewMouseDownEvent)) IsHandledAfter(Mouse.MouseDownEvent);
            if (!IsHandledAfter(Mouse.PreviewMouseUpEvent)) IsHandledAfter(Mouse.MouseUpEvent);
            Pump();

            bool IsHandledAfter(RoutedEvent routedEvent)
            {
                var args = new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, button)
                {
                    RoutedEvent = routedEvent,
                };
                target.RaiseEvent(args);
                return args.Handled;
            }
        }

        /// <summary>
        /// The names of the selected options, read as a screen reader does. The peers alone do not
        /// show what a client gets: WPF gives it nothing for an option without a connected parent.
        /// A client has a thread of its own, because this one has to answer it.
        /// </summary>
        public string[] SelectionThatAClientReads()
        {
            var window = _window.Handle;
            var read = Task.Run(() =>
            {
                var box = AutomationElement.FromHandle(window).FindFirst(TreeScope.Descendants,
                    new PropertyCondition(AutomationElement.AutomationIdProperty, "MapFilter"));
                return ((SelectionPattern)box.GetCurrentPattern(SelectionPattern.Pattern))
                    .Current.GetSelection().Select(option => option.Current.Name).ToArray();
            });
            var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(30);
            while (!read.IsCompleted && DateTime.UtcNow < deadline)
            {
                Pump();
                Thread.Sleep(1);
            }
            Assert.True(read.IsCompleted, "the UI Automation client got no answer");
            return read.GetAwaiter().GetResult();
        }

        /// <summary>The window stays, as in the app: another root would move the focus and close the list.</summary>
        public void RemoveFromWindow()
        {
            ((StackPanel)_window.RootVisual).Children.RemoveAt(1);
            Pump();
        }

        /// <summary>Lets WPF do everything that it has put off: layout, the opening of the popup.</summary>
        public void Pump() => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

        public void Dispose()
        {
            Box.IsDropDownOpen = false;
            _window.Dispose();
        }

        private T Part<T>(string name) where T : class => (T)Box.Template.FindName(name, Box);

        /// <summary>Through the input manager, because the Tab and arrow keys are handled there.</summary>
        private static void Send(RoutedEvent routedEvent, Key key)
        {
            var target = (UIElement)Keyboard.FocusedElement;
            InputManager.Current.ProcessInput(new KeyEventArgs(
                Keyboard.PrimaryDevice, PresentationSource.FromVisual(target)!, Environment.TickCount, key)
            {
                RoutedEvent = routedEvent,
            });
        }

        /// <summary>WPF asks Windows for the Alt key. This sets its state for this thread only.</summary>
        private static void SetAlt(bool down)
        {
            var keys = new byte[256];
            keys[VirtualKeyAlt] = keys[VirtualKeyLeftAlt] = (byte)(down ? 0x80 : 0);
            Assert.True(SetKeyboardState(keys));
        }

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetKeyboardState(byte[] keys);
    }
}
