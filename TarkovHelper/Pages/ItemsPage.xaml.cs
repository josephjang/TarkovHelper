using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using TarkovHelper.Models;
using TarkovHelper.Services;
using TarkovHelper.Services.Logging;

namespace TarkovHelper.Pages
{
    public partial class ItemsPage : UserControl
    {
        private static readonly ILogger _log = Log.For<ItemsPage>();
        private readonly LocalizationService _loc = LocalizationService.Instance;
        private readonly QuestProgressService _questProgressService = QuestProgressService.Instance;
        private readonly HideoutProgressService _hideoutProgressService = HideoutProgressService.Instance;
        private readonly ItemInventoryService _inventoryService = ItemInventoryService.Instance;
        private readonly ImageCacheService _imageCache = ImageCacheService.Instance;
        private List<AggregatedItemViewModel> _allItemViewModels = new();
        private Dictionary<string, TarkovItem>? _itemLookup;
        private HashSet<string> _allCategories = new(StringComparer.OrdinalIgnoreCase);
        private bool _isInitializing = true;
        private bool _isDataLoaded = false;
        private bool _isUnloaded = false;
        private bool _needsRefreshOnLoad = false; // Flag to indicate data refresh needed after unload
        private string? _pendingItemSelection = null;

        /// <summary>
        /// The pass the current rows were aggregated under, so the detail pane's quest sources
        /// name exactly the quests the list counted (see <see cref="RenderPass"/>). Captured once
        /// per load and remembered, never re-read live: a fresh pass could name quests the list
        /// was not built from. Null until the first load.
        /// <para>
        /// It cannot go stale behind the rows: every event that can change the list runs a full
        /// <see cref="LoadItemsAsync"/>, which captures a new pass.
        /// </para>
        /// </summary>
        private RenderPass? _listPass;

        /// <summary>
        /// Collapses the profile-scoped settings burst into one rebuild. SettingsService raises all
        /// seven of its changed events on every published reload (profile switch, profile reset,
        /// self-heal), five of which this page consumes, and each one used to run the full
        /// <see cref="LoadItemsAsync"/> aggregation plus a background image pass. Built by
        /// <see cref="RefreshCoalescer.OnDispatcher"/> in the constructor BODY, not here:
        /// <see cref="System.Windows.Threading.DispatcherObject.Dispatcher"/> is only set once the
        /// base constructor has run, which is after field initializers.
        /// </summary>
        private readonly RefreshCoalescer _settingsRefresh;

        // Currency items should count by reference count, not total amount
        private static readonly HashSet<string> CurrencyItems = new(StringComparer.OrdinalIgnoreCase)
        {
            "roubles", "dollars", "euros"
        };

        private static bool IsCurrency(string normalizedName) => CurrencyItems.Contains(normalizedName);

        // Category grouping: map detailed categories to broader parent categories
        private static readonly Dictionary<string, string> CategoryMapping = new(StringComparer.OrdinalIgnoreCase)
        {
            // Provisions (Food & Drinks)
            { "Food", "Provisions" },
            { "Drinks", "Provisions" },

            // Medical
            { "Medkits", "Medical" },
            { "Medical supplies", "Medical" },
            { "Injury treatment", "Medical" },
            { "Stimulants", "Medical" },
            { "Drugs", "Medical" },

            // Gear
            { "Armor vests", "Gear" },
            { "Armor plates", "Gear" },
            { "Chest rigs", "Gear" },
            { "Backpacks", "Gear" },
            { "Headwear", "Gear" },
            { "Eyewear", "Gear" },
            { "Face cover", "Gear" },
            { "Earpieces", "Gear" },
            { "Armbands", "Gear" },
            { "Special equipment", "Gear" },

            // Barter items
            { "Electronics", "Barter" },
            { "Building materials", "Barter" },
            { "Flammable materials", "Barter" },
            { "Energy elements", "Barter" },
            { "Household goods", "Barter" },
            { "Tools", "Barter" },
            { "Valuables", "Barter" },
            { "Tarko figurines", "Barter" },
            { "Other", "Barter" },

            // Info & Keys
            { "Info items", "Info & Keys" },
            { "Keys", "Info & Keys" },
            { "Keycards", "Info & Keys" },
            { "Maps", "Info & Keys" },
            { "Extraction intel", "Info & Keys" },

            // Containers
            { "Containers & cases", "Containers" },
            { "Secure containers", "Containers" },

            // Money
            { "Money", "Money" },
            { "Currency", "Money" },

            // Ammo
            { "Rounds", "Ammo" },
            { "Ammo boxes", "Ammo" },
            { "Ammo packs", "Ammo" },
            { "Ammunition", "Ammo" },
            { "Shrapnel", "Ammo" },

            // Weapon mods
            { "Mounts", "Weapon Mods" },
            { "Stocks & chassis", "Weapon Mods" },
            { "Handguards", "Weapon Mods" },
            { "Barrels", "Weapon Mods" },
            { "Magazines", "Weapon Mods" },
            { "Flash hiders & muzzle brakes", "Weapon Mods" },
            { "Suppressors", "Weapon Mods" },
            { "Muzzle adapters", "Weapon Mods" },
            { "Iron sights", "Weapon Mods" },
            { "Pistol grips", "Weapon Mods" },
            { "Receivers and slides", "Weapon Mods" },
            { "Charging handles", "Weapon Mods" },
            { "Gas blocks", "Weapon Mods" },
            { "Foregrips", "Weapon Mods" },
            { "Auxiliary parts", "Weapon Mods" },
            { "Bipods", "Weapon Mods" },
            { "Underbarrel grenade launchers", "Weapon Mods" },

            // Optics
            { "Scopes", "Optics" },
            { "Assault scopes", "Optics" },
            { "Reflex sights", "Optics" },
            { "Compact reflex sights", "Optics" },
            { "Night vision scopes", "Optics" },
            { "Thermal vision sights", "Optics" },

            // Tactical devices
            { "Flashlights", "Tactical" },
            { "Tactical combo devices", "Tactical" },

            // Helmet mods
            { "Helmet mods", "Helmet Mods" },

            // Weapons
            { "Weapons", "Weapons" },

            // Quest items
            { "Quest Items", "Quest Items" },

            // Misc
            { "Posters", "Misc" },
            { "Dogtag", "Misc" },
        };

        /// <summary>
        /// The groups the item filter knows. A category without a mapping is not among them.
        /// </summary>
        internal static IReadOnlyCollection<string> CategoryGroups => CategoryMapping.Values;

        /// <summary>
        /// Get the parent/grouped category for a given category
        /// </summary>
        internal static string GetParentCategory(string? category)
        {
            if (string.IsNullOrEmpty(category))
                return "Other";

            // If category contains "|", take the first part (parent category)
            var baseCategory = category.Contains('|') ? category.Split('|')[0] : category;

            // Check if we have a mapping for this category
            if (CategoryMapping.TryGetValue(baseCategory, out var parentCategory))
                return parentCategory;

            // Return base category if no mapping found
            return baseCategory;
        }

        public ItemsPage()
        {
            _settingsRefresh = RefreshCoalescer.OnDispatcher(this, RefreshForSettingsChange);

            InitializeComponent();
            SubscribeServiceEvents();

            Loaded += ItemsPage_Loaded;
            Unloaded += ItemsPage_Unloaded;
        }

        /// <summary>
        /// The service events this page consumes. The constructor, Unloaded, and the
        /// Loaded re-subscribe all go through this pair, so an event added to one list
        /// cannot be forgotten in another (a classic WPF leak / double-subscription).
        /// </summary>
        private void SubscribeServiceEvents()
        {
            _loc.LanguageChanged += OnLanguageChanged;
            _questProgressService.ProgressChanged += OnProgressChanged;
            _hideoutProgressService.ProgressChanged += OnProgressChanged;
            _inventoryService.InventoryChanged += OnInventoryChanged;
            SettingsService.Instance.PlayerFactionChanged += OnFactionChanged;
            SettingsService.Instance.HasEodEditionChanged += OnEditionChanged;
            SettingsService.Instance.HasUnheardEditionChanged += OnEditionChanged;
            SettingsService.Instance.PrestigeLevelChanged += OnPrestigeLevelChanged;
            SettingsService.Instance.DspDecodeCountChanged += OnDspDecodeCountChanged;
            QuestDbService.Instance.DataRefreshed += OnDatabaseRefreshed;
            HideoutDbService.Instance.DataRefreshed += OnDatabaseRefreshed;
            ItemDbService.Instance.DataRefreshed += OnDatabaseRefreshed;
        }

        /// <summary>Mirror of <see cref="SubscribeServiceEvents"/>: keep the lists in sync.</summary>
        private void UnsubscribeServiceEvents()
        {
            _loc.LanguageChanged -= OnLanguageChanged;
            _questProgressService.ProgressChanged -= OnProgressChanged;
            _hideoutProgressService.ProgressChanged -= OnProgressChanged;
            _inventoryService.InventoryChanged -= OnInventoryChanged;
            SettingsService.Instance.PlayerFactionChanged -= OnFactionChanged;
            SettingsService.Instance.HasEodEditionChanged -= OnEditionChanged;
            SettingsService.Instance.HasUnheardEditionChanged -= OnEditionChanged;
            SettingsService.Instance.PrestigeLevelChanged -= OnPrestigeLevelChanged;
            SettingsService.Instance.DspDecodeCountChanged -= OnDspDecodeCountChanged;
            QuestDbService.Instance.DataRefreshed -= OnDatabaseRefreshed;
            HideoutDbService.Instance.DataRefreshed -= OnDatabaseRefreshed;
            ItemDbService.Instance.DataRefreshed -= OnDatabaseRefreshed;
        }

        private void ItemsPage_Unloaded(object sender, RoutedEventArgs e)
        {
            _isUnloaded = true;
            _needsRefreshOnLoad = true; // Mark for refresh on next load to catch changes
            // Unsubscribe from events to prevent memory leaks
            UnsubscribeServiceEvents();
        }

        private void OnInventoryChanged(object? sender, EventArgs e)
        {
            Dispatcher.Invoke(() =>
            {
                // Update inventory quantities in view models
                foreach (var vm in _allItemViewModels)
                {
                    var inventory = _inventoryService.GetInventory(vm.ItemNormalizedName);
                    vm.OwnedFirQuantity = inventory.FirQuantity;
                    vm.OwnedNonFirQuantity = inventory.NonFirQuantity;
                }
                UpdateDetailPanel();
            });
        }

        private async void OnDatabaseRefreshed(object? sender, EventArgs e)
        {
            // DB 업데이트 후 데이터 다시 로드
            await Dispatcher.InvokeAsync(async () =>
            {
                // Item lookup 새로고침
                _itemLookup = new Dictionary<string, TarkovItem>(
                    ItemDbService.Instance.GetItemLookup(), StringComparer.OrdinalIgnoreCase);

                // Items 데이터 다시 로드
                await LoadItemsAsync();
                ApplyFilters();
                UpdateDetailPanel();

                // 아이콘 백그라운드 로드
                _ = LoadImagesInBackgroundAsync();
            });
        }

        private async void ItemsPage_Loaded(object sender, RoutedEventArgs e)
        {
            // Re-subscribe events if page was previously unloaded
            if (_isUnloaded)
            {
                _isUnloaded = false;
                SubscribeServiceEvents();
            }

            // Apply localization on every load (language might have changed)
            UpdateLocalizedUIStrings();

            // Check if data needs refresh (changes might have occurred while unloaded)
            if (_isDataLoaded && _needsRefreshOnLoad)
            {
                _needsRefreshOnLoad = false;

                // Save current selection before reload (may have been set by NavigateToItem)
                var savedSelection = _selectedItemId;

                await LoadItemsAsync();
                ApplyFilters();
                _ = LoadImagesInBackgroundAsync();

                // Restore selection if there was one (fixes cross-tab navigation after tab switch)
                if (!string.IsNullOrEmpty(savedSelection))
                {
                    SelectItemInternal(savedSelection);
                }

                return;
            }

            // Skip if already loaded (avoid re-initialization on tab switch)
            if (_isDataLoaded)
            {
                return;
            }

            // Show loading overlay
            LoadingOverlay.Visibility = Visibility.Visible;
            MainContent.Visibility = Visibility.Collapsed;

            try
            {
                // Load items lookup from DB
                var itemDbService = ItemDbService.Instance;
                if (!itemDbService.IsLoaded)
                {
                    await itemDbService.LoadItemsAsync();
                }
                if (_isUnloaded) return; // Check if page was unloaded during async operation

                _itemLookup = new Dictionary<string, TarkovItem>(
                    itemDbService.GetItemLookup(), StringComparer.OrdinalIgnoreCase);
                System.Diagnostics.Debug.WriteLine($"[ItemsPage] Item lookup loaded from DB: {_itemLookup.Count} items");

                await LoadItemsAsync();
                if (_isUnloaded) return; // Check if page was unloaded during async operation

                _isInitializing = false;
                _isDataLoaded = true;
                ApplyFilters();

                // Process pending selection if any
                if (!string.IsNullOrEmpty(_pendingItemSelection))
                {
                    var pendingName = _pendingItemSelection;
                    _pendingItemSelection = null;
                    SelectItemInternal(pendingName);
                }
            }
            finally
            {
                // Hide loading overlay - show UI immediately
                LoadingOverlay.Visibility = Visibility.Collapsed;
                MainContent.Visibility = Visibility.Visible;
            }

            // Load images in background (after UI is visible)
            // Fire-and-forget, but capture exceptions
            _ = LoadImagesInBackgroundAsync().ContinueWith(t =>
            {
                if (t.IsFaulted)
                {
                    System.Diagnostics.Debug.WriteLine($"Background image loading failed: {t.Exception?.Message}");
                }
            }, TaskScheduler.Default);
        }

        private void OnLanguageChanged(object? sender, AppLanguage e)
        {
            Dispatcher.Invoke(async () =>
            {
                // Update localized UI elements
                UpdateLocalizedUIStrings();

                await LoadItemsAsync();
                ApplyFilters();
                UpdateDetailPanel();
                // Load images in background
                _ = LoadImagesInBackgroundAsync();
            });
        }

        /// <summary>
        /// Update all UI strings that need localization
        /// </summary>
        private void UpdateLocalizedUIStrings()
        {
            // Update search placeholder
            TxtSearch.Tag = _loc.ItemsSearchPlaceholder;

            // Update Source filter
            if (CmbSource.Items.Count >= 3)
            {
                ((ComboBoxItem)CmbSource.Items[0]).Content = _loc.ItemsFilterAll;
                ((ComboBoxItem)CmbSource.Items[1]).Content = _loc.ItemsFilterQuest;
                ((ComboBoxItem)CmbSource.Items[2]).Content = _loc.ItemsFilterHideout;
            }

            // Update Category dropdown (with localized category names)
            UpdateCategoryDropdown();

            // Update Fulfillment filter
            if (CmbFulfillment.Items.Count >= 4)
            {
                ((ComboBoxItem)CmbFulfillment.Items[0]).Content = _loc.ItemsFilterAllStatus;
                ((ComboBoxItem)CmbFulfillment.Items[1]).Content = _loc.ItemsFilterNotStarted;
                ((ComboBoxItem)CmbFulfillment.Items[2]).Content = _loc.ItemsFilterInProgress;
                ((ComboBoxItem)CmbFulfillment.Items[3]).Content = _loc.ItemsFilterFulfilled;
            }

            // Update checkboxes
            ChkFirOnly.Content = _loc.ItemsFilterFirOnly;
            ChkHideFulfilled.Content = _loc.ItemsFilterHideFulfilled;

            // Update Sort dropdown
            if (CmbSort.Items.Count >= 5)
            {
                ((ComboBoxItem)CmbSort.Items[0]).Content = _loc.ItemsSortName;
                ((ComboBoxItem)CmbSort.Items[1]).Content = _loc.ItemsSortTotalCount;
                ((ComboBoxItem)CmbSort.Items[2]).Content = _loc.ItemsSortQuestCount;
                ((ComboBoxItem)CmbSort.Items[3]).Content = _loc.ItemsFilterHideout;
                ((ComboBoxItem)CmbSort.Items[4]).Content = _loc.ItemsSortProgress;
            }

            // Update column headers
            UpdateColumnHeaders();

            // Update detail panel labels
            UpdateDetailPanelLabels();

            // Update loading text
            LoadingStatusText.Text = _loc.ItemsLoading;
        }

        /// <summary>
        /// Update column header texts
        /// </summary>
        private void UpdateColumnHeaders()
        {
            HeaderItemName.Text = _loc.ItemsHeaderItemName;
            HeaderQuest.Text = _loc.ItemsHeaderQuest;
            HeaderHideout.Text = _loc.ItemsHeaderHideout;
            HeaderTotal.Text = _loc.ItemsHeaderTotal;
        }

        /// <summary>
        /// Update detail panel label texts
        /// </summary>
        private void UpdateDetailPanelLabels()
        {
            TxtSelectItem.Text = _loc.ItemsSelectItem;
            BtnWiki.Content = _loc.ItemsOpenWiki;
            LblYourInventory.Text = _loc.ItemsYourInventory;
            LblProgress.Text = _loc.ItemsProgress;
            LblRequiredForQuests.Text = _loc.ItemsRequiredForQuests;
            LblRequiredForHideout.Text = _loc.ItemsRequiredForHideout;
        }

        private void OnProgressChanged(object? sender, EventArgs e)
        {
            Dispatcher.Invoke(async () =>
            {
                await LoadItemsAsync();
                ApplyFilters();
                // Load images in background
                _ = LoadImagesInBackgroundAsync();
            });
        }

        // The five profile-scoped settings events this page consumes all need the same rebuild, so
        // they are adapters over one coalesced request. They differ only in delegate signature.
        // Faction changes item counts; editions and prestige move quests in and out of Unavailable;
        // the DSP decode count moves them in and out of Locked.

        private void OnFactionChanged(object? sender, string? e) => _settingsRefresh.Request();

        private void OnEditionChanged(object? sender, bool e) => _settingsRefresh.Request();

        private void OnPrestigeLevelChanged(object? sender, int e) => _settingsRefresh.Request();

        private void OnDspDecodeCountChanged(object? sender, int e) => _settingsRefresh.Request();

        /// <summary>
        /// The rebuild a profile-scoped settings change needs. Runs on the dispatcher, once per
        /// burst, scheduled by <see cref="_settingsRefresh"/>.
        /// </summary>
        private async void RefreshForSettingsChange()
        {
            // The refresh is scheduled rather than inline, so it can land after Unloaded dropped the
            // subscriptions. Unloaded already sets _needsRefreshOnLoad, so the next Loaded rebuilds.
            if (_isUnloaded) return;

            try
            {
                await LoadItemsAsync();
                ApplyFilters();
                UpdateDetailPanel();
                // Load images in background
                _ = LoadImagesInBackgroundAsync();
            }
            catch (Exception ex)
            {
                // This method is async void AND the top of the dispatcher stack (the coalescer
                // posts it directly), so an exception escaping it goes straight to App's
                // DispatcherUnhandledException, which logs and then lets the process terminate.
                // Losing one settings-driven rebuild is not worth the app: the page keeps the rows
                // it already has, and the next burst or the next Loaded rebuilds it. Logged, never
                // swallowed silently.
                _log.Error("Failed to refresh the items page for a profile settings change", ex);
            }
        }

        // Fully synchronous today (raised CS1998 as an async method); keeps the Task
        // signature so the awaiting callers stay untouched if it grows real awaits later.
        private Task LoadItemsAsync()
        {
            // One pass for the item aggregation and the detail pane's quest sources under it, so
            // the rows and the pane describe one profile (see RenderPass).
            var pass = RenderPass.Capture(_questProgressService);
            _listPass = pass;

            // Get hideout requirements
            var hideoutItems = _hideoutProgressService.GetAllRemainingItemRequirements();

            // Get quest requirements
            var questItems = GetQuestItemRequirements(pass);

            // Merge both sources
            var mergedItems = new Dictionary<string, AggregatedItemViewModel>(StringComparer.OrdinalIgnoreCase);

            // Add hideout items
            foreach (var kvp in hideoutItems)
            {
                var hideoutItem = kvp.Value;
                var (displayName, subtitle, showSubtitle) = GetLocalizedNames(
                    hideoutItem.ItemName, hideoutItem.ItemNameKo, hideoutItem.ItemNameJa);

                // Get wiki link and category from item lookup
                string? wikiLink = null;
                string? category = null;
                if (_itemLookup != null && _itemLookup.TryGetValue(hideoutItem.ItemNormalizedName, out var itemInfo))
                {
                    wikiLink = itemInfo.WikiLink;
                    category = itemInfo.Category;
                }

                mergedItems[kvp.Key] = new AggregatedItemViewModel
                {
                    ItemId = hideoutItem.ItemId,
                    ItemNormalizedName = hideoutItem.ItemNormalizedName,
                    DisplayName = displayName,
                    SubtitleName = subtitle,
                    SubtitleVisibility = showSubtitle ? Visibility.Visible : Visibility.Collapsed,
                    Category = category,
                    ParentCategory = GetParentCategory(category),
                    QuestCount = 0,
                    QuestFIRCount = 0,
                    HideoutCount = hideoutItem.HideoutCount,
                    HideoutFIRCount = hideoutItem.HideoutFIRCount,
                    TotalCount = hideoutItem.HideoutCount,
                    TotalFIRCount = hideoutItem.HideoutFIRCount,
                    FoundInRaid = hideoutItem.FoundInRaid,
                    IconLink = hideoutItem.IconLink,
                    WikiLink = wikiLink
                };
            }

            // Add/merge quest items
            foreach (var kvp in questItems)
            {
                var questItem = kvp.Value;
                if (mergedItems.TryGetValue(kvp.Key, out var existing))
                {
                    existing.QuestCount = questItem.QuestCount;
                    existing.QuestFIRCount = questItem.QuestFIRCount;
                    existing.TotalCount = existing.HideoutCount + questItem.QuestCount;
                    existing.TotalFIRCount = existing.HideoutFIRCount + questItem.QuestFIRCount;
                    if (questItem.FoundInRaid)
                        existing.FoundInRaid = true;
                    // Copy wiki link if not already set
                    if (string.IsNullOrEmpty(existing.WikiLink))
                        existing.WikiLink = questItem.WikiLink;
                    // Copy category if not already set
                    if (string.IsNullOrEmpty(existing.Category))
                    {
                        existing.Category = questItem.Category;
                        existing.ParentCategory = GetParentCategory(questItem.Category);
                    }
                }
                else
                {
                    var (displayName, subtitle, showSubtitle) = GetLocalizedNames(
                        questItem.ItemName, questItem.ItemNameKo, questItem.ItemNameJa);

                    mergedItems[kvp.Key] = new AggregatedItemViewModel
                    {
                        ItemId = questItem.ItemId,
                        ItemNormalizedName = questItem.ItemNormalizedName,
                        DisplayName = displayName,
                        SubtitleName = subtitle,
                        SubtitleVisibility = showSubtitle ? Visibility.Visible : Visibility.Collapsed,
                        Category = questItem.Category,
                        ParentCategory = GetParentCategory(questItem.Category),
                        QuestCount = questItem.QuestCount,
                        QuestFIRCount = questItem.QuestFIRCount,
                        HideoutCount = 0,
                        HideoutFIRCount = 0,
                        TotalCount = questItem.QuestCount,
                        TotalFIRCount = questItem.QuestFIRCount,
                        FoundInRaid = questItem.FoundInRaid,
                        IconLink = questItem.IconLink,
                        WikiLink = questItem.WikiLink
                    };
                }
            }

            _allItemViewModels = mergedItems.Values.ToList();

            // Build parent category list from loaded items
            var newCategories = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var vm in _allItemViewModels)
            {
                if (!string.IsNullOrEmpty(vm.ParentCategory))
                {
                    newCategories.Add(vm.ParentCategory);
                }
            }

            // Update category dropdown if categories changed
            if (!newCategories.SetEquals(_allCategories))
            {
                _allCategories = newCategories;
                UpdateCategoryDropdown();
            }

            // Load inventory data (fast, synchronous)
            foreach (var vm in _allItemViewModels)
            {
                var inventory = _inventoryService.GetInventory(vm.ItemNormalizedName);
                vm.OwnedFirQuantity = inventory.FirQuantity;
                vm.OwnedNonFirQuantity = inventory.NonFirQuantity;
            }

            // Note: Image loading is now done separately via LoadImagesInBackgroundAsync()
            return Task.CompletedTask;
        }

        /// <summary>
        /// Update the category filter dropdown with available categories
        /// </summary>
        private void UpdateCategoryDropdown()
        {
            var selectedTag = (CmbCategory.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "All";

            CmbCategory.Items.Clear();
            CmbCategory.Items.Add(new ComboBoxItem { Content = _loc.ItemsFilterAllCategories, Tag = "All" });

            // Sort categories alphabetically by localized name
            foreach (var category in _allCategories.OrderBy(c => _loc.GetCategoryName(c)))
            {
                CmbCategory.Items.Add(new ComboBoxItem { Content = _loc.GetCategoryName(category), Tag = category });
            }

            // Restore selection or default to "All"
            var itemToSelect = CmbCategory.Items.Cast<ComboBoxItem>()
                .FirstOrDefault(item => item.Tag?.ToString() == selectedTag)
                ?? CmbCategory.Items[0];
            CmbCategory.SelectedItem = itemToSelect;
        }

        /// <summary>
        /// Load item icons with priority: visible items first, then remaining items in background.
        /// </summary>
        private async Task LoadImagesInBackgroundAsync()
        {
            if (_allItemViewModels == null || _allItemViewModels.Count == 0)
                return;

            // Phase 1: Load visible items first (immediate UX improvement)
            await LoadVisibleItemImagesAsync();

            // Phase 2: Load remaining items in background
            await LoadRemainingItemImagesAsync();
        }

        /// <summary>
        /// Load images only for currently visible items in the ListBox.
        /// </summary>
        private Task LoadVisibleItemImagesAsync()
        {
            var visibleItems = GetVisibleItems();
            if (visibleItems.Count == 0)
                return Task.CompletedTask;

            var itemsNeedingIcons = visibleItems
                .Where(vm => !string.IsNullOrEmpty(vm.ItemId) && vm.IconSource == null)
                .ToList();

            if (itemsNeedingIcons.Count == 0)
                return Task.CompletedTask;

            LoadItemImages(itemsNeedingIcons);
            return Task.CompletedTask;
        }

        /// <summary>
        /// Load images for all remaining items that haven't been loaded yet.
        /// </summary>
        private Task LoadRemainingItemImagesAsync()
        {
            if (_allItemViewModels == null)
                return Task.CompletedTask;

            var itemsNeedingIcons = _allItemViewModels
                .Where(vm => !string.IsNullOrEmpty(vm.ItemId) && vm.IconSource == null)
                .ToList();

            if (itemsNeedingIcons.Count == 0)
                return Task.CompletedTask;

            LoadItemImages(itemsNeedingIcons);
            return Task.CompletedTask;
        }

        /// <summary>
        /// Load images for a specific list of items from local files.
        /// </summary>
        private void LoadItemImages(List<AggregatedItemViewModel> items)
        {
            if (items.Count == 0)
                return;

            foreach (var vm in items)
            {
                if (_isUnloaded) return;
                if (vm.IconSource != null) continue;

                var icon = _imageCache.GetLocalItemIcon(vm.ItemId);
                if (icon != null)
                {
                    vm.IconSource = icon;
                }
            }
        }

        /// <summary>
        /// Get the list of currently visible items in the ListBox.
        /// </summary>
        private List<AggregatedItemViewModel> GetVisibleItems()
        {
            var visibleItems = new List<AggregatedItemViewModel>();

            if (LstItems.ItemsSource == null)
                return visibleItems;

            // Get the ScrollViewer from ListBox
            var scrollViewer = GetScrollViewer(LstItems);
            if (scrollViewer == null)
                return visibleItems;

            var itemsSource = LstItems.ItemsSource as IList<AggregatedItemViewModel>;
            if (itemsSource == null || itemsSource.Count == 0)
                return visibleItems;

            // Estimate visible range based on scroll position
            // Assume each item is approximately 50 pixels tall
            const double estimatedItemHeight = 50;
            var viewportHeight = scrollViewer.ViewportHeight;
            var verticalOffset = scrollViewer.VerticalOffset;

            var startIndex = Math.Max(0, (int)(verticalOffset / estimatedItemHeight) - 2);
            var visibleCount = (int)(viewportHeight / estimatedItemHeight) + 5; // Add buffer
            var endIndex = Math.Min(itemsSource.Count - 1, startIndex + visibleCount);

            for (int i = startIndex; i <= endIndex; i++)
            {
                visibleItems.Add(itemsSource[i]);
            }

            return visibleItems;
        }

        /// <summary>
        /// Get ScrollViewer from a ListBox.
        /// </summary>
        private static ScrollViewer? GetScrollViewer(DependencyObject element)
        {
            if (element is ScrollViewer sv)
                return sv;

            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(element); i++)
            {
                var child = VisualTreeHelper.GetChild(element, i);
                var result = GetScrollViewer(child);
                if (result != null)
                    return result;
            }
            return null;
        }

        // Debounce timer for scroll events
        private System.Windows.Threading.DispatcherTimer? _scrollDebounceTimer;

        /// <summary>
        /// Handle scroll events to load images for newly visible items.
        /// </summary>
        private void LstItems_ScrollChanged(object sender, ScrollChangedEventArgs e)
        {
            // Only process if there's actual scrolling (not just layout changes)
            if (e.VerticalChange == 0 && e.ViewportHeightChange == 0)
                return;

            // Debounce: wait for scrolling to settle before loading images
            _scrollDebounceTimer?.Stop();
            _scrollDebounceTimer = new System.Windows.Threading.DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(100)
            };
            _scrollDebounceTimer.Tick += (s, args) =>
            {
                _scrollDebounceTimer?.Stop();
                LoadVisibleItemImagesAsync();
            };
            _scrollDebounceTimer.Start();
        }

        /// <summary>
        /// The remaining quest item requirements, with every quest's status read from
        /// <paramref name="pass"/> rather than live, so a profile publish landing mid-walk cannot
        /// leave the rows mixing two profiles.
        /// </summary>
        private Dictionary<string, QuestItemAggregate> GetQuestItemRequirements(RenderPass pass)
        {
            var result = new Dictionary<string, QuestItemAggregate>(StringComparer.OrdinalIgnoreCase);

            foreach (var task in _questProgressService.AllTasks)
            {
                // Skip completed, failed, or unavailable quests (includes faction-restricted quests)
                var status = pass.StatusOf(task).Status;
                if (status == QuestStatus.Done || status == QuestStatus.Failed || status == QuestStatus.Unavailable)
                    continue;

                if (task.RequiredItems == null)
                    continue;

                foreach (var questItem in task.RequiredItems)
                {
                    // Direct lookup by ItemId (QuestRequiredItems.ItemId -> Items.Id)
                    TarkovItem? itemInfo = null;
                    _itemLookup?.TryGetValue(questItem.ItemNormalizedName, out itemInfo);

                    // Skip if item not found in Items table
                    if (itemInfo == null)
                        continue;

                    // Skip quest-only items (they don't need to be tracked in the Items tab)
                    if (string.Equals(itemInfo.Category, "Quest Items", StringComparison.OrdinalIgnoreCase))
                        continue;

                    var itemName = itemInfo.Name;
                    var iconLink = itemInfo.IconLink;
                    var wikiLink = itemInfo.WikiLink;

                    // For currency items, count by reference (1 per quest) instead of total amount
                    var countToAdd = IsCurrency(questItem.ItemNormalizedName) ? 1 : questItem.Amount;
                    var firCountToAdd = questItem.FoundInRaid ? countToAdd : 0;

                    if (result.TryGetValue(questItem.ItemNormalizedName, out var existing))
                    {
                        existing.QuestCount += countToAdd;
                        if (questItem.FoundInRaid)
                        {
                            existing.QuestFIRCount += countToAdd;
                            existing.FoundInRaid = true;
                        }
                    }
                    else
                    {
                        result[questItem.ItemNormalizedName] = new QuestItemAggregate
                        {
                            ItemId = itemInfo?.Id ?? questItem.ItemNormalizedName,
                            ItemName = itemName,
                            ItemNameKo = itemInfo?.NameKo,
                            ItemNameJa = itemInfo?.NameJa,
                            ItemNormalizedName = questItem.ItemNormalizedName,
                            IconLink = iconLink,
                            WikiLink = wikiLink,
                            Category = itemInfo?.Category,
                            QuestCount = countToAdd,
                            QuestFIRCount = firCountToAdd,
                            FoundInRaid = questItem.FoundInRaid
                        };
                    }
                }
            }

            return result;
        }

        private (string DisplayName, string Subtitle, bool ShowSubtitle) GetLocalizedNames(
            string name, string? nameKo, string? nameJa)
        {
            var lang = _loc.CurrentLanguage;

            if (lang == AppLanguage.EN)
            {
                return (name, string.Empty, false);
            }

            var localizedName = lang switch
            {
                AppLanguage.KO => nameKo,
                AppLanguage.JA => nameJa,
                _ => null
            };

            if (!string.IsNullOrEmpty(localizedName))
            {
                return (localizedName, name, true);
            }

            return (name, string.Empty, false);
        }

        private void ApplyFilters()
        {
            var searchText = TxtSearch.Text?.Trim().ToLowerInvariant() ?? string.Empty;
            var sourceFilter = (CmbSource.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "All";
            var categoryFilter = (CmbCategory.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "All";
            var fulfillmentFilter = (CmbFulfillment.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "All";
            var firOnly = ChkFirOnly.IsChecked == true;
            var hideFulfilled = ChkHideFulfilled.IsChecked == true;
            var sortBy = (CmbSort.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "Name";

            var filtered = _allItemViewModels.Where(vm =>
            {
                // Search filter
                if (!string.IsNullOrEmpty(searchText))
                {
                    if (!vm.DisplayName.ToLowerInvariant().Contains(searchText) &&
                        !vm.SubtitleName.ToLowerInvariant().Contains(searchText))
                        return false;
                }

                // Source filter
                if (sourceFilter == "Quest" && vm.QuestCount == 0)
                    return false;
                if (sourceFilter == "Hideout" && vm.HideoutCount == 0)
                    return false;

                // Category filter (uses parent/grouped category)
                if (categoryFilter != "All")
                {
                    if (!string.Equals(vm.ParentCategory, categoryFilter, StringComparison.OrdinalIgnoreCase))
                        return false;
                }

                // FIR filter
                if (firOnly && !vm.FoundInRaid)
                    return false;

                // Fulfillment filter
                if (fulfillmentFilter != "All")
                {
                    var status = vm.FulfillmentStatus;
                    if (fulfillmentFilter == "NotStarted" && status != ItemFulfillmentStatus.NotStarted)
                        return false;
                    if (fulfillmentFilter == "InProgress" && status != ItemFulfillmentStatus.PartiallyFulfilled)
                        return false;
                    if (fulfillmentFilter == "Fulfilled" && status != ItemFulfillmentStatus.Fulfilled)
                        return false;
                }

                // Hide fulfilled filter
                if (hideFulfilled && vm.IsFulfilled)
                    return false;

                return true;
            });

            // Apply sorting
            filtered = sortBy switch
            {
                "Total" => filtered.OrderByDescending(vm => vm.TotalCount).ThenBy(vm => vm.DisplayName),
                "Quest" => filtered.OrderByDescending(vm => vm.QuestCount).ThenBy(vm => vm.DisplayName),
                "Hideout" => filtered.OrderByDescending(vm => vm.HideoutCount).ThenBy(vm => vm.DisplayName),
                "Progress" => filtered.OrderByDescending(vm => vm.ProgressPercent).ThenBy(vm => vm.DisplayName),
                _ => filtered.OrderBy(vm => vm.DisplayName)
            };

            var filteredList = filtered.ToList();
            LstItems.ItemsSource = filteredList;

            // Update statistics
            var totalItems = filteredList.Count;
            var totalQuestCount = filteredList.Sum(i => i.QuestCount);
            var totalHideoutCount = filteredList.Sum(i => i.HideoutCount);
            var totalCount = filteredList.Sum(i => i.TotalCount);
            var fulfilledCount = filteredList.Count(i => i.IsFulfilled);
            var inProgressCount = filteredList.Count(i => i.FulfillmentStatus == ItemFulfillmentStatus.PartiallyFulfilled);

            TxtStats.Text = $"Showing {totalItems} items | " +
                           $"Quest: {totalQuestCount} | " +
                           $"Hideout: {totalHideoutCount} | " +
                           $"Fulfilled: {fulfilledCount} | " +
                           $"In Progress: {inProgressCount}";
        }

        private void CmbFulfillment_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!_isInitializing) ApplyFilters();
        }

        private void TxtSearch_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (!_isInitializing) ApplyFilters();
        }

        private void CmbSource_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!_isInitializing) ApplyFilters();
        }

        private void CmbCategory_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!_isInitializing) ApplyFilters();
        }

        private void Filter_Changed(object sender, RoutedEventArgs e)
        {
            if (!_isInitializing) ApplyFilters();
        }

        private void CmbSort_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!_isInitializing) ApplyFilters();
        }

        /// <summary>
        /// Select an item by its ID (for cross-tab navigation)
        /// </summary>
        public void SelectItem(string itemId)
        {
            // If data is not loaded yet, save for later
            if (!_isDataLoaded)
            {
                _pendingItemSelection = itemId;
                return;
            }

            SelectItemInternal(itemId);
        }

        /// <summary>
        /// Internal method to select an item (called when data is ready)
        /// </summary>
        private void SelectItemInternal(string itemId)
        {
            // Prevent SelectionChanged from interfering during navigation
            _isInitializing = true;

            try
            {
                // Reset filters to ensure the item is visible
                ResetFiltersForNavigationInternal();

                // Apply filters to update the list
                ApplyFilters();

                // Find the item view model from the filtered list by ItemId
                var filteredItems = LstItems.ItemsSource as IEnumerable<AggregatedItemViewModel>;
                var itemVm = filteredItems?.FirstOrDefault(vm =>
                    string.Equals(vm.ItemId, itemId, StringComparison.OrdinalIgnoreCase));

                if (itemVm == null) return;

                // For virtualized lists: scroll first, then select
                LstItems.ScrollIntoView(itemVm);
                LstItems.UpdateLayout();

                // Now select the item
                LstItems.SelectedItem = itemVm;
                LstItems.UpdateLayout();

                // Scroll again to ensure visibility after selection
                LstItems.ScrollIntoView(itemVm);

                // Update state and detail panel directly
                _selectedItem = itemVm;
                _selectedItemId = itemVm.ItemId;
                ShowItemDetail(itemVm);

                // Focus the list to show selection highlight
                LstItems.Focus();
            }
            finally
            {
                _isInitializing = false;
            }
        }

        /// <summary>
        /// Reset filters without changing _isInitializing (for internal use)
        /// </summary>
        private void ResetFiltersForNavigationInternal()
        {
            // Clear search text
            TxtSearch.Text = "";

            // Reset source filter to "All"
            CmbSource.SelectedIndex = 0;

            // Reset category filter to "All Categories"
            CmbCategory.SelectedIndex = 0;

            // Reset fulfillment filter to "All"
            CmbFulfillment.SelectedIndex = 0;

            // Uncheck filter checkboxes
            ChkFirOnly.IsChecked = false;
            ChkHideFulfilled.IsChecked = false;

            // Reset sort to "Name"
            CmbSort.SelectedIndex = 0;
        }

        /// <summary>
        /// Show detail panel for a specific item (used by navigation).
        /// A second writer of the pane <see cref="UpdateDetailPanel"/> already writes, to be
        /// collapsed into it: https://github.com/josephjang/TarkovHelper/issues/61
        /// </summary>
        private void ShowItemDetail(AggregatedItemViewModel itemVm)
        {
            if (itemVm == null)
            {
                TxtSelectItem.Visibility = Visibility.Visible;
                DetailPanel.Visibility = Visibility.Collapsed;
                return;
            }

            TxtSelectItem.Visibility = Visibility.Collapsed;
            DetailPanel.Visibility = Visibility.Visible;

            // Load icon if not loaded yet
            if (itemVm.IconSource == null && !string.IsNullOrEmpty(itemVm.ItemId))
            {
                var icon = _imageCache.GetLocalItemIcon(itemVm.ItemId);
                if (icon != null)
                {
                    itemVm.IconSource = icon;
                }
            }

            // Populate header
            TxtDetailName.Text = itemVm.DisplayName;
            TxtDetailSubtitle.Text = itemVm.SubtitleName;
            TxtDetailSubtitle.Visibility = itemVm.SubtitleVisibility;
            ImgDetailIcon.Source = itemVm.IconSource;

            // Populate summary counts
            TxtDetailQuestCount.Text = itemVm.QuestDisplay;
            TxtDetailHideoutCount.Text = itemVm.HideoutDisplay;
            TxtDetailTotalCount.Text = itemVm.TotalDisplay;

            // Enable/disable wiki button
            BtnWiki.IsEnabled = !string.IsNullOrEmpty(itemVm.WikiLink);

            // Update inventory display
            TxtDetailOwnedFir.Text = itemVm.OwnedFirQuantity.ToString();
            TxtDetailOwnedNonFir.Text = itemVm.OwnedNonFirQuantity.ToString();

            // Update fulfillment status display. The label and the brush are two switches over
            // one status, here and in the other pane writer; the Collector page reads both from
            // a single FulfillmentDisplay(status): https://github.com/josephjang/TarkovHelper/issues/61
            var status = itemVm.FulfillmentStatus;
            var statusText = status switch
            {
                ItemFulfillmentStatus.Fulfilled => "Fulfilled",
                ItemFulfillmentStatus.PartiallyFulfilled => "In Progress",
                _ => "Not Started"
            };

            TxtDetailFulfillmentStatus.Text = statusText;
            TxtDetailFulfillmentStatus.Foreground = status switch
            {
                ItemFulfillmentStatus.Fulfilled => (Brush)FindResource("SuccessBrush"),
                ItemFulfillmentStatus.PartiallyFulfilled => (Brush)FindResource("WarningBrush"),
                _ => (Brush)FindResource("TextSecondaryBrush")
            };

            // Update progress bar
            DetailProgressBar.Value = itemVm.ProgressPercent;

            // Populate quest sources
            var questSources = GetQuestSources(itemVm.ItemNormalizedName);
            QuestRequirementsList.ItemsSource = questSources;
            QuestSection.Visibility = questSources.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

            // Populate hideout sources
            var hideoutSources = GetHideoutSources(itemVm.ItemNormalizedName);
            HideoutRequirementsList.ItemsSource = hideoutSources;
            HideoutSection.Visibility = hideoutSources.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        /// <summary>
        /// Reset filters for navigation to ensure target item is visible
        /// </summary>
        private void ResetFiltersForNavigation()
        {
            _isInitializing = true;

            // Clear search text
            TxtSearch.Text = "";

            // Reset source filter to "All"
            CmbSource.SelectedIndex = 0; // "All"

            // Reset category filter to "All Categories"
            CmbCategory.SelectedIndex = 0;

            // Reset fulfillment filter to "All"
            CmbFulfillment.SelectedIndex = 0; // "All Status"

            // Uncheck filter checkboxes
            ChkFirOnly.IsChecked = false;
            ChkHideFulfilled.IsChecked = false;

            // Reset sort to "Name"
            CmbSort.SelectedIndex = 0;

            _isInitializing = false;
        }

        private AggregatedItemViewModel? _selectedItem;
        private string? _selectedItemId;

        private void LstItems_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isInitializing) return;

            _selectedItem = LstItems.SelectedItem as AggregatedItemViewModel;
            _selectedItemId = _selectedItem?.ItemId;
            UpdateDetailPanel();
        }

        /// <summary>
        /// Writes the detail pane for the current selection. <see cref="ShowItemDetail"/> is a
        /// second writer of the same pane; the Collector page keeps only this one:
        /// https://github.com/josephjang/TarkovHelper/issues/61
        /// </summary>
        private void UpdateDetailPanel()
        {
            // If there was a previously selected item, try to find it again after language change
            if (_selectedItem == null && !string.IsNullOrEmpty(_selectedItemId))
            {
                _selectedItem = _allItemViewModels.FirstOrDefault(vm =>
                    string.Equals(vm.ItemId, _selectedItemId, StringComparison.OrdinalIgnoreCase));
            }

            if (_selectedItem == null)
            {
                TxtSelectItem.Visibility = Visibility.Visible;
                DetailPanel.Visibility = Visibility.Collapsed;
                return;
            }

            TxtSelectItem.Visibility = Visibility.Collapsed;
            DetailPanel.Visibility = Visibility.Visible;

            // Load icon if not loaded yet
            if (_selectedItem.IconSource == null && !string.IsNullOrEmpty(_selectedItem.ItemId))
            {
                var icon = _imageCache.GetLocalItemIcon(_selectedItem.ItemId);
                if (icon != null)
                {
                    _selectedItem.IconSource = icon;
                }
            }

            // Populate header
            TxtDetailName.Text = _selectedItem.DisplayName;
            TxtDetailSubtitle.Text = _selectedItem.SubtitleName;
            TxtDetailSubtitle.Visibility = _selectedItem.SubtitleVisibility;
            ImgDetailIcon.Source = _selectedItem.IconSource;

            // Populate summary counts
            TxtDetailQuestCount.Text = _selectedItem.QuestDisplay;
            TxtDetailHideoutCount.Text = _selectedItem.HideoutDisplay;
            TxtDetailTotalCount.Text = _selectedItem.TotalDisplay;

            // Enable/disable wiki button
            BtnWiki.IsEnabled = !string.IsNullOrEmpty(_selectedItem.WikiLink);

            // Update inventory display
            UpdateDetailInventoryDisplay();

            // Populate quest sources
            var questSources = GetQuestSources(_selectedItem.ItemNormalizedName);
            QuestRequirementsList.ItemsSource = questSources;
            QuestSection.Visibility = questSources.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

            // Populate hideout sources
            var hideoutSources = GetHideoutSources(_selectedItem.ItemNormalizedName);
            HideoutRequirementsList.ItemsSource = hideoutSources;
            HideoutSection.Visibility = hideoutSources.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        /// <summary>
        /// The quests that ask for <paramref name="itemNormalizedName"/>, within the pass the
        /// listed items were aggregated under, so the detail pane names exactly the quests the
        /// list counted. Empty before the first load.
        /// </summary>
        private List<QuestItemSourceViewModel> GetQuestSources(string itemNormalizedName)
        {
            var sources = new List<QuestItemSourceViewModel>();
            if (_listPass is not { } pass) return sources;

            foreach (var task in _questProgressService.AllTasks)
            {
                // Skip completed, failed, or unavailable quests (includes faction-restricted quests)
                var status = pass.StatusOf(task).Status;
                if (status == QuestStatus.Done || status == QuestStatus.Failed || status == QuestStatus.Unavailable)
                    continue;

                if (task.RequiredItems == null)
                    continue;

                foreach (var questItem in task.RequiredItems)
                {
                    if (string.Equals(questItem.ItemNormalizedName, itemNormalizedName, StringComparison.OrdinalIgnoreCase))
                    {
                        var questName = GetLocalizedQuestName(task);
                        var traderName = GetLocalizedTraderName(task);
                        sources.Add(new QuestItemSourceViewModel
                        {
                            QuestName = questName,
                            TraderName = traderName,
                            Amount = questItem.Amount,
                            FoundInRaid = questItem.FoundInRaid,
                            Task = task,
                            QuestNormalizedName = task.NormalizedName ?? string.Empty, // For navigation
                            DogtagMinLevel = questItem.DogtagMinLevel
                        });
                    }
                }
            }

            return sources;
        }

        /// <summary>
        /// Handle click on quest name to navigate to Quests tab
        /// </summary>
        private void QuestName_Click(object sender, MouseButtonEventArgs e)
        {
            if (sender is FrameworkElement element && element.DataContext is QuestItemSourceViewModel vm)
            {
                if (string.IsNullOrEmpty(vm.QuestNormalizedName)) return;

                var mainWindow = Window.GetWindow(this) as MainWindow;
                mainWindow?.NavigateToQuest(vm.QuestNormalizedName);
            }
        }

        /// <summary>
        /// Handle click on hideout module name to navigate to Hideout tab
        /// </summary>
        private void HideoutModuleName_Click(object sender, MouseButtonEventArgs e)
        {
            if (sender is FrameworkElement element && element.DataContext is HideoutItemSourceViewModel vm)
            {
                if (string.IsNullOrEmpty(vm.StationId)) return;

                var mainWindow = Window.GetWindow(this) as MainWindow;
                mainWindow?.NavigateToHideout(vm.StationId);
            }
        }

        private List<HideoutItemSourceViewModel> GetHideoutSources(string itemNormalizedName)
        {
            var sources = new List<HideoutItemSourceViewModel>();

            foreach (var module in _hideoutProgressService.AllModules)
            {
                var currentLevel = _hideoutProgressService.GetCurrentLevel(module);

                foreach (var level in module.Levels.Where(l => l.Level > currentLevel))
                {
                    foreach (var itemReq in level.ItemRequirements)
                    {
                        if (string.Equals(itemReq.ItemNormalizedName, itemNormalizedName, StringComparison.OrdinalIgnoreCase))
                        {
                            var moduleName = GetLocalizedModuleName(module);
                            sources.Add(new HideoutItemSourceViewModel
                            {
                                ModuleName = moduleName,
                                Level = level.Level,
                                Amount = itemReq.Count,
                                FoundInRaid = itemReq.FoundInRaid,
                                StationId = module.Id
                            });
                        }
                    }
                }
            }

            return sources.OrderBy(s => s.ModuleName).ThenBy(s => s.Level).ToList();
        }

        private string GetLocalizedQuestName(TarkovTask task)
            => _loc.GetQuestName(task);

        private string GetLocalizedModuleName(HideoutModule module)
        {
            var lang = _loc.CurrentLanguage;
            return lang switch
            {
                AppLanguage.KO => module.NameKo ?? module.Name,
                AppLanguage.JA => module.NameJa ?? module.Name,
                _ => module.Name
            };
        }

        private string GetLocalizedTraderName(TarkovTask task)
        {
            // TarkovTask doesn't have localized trader names, so return the English name
            return task.Trader;
        }

        private void BtnWiki_Click(object sender, RoutedEventArgs e)
        {
            if (_selectedItem == null || string.IsNullOrEmpty(_selectedItem.WikiLink))
                return;

            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = _selectedItem.WikiLink,
                    UseShellExecute = true
                });
            }
            catch
            {
                // Ignore errors opening browser
            }
        }

        private void BtnQuestWiki_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is QuestItemSourceViewModel vm && vm.Task != null)
            {
                var wikiPageName = NormalizedNameGenerator.GetWikiPageName(vm.Task.Name);
                var wikiUrl = $"https://escapefromtarkov.fandom.com/wiki/{Uri.EscapeDataString(wikiPageName.Replace(" ", "_"))}";

                try
                {
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = wikiUrl,
                        UseShellExecute = true
                    });
                }
                catch
                {
                    // Ignore errors opening browser
                }
            }
        }

        #region Inventory Quantity Controls

        // One control per kind per delta, each an expression-bodied one-liner naming the half it
        // edits, so the kind is data at the boundary (see FirKind) and never a flag a caller can
        // get wrong. Everything below them is written once instead of once per kind.
        private void BtnFirMinus5_Click(object sender, RoutedEventArgs e) =>
            AdjustRowQuantity(sender, FirKind.Fir, -5);

        private void BtnFirMinus1_Click(object sender, RoutedEventArgs e) =>
            AdjustRowQuantity(sender, FirKind.Fir, -1);

        private void BtnFirPlus1_Click(object sender, RoutedEventArgs e) =>
            AdjustRowQuantity(sender, FirKind.Fir, 1);

        private void BtnFirPlus5_Click(object sender, RoutedEventArgs e) =>
            AdjustRowQuantity(sender, FirKind.Fir, 5);

        private void BtnNonFirMinus5_Click(object sender, RoutedEventArgs e) =>
            AdjustRowQuantity(sender, FirKind.NonFir, -5);

        private void BtnNonFirMinus1_Click(object sender, RoutedEventArgs e) =>
            AdjustRowQuantity(sender, FirKind.NonFir, -1);

        private void BtnNonFirPlus1_Click(object sender, RoutedEventArgs e) =>
            AdjustRowQuantity(sender, FirKind.NonFir, 1);

        private void BtnNonFirPlus5_Click(object sender, RoutedEventArgs e) =>
            AdjustRowQuantity(sender, FirKind.NonFir, 5);

        /// <summary>
        /// Nudges one half of the quantity on the row whose spinner was clicked, then reads the
        /// service back instead of computing the new number here: the service clamps at zero, so
        /// it is the only one that knows what was actually stored.
        /// </summary>
        private void AdjustRowQuantity(object sender, FirKind kind, int delta)
        {
            if (sender is Button btn && btn.DataContext is AggregatedItemViewModel vm)
            {
                _inventoryService.AdjustQuantity(vm.ItemNormalizedName, kind, delta);
                vm.SetOwned(kind, _inventoryService.GetQuantity(vm.ItemNormalizedName, kind));
            }
        }

        // Detail panel inventory adjustments (uses selected item)
        private void BtnDetailFirMinus5_Click(object sender, RoutedEventArgs e) =>
            AdjustDetailQuantity(FirKind.Fir, -5);

        private void BtnDetailFirMinus1_Click(object sender, RoutedEventArgs e) =>
            AdjustDetailQuantity(FirKind.Fir, -1);

        private void BtnDetailFirPlus1_Click(object sender, RoutedEventArgs e) =>
            AdjustDetailQuantity(FirKind.Fir, 1);

        private void BtnDetailFirPlus5_Click(object sender, RoutedEventArgs e) =>
            AdjustDetailQuantity(FirKind.Fir, 5);

        private void BtnDetailNonFirMinus5_Click(object sender, RoutedEventArgs e) =>
            AdjustDetailQuantity(FirKind.NonFir, -5);

        private void BtnDetailNonFirMinus1_Click(object sender, RoutedEventArgs e) =>
            AdjustDetailQuantity(FirKind.NonFir, -1);

        private void BtnDetailNonFirPlus1_Click(object sender, RoutedEventArgs e) =>
            AdjustDetailQuantity(FirKind.NonFir, 1);

        private void BtnDetailNonFirPlus5_Click(object sender, RoutedEventArgs e) =>
            AdjustDetailQuantity(FirKind.NonFir, 5);

        /// <summary>The same nudge from the detail pane, which edits the selected row.</summary>
        private void AdjustDetailQuantity(FirKind kind, int delta)
        {
            if (_selectedItem == null) return;
            _inventoryService.AdjustQuantity(_selectedItem.ItemNormalizedName, kind, delta);
            _selectedItem.SetOwned(kind, _inventoryService.GetQuantity(_selectedItem.ItemNormalizedName, kind));
            UpdateDetailInventoryDisplay();
        }

        private void UpdateDetailInventoryDisplay()
        {
            if (_selectedItem == null) return;

            TxtDetailOwnedFir.Text = _selectedItem.OwnedFirQuantity.ToString();
            TxtDetailOwnedNonFir.Text = _selectedItem.OwnedNonFirQuantity.ToString();

            // Update fulfillment status display. The label and the brush are two switches over
            // one status, here and in the other pane writer; the Collector page reads both from
            // a single FulfillmentDisplay(status): https://github.com/josephjang/TarkovHelper/issues/61
            var status = _selectedItem.FulfillmentStatus;
            var statusText = status switch
            {
                ItemFulfillmentStatus.Fulfilled => "Fulfilled",
                ItemFulfillmentStatus.PartiallyFulfilled => "In Progress",
                _ => "Not Started"
            };

            TxtDetailFulfillmentStatus.Text = statusText;
            TxtDetailFulfillmentStatus.Foreground = status switch
            {
                ItemFulfillmentStatus.Fulfilled => (Brush)FindResource("SuccessBrush"),
                ItemFulfillmentStatus.PartiallyFulfilled => (Brush)FindResource("WarningBrush"),
                _ => (Brush)FindResource("TextSecondaryBrush")
            };

            // Update progress bar
            DetailProgressBar.Value = _selectedItem.ProgressPercent;
        }

        /// <summary>
        /// Only allow numeric input for quantity fields
        /// </summary>
        private void TxtDetailOwned_PreviewTextInput(object sender, TextCompositionEventArgs e)
        {
            e.Handled = !int.TryParse(e.Text, out _);
        }

        /// <summary>
        /// Apply the edited quantity when a quantity box loses focus. Both boxes raise this one
        /// handler, as they already shared TxtDetailOwned_PreviewTextInput: which half is being
        /// edited follows from which box raised the event.
        /// </summary>
        private void TxtDetailOwned_LostFocus(object sender, RoutedEventArgs e)
        {
            ApplyQuantityFromSender(sender);
        }

        /// <summary>
        /// Apply the edited quantity when Enter is pressed in either quantity box.
        /// </summary>
        private void TxtDetailOwned_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                ApplyQuantityFromSender(sender);
                Keyboard.ClearFocus();
            }
        }

        /// <summary>
        /// Applies the edit from whichever of the two quantity boxes raised the event. A sender
        /// that is neither is not one of ours and is left alone.
        /// </summary>
        private void ApplyQuantityFromSender(object sender)
        {
            if (ReferenceEquals(sender, TxtDetailOwnedFir))
            {
                ApplyQuantityFromTextBox(TxtDetailOwnedFir, FirKind.Fir);
            }
            else if (ReferenceEquals(sender, TxtDetailOwnedNonFir))
            {
                ApplyQuantityFromTextBox(TxtDetailOwnedNonFir, FirKind.NonFir);
            }
        }

        /// <summary>
        /// Reads one half of the quantity out of its box and stores it, clamped at zero. Text
        /// that is not a number is not an edit: the box is put back to the quantity the row
        /// actually holds rather than the store being written with a guess.
        /// </summary>
        private void ApplyQuantityFromTextBox(TextBox box, FirKind kind)
        {
            if (_selectedItem == null) return;

            if (int.TryParse(box.Text, out var quantity))
            {
                quantity = Math.Max(0, quantity);
                _inventoryService.SetQuantity(_selectedItem.ItemNormalizedName, kind, quantity);
                _selectedItem.SetOwned(kind, quantity);
                UpdateDetailInventoryDisplay();
            }
            else
            {
                box.Text = _selectedItem.Owned(kind).ToString();
            }
        }

        #endregion
    }
}
