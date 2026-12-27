using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Microsoft.Win32;
using SharpVectors.Converters;
using SharpVectors.Renderers.Wpf;
using TarkovHelper.Models;
using TarkovHelper.Models.Map;
using TarkovHelper.Services;
using TarkovHelper.Services.Logging;
using TarkovHelper.Services.Map;
using TarkovHelper.Services.Settings;
using TarkovHelper.Pages.Map.Components;
using SvgStylePreprocessor = TarkovHelper.Services.Map.SvgStylePreprocessor;

namespace TarkovHelper.Pages.Map;

/// <summary>
/// 맵 위치 추적 페이지.
/// 스크린샷 폴더를 감시하고 플레이어 위치를 맵 위에 표시합니다.
/// </summary>
public partial class MapPage : UserControl
{
    private static readonly ILogger _log = Log.For<MapPage>();
    private readonly MapTrackerService? _trackerService;
    private readonly QuestObjectiveService _objectiveService = QuestObjectiveService.Instance;
    private readonly QuestProgressService _progressService = QuestProgressService.Instance;
    private readonly LocalizationService _loc = LocalizationService.Instance;
    private readonly OverlayMiniMapService _overlayService = OverlayMiniMapService.Instance;
    private string? _currentMapKey;
    private double _zoomLevel = 1.0;
    // 줌 한계의 단일 출처는 MapViewStatePersistence — 저장 뷰 검증/단위 테스트와 어긋나지 않게 한다
    private const double MinZoom = MapViewStatePersistence.MinZoom;
    private const double MaxZoom = MapViewStatePersistence.MaxZoom;

    // 드래그 관련 필드
    private bool _isDragging;
    private Point _dragStartPoint;
    private double _dragStartTranslateX;
    private double _dragStartTranslateY;

    // 줌 레벨 프리셋
    private static readonly double[] ZoomPresets = { 0.25, 0.5, 0.75, 1.0, 1.25, 1.5, 2.0, 3.0, 4.0 };

    // 퀘스트 마커 관련 필드
    private List<TaskObjectiveWithLocation> _currentMapObjectives = new();
    private bool _showQuestMarkers = true;
    private QuestMarkerStyle _questMarkerStyle = QuestMarkerStyle.DefaultWithName;
    private double _questNameTextSize = 12.0;
    private TaskObjectiveWithLocation? _selectedObjective;

    // 탈출구 마커 관련 필드
    private readonly ExtractService _extractService = ExtractService.Instance;
    private bool _showExtractMarkers = true;
    private bool _showPmcExtracts = true;
    private bool _showScavExtracts = true;
    private bool _showTransitExtracts = true;
    private double _extractNameTextSize = 10.0;
    private bool _hideCompletedObjectives = true;

    // Map Markers 오버레이 관련 필드
    private bool _showPmcSpawnsMarker = true;
    private bool _showSniperScavsMarker = true;
    private bool _showRoguesMarker = true;
    private bool _showCultistsMarker = true;
    private bool _showLeversMarkerOverlay = true;
    private bool _showBossesMarker = true;
    private bool _isMapMarkersPanelCollapsed;

    // EFT 레이드 이벤트 서비스 (자동 맵 전환 및 레이드 감지용)
    private readonly EftRaidEventService _raidEventService = EftRaidEventService.Instance;

    // 맵별 줌 레벨 캐시 (DB 접근 최소화)
    private readonly Dictionary<string, double> _mapZoomLevelCache = new(StringComparer.OrdinalIgnoreCase);

    // 퀘스트 드로어 필터링 옵션
    private string _drawerStatusFilter = "All";
    private string _drawerTypeFilter = "All";
    private bool _drawerCurrentMapOnly = true;  // XAML 기본값과 일치
    private bool _drawerGroupByQuest = true;    // XAML 기본값과 일치

    // The drawer's section chips and hint (their DataContext)
    private readonly MapSectionFilter _sectionFilter = new();

    /// <summary>
    /// Refreshes the quests on the page once for a burst of events. One profile change raises
    /// many setting events, and a data update reloads the quests and the map data separately.
    /// Built in the constructor, because <see cref="RefreshCoalescer.OnDispatcher"/> needs the
    /// page's dispatcher.
    /// </summary>
    private readonly RefreshCoalescer _mapQuestsRefresh;

    // 보정 모드 관련 필드
    private readonly MapCalibrationService _calibrationService = MapCalibrationService.Instance;
#pragma warning disable CS0649 // 보정 모드 기능 미구현 - 추후 구현 예정
    private bool _isCalibrationMode;
#pragma warning restore CS0649
    private FrameworkElement? _draggingExtractMarker;
    private Point _extractDragStartPoint;
    private double _extractMarkerOriginalLeft;
    private double _extractMarkerOriginalTop;
    private MapExtract? _draggingExtract;

    // 층 전환 관련 필드
    private string? _currentFloorId;

    // 뷰 상태 유지 관련 필드 (feature-persist-map-view-state PRD)
    // 이 페이지 인스턴스는 MainWindow가 캐시하므로 1회성 초기화는 한 번만 실행하고,
    // 탭 재진입 시에는 이벤트 재구독 등 최소한의 재장전만 한다.
    // _isInitialized는 재진입 래치(Loaded 재발화 가드), _initCompleted는 "초기화가 끝까지
    // 성공했다"는 표식 — 실패 시 래치를 풀어 재시도하고, 완료 전에는 뷰 상태를 저장하지 않는다.
    private bool _isInitialized;
    private bool _initCompleted;
    private MapViewStatePersistence.MapView? _pendingViewRestore;

    // 탭 이탈 중 도착한 DB 갱신(DataRefreshed)을 재진입 캐치업으로 미루는 표식 —
    // 숨겨진 페이지에 무거운 재로드/레이아웃을 태우지 않기 위함
    private bool _pendingDataRefresh;

    // 페이지가 마지막으로 반영한 레이드의 식별자 — 재진입 시 "같은 진행 중 레이드"(Trail
    // 보존)와 "같은 맵의 새 레이드"(Trail 초기화 + 진영 필터 재적용)를 구분한다
    private string? _lastAppliedRaidId;

    // 리팩터링된 컴포넌트들
    private MapQuestMarkerManager? _questMarkerManager;
    private MapExtractMarkerManager? _extractMarkerManager;
    private MapCalibrationController? _calibrationController;
    private MapMarkersManager? _mapMarkersManager;

    public MapPage()
    {
        _mapQuestsRefresh = RefreshCoalescer.OnDispatcher(this, RefreshMapQuestsIfLoaded);

        try
        {
            InitializeComponent();
            SectionFilterPanel.DataContext = _sectionFilter;
            SectionHintPanel.DataContext = _sectionFilter;

            _trackerService = MapTrackerService.Instance;

            // 이벤트 연결
            _trackerService.PositionUpdated += OnPositionUpdated;
            _trackerService.ErrorOccurred += OnErrorOccurred;
            _trackerService.StatusMessage += OnStatusMessage;
            _trackerService.WatchingStateChanged += OnWatchingStateChanged;
            _loc.LanguageChanged += OnLanguageChanged;
            MapMarkerDbService.Instance.DataRefreshed += OnDatabaseRefreshed;
            QuestObjectiveDbService.Instance.DataRefreshed += OnDatabaseRefreshed;
            // The sections come from the quests, which reload on their own and in no fixed order
            // with the objectives. The coalescer runs after MainWindow has republished the tasks.
            QuestDbService.Instance.DataRefreshed += OnQuestDataRefreshed;

            Loaded += MapTrackerPage_Loaded;
            Unloaded += MapTrackerPage_Unloaded;

            // 줌 콤보박스 초기화
            InitializeZoomComboBox();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"MapTrackerPage initialization error: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void InitializeZoomComboBox()
    {
        CmbZoomLevel.Items.Clear();
        foreach (var preset in ZoomPresets)
        {
            CmbZoomLevel.Items.Add($"{preset * 100:F0}%");
        }
        CmbZoomLevel.Text = "100%";
    }

    /// <summary>
    /// 리팩터링된 컴포넌트들을 초기화합니다.
    /// </summary>
    private void InitializeComponents()
    {
        if (_trackerService == null) return;

        // MapQuestMarkerManager 초기화
        _questMarkerManager = new MapQuestMarkerManager(
            QuestMarkersContainer,
            _trackerService,
            _objectiveService,
            _progressService,
            _loc);
        _questMarkerManager.ObjectiveSelected += OnObjectiveSelectedFromManager;
        _questMarkerManager.FloorChangeRequested += OnFloorChangeRequestedFromManager;
        _questMarkerManager.StatusUpdated += msg => Dispatcher.Invoke(() => TxtStatus.Text = msg);

        // MapExtractMarkerManager 초기화
        _extractMarkerManager = new MapExtractMarkerManager(
            ExtractMarkersContainer,
            _trackerService,
            _extractService,
            _loc);
        _extractMarkerManager.CalibrationMarkerSetup += OnCalibrationMarkerSetup;

        // MapCalibrationController 초기화
        _calibrationController = new MapCalibrationController(
            ExtractMarkersContainer,
            _trackerService,
            _calibrationService);
        _calibrationController.StatusUpdated += msg => Dispatcher.Invoke(() => TxtStatus.Text = msg);
        _calibrationController.CalibrationCompleted += OnCalibrationCompleted;

        // MapMarkersManager 초기화
        _mapMarkersManager = new MapMarkersManager(
            MapMarkersContainer,
            _trackerService,
            MapMarkerDbService.Instance,
            _loc);
    }

    private void OnObjectiveSelectedFromManager(object? sender, TaskObjectiveWithLocation objective)
    {
        _selectedObjective = objective;
        ShowQuestDrawer(objective);
    }

    private void OnFloorChangeRequestedFromManager(object? sender, TaskObjectiveWithLocation objective)
    {
        SelectFloorForObjective(objective);
    }

    private void OnCalibrationMarkerSetup(FrameworkElement marker, MapExtract extract)
    {
        _calibrationController?.SetupMarkerForCalibration(marker, extract);
    }

    private void OnCalibrationCompleted(object? sender, EventArgs e)
    {
        RefreshExtractMarkers();
    }

    private async void MapTrackerPage_Loaded(object sender, RoutedEventArgs e)
    {
        try
        {
            RewireForTabEntry();

            // 1회성 초기화: 페이지 인스턴스가 캐시되므로 탭 재진입 시에는 건너뛴다.
            // 덕분에 맵/줌/팬/층/궤적/드로어 상태가 탭 전환에서 그대로 살아남는다.
            if (!_isInitialized)
            {
                // await 중 탭을 떠났다 돌아와 Loaded가 다시 발화해도 재진입하지 않도록 먼저 세운다
                _isInitialized = true;
                await InitializeOnceAsync();
            }
            else
            {
                await CatchUpAfterTabAwayAsync();
            }

            // await 중에 탭을 떠난 경우: 이 호출의 잔여 작업(추적 시작/레이드 반영)은
            // 다음 재진입 Loaded가 맡는다 — 비활성 탭에서 추적을 켜는 중복 실행 방지
            if (!IsLoaded) return;

            // 자동 Tracking 시작 (Map 탭 활성화 시)
            StartAutoTracking();

            // 페이지가 언로드된 동안 시작된 레이드 반영
            ReconcileActiveRaid();
        }
        catch (Exception ex)
        {
            // 1회성 초기화 도중 실패했다면 래치를 풀어 다음 탭 진입에서 재시도한다 —
            // 래치가 걸린 채 남으면 이 세션 내내 반쯤 초기화된 페이지로 굳는다
            _isInitialized = _initCompleted;
            MessageBox.Show($"MapTrackerPage load error: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    /// <summary>
    /// 탭 진입마다: Unloaded에서 해제한 이벤트/훅 재구독 및 상태 갱신.
    /// 구독 전에 해제(-= 후 +=)하므로, Unloaded 없이 Loaded가 두 번 발화하는 WPF
    /// 코너 케이스에서도 핸들러가 중복 등록되지 않는다.
    /// </summary>
    private void RewireForTabEntry()
    {
        _progressService.ProgressChanged -= OnQuestProgressChanged;
        _progressService.ProgressChanged += OnQuestProgressChanged;
        _progressService.ObjectiveProgressChanged -= OnObjectiveProgressChanged;
        _progressService.ObjectiveProgressChanged += OnObjectiveProgressChanged;
        UnsubscribeProfileSettings();
        SubscribeProfileSettings();

        // Global Keyboard Hook 시작 (NumPad 키로 층 변경)
        GlobalKeyboardHookService.Instance.FloorKeyPressed -= OnFloorKeyPressed;
        GlobalKeyboardHookService.Instance.FloorKeyPressed += OnFloorKeyPressed;
        GlobalKeyboardHookService.Instance.IsEnabled = true;

        // 레이드 이벤트 모니터링 시작 (자동 맵 전환 및 레이드 감지용)
        StartRaidEventMonitoring();

        UpdateUI();
    }

    /// <summary>
    /// 최초 탭 진입 시 1회 실행되는 초기화: 컴포넌트/설정/맵 콤보 구성, 저장된 뷰 상태
    /// 복원(feature-persist-map-view-state PRD), 데이터 로드, 드로어/오버레이 준비.
    /// 끝까지 성공해야 _initCompleted가 세워진다 — 뷰 상태 저장(PersistViewState)의
    /// 가드이자, 실패 시 Loaded의 catch가 래치를 풀어 재시도하게 하는 기준.
    /// </summary>
    private async Task InitializeOnceAsync()
    {
        // 최초 로드 시 Trail 초기화
        _trackerService?.ClearTrail();
        TrailPath.Points.Clear();

        LoadSettings();

        // 리팩터링된 컴포넌트 초기화
        InitializeComponents();

        // 초기 맵 결정: 진행 중 레이드 > 저장된 마지막 맵 > 첫 번째 맵
        var settingsService = SettingsService.Instance;
        var choice = MapViewStatePersistence.DecideInitialMap(
            settingsService.MapLastSelectedMap,
            _trackerService?.GetAllMapKeys() ?? Array.Empty<string>(),
            MapViewStatePersistence.GetActiveRaidMapKey(_raidEventService.CurrentRaid));

        if (choice?.Source == MapViewStatePersistence.MapChoiceSource.Saved)
        {
            // 저장된 줌/팬은 맵 선택 직후 CmbMapSelect_SelectionChanged에서 적용된다
            _pendingViewRestore = MapViewStatePersistence.NormalizeSavedView(
                settingsService.MapLastZoomLevel,
                settingsService.MapLastTranslateX,
                settingsService.MapLastTranslateY,
                MinZoom, MaxZoom);
        }

        PopulateMapComboBox(choice?.MapKey);

        if (choice?.Source == MapViewStatePersistence.MapChoiceSource.ActiveRaid)
        {
            // 레이드로 결정된 맵: 진영별 탈출구 필터 + 맵별 저장 줌 적용 + 중앙 정렬 —
            // 라이브 RaidStarted 경로(ApplyRaidMapView)와 같은 상태로 맞춘다. 필터를
            // 빼면 콜드 런칭 시 이전 세션의 PMC/SCAV 체크 상태가 그대로 남는다.
            var raid = _raidEventService.CurrentRaid;
            ApplyRaidTypeExtracts(raid?.RaidType ?? RaidType.Unknown);
            SetZoom(LoadMapZoomLevel(choice.MapKey));
            CenterMapInView();
            _lastAppliedRaidId = MapViewStatePersistence.GetRaidIdentity(raid);
        }

        // 퀘스트 목표 데이터 로드
        await LoadQuestObjectivesAsync();

        // OpenQuestDrawer below reads the objectives that the markers collect
        RefreshQuestMarkers();

        // 탈출구 데이터 로드
        await LoadExtractsAsync();

        // Map Markers 데이터 로드
        await LoadMapMarkersAsync();

        // 층 감지 데이터 로드 (자동 층 전환용)
        await FloorDetectionService.Instance.LoadFloorRangesAsync();

        // Drawer 기본 열기 및 내용 새로고침
        OpenQuestDrawer();

        // 오버레이 미니맵 서비스 초기화
        await InitializeOverlayServiceAsync();

        _initCompleted = true;
    }

    /// <summary>
    /// 탭 재진입 시 캐치업: 이탈 중 도착해 미뤄둔 DB 갱신을 반영하고, 이탈 중 이벤트
    /// 미구독(Unloaded가 진행 이벤트를 해제한다)으로 놓친 퀘스트 진행 변경을
    /// 마커/드로어 재구축으로 보정한다 — 재구축은 라이브 진행 상태에서 다시 읽으므로
    /// 놓친 이벤트 수와 무관하게 항상 최신으로 수렴한다.
    /// The list can have changed while the user was away, so it scrolls to the selected objective.
    /// </summary>
    private async Task CatchUpAfterTabAwayAsync()
    {
        // 1회성 초기화가 아직 진행 중(탭 바운스)이라면 그쪽 continuation이 로드를 마친다
        if (!_initCompleted) return;

        if (_pendingDataRefresh)
        {
            _pendingDataRefresh = false;
            await ReloadMarkerDataAsync();
        }
        else
        {
            RefreshMapQuests();
        }

        // The reload has only booked its refresh, so a scroll here would act on the old list
        ScrollDrawerAfterBookedRefresh();
    }

    private void MapTrackerPage_Unloaded(object sender, RoutedEventArgs e)
    {
        // 현재 맵 뷰 상태 저장
        PersistViewState();

        // 이벤트 구독 해제 (DataRefreshed는 생성자 구독을 페이지 수명 내내 유지한다 —
        // 여기서 해제하면 재진입 시 재구독 없이 DB 갱신이 마커에 반영되지 않는다)
        _progressService.ProgressChanged -= OnQuestProgressChanged;
        _progressService.ObjectiveProgressChanged -= OnObjectiveProgressChanged;
        UnsubscribeProfileSettings();

        // Global Keyboard Hook 중지
        GlobalKeyboardHookService.Instance.FloorKeyPressed -= OnFloorKeyPressed;
        GlobalKeyboardHookService.Instance.IsEnabled = false;

        // 오버레이 숨기기 (Map 탭 이탈 시)
        _overlayService.HideOverlay();

        // 자동 Tracking 중지 (다른 탭으로 이동 시)
        StopAutoTracking();

        // 레이드 이벤트 모니터링 중지
        StopRaidEventMonitoring();
    }

    /// <summary>
    /// 현재 맵 뷰 상태(맵/줌/팬)를 SettingsService(DB)에 저장합니다.
    /// Unloaded와 MainWindow 종료 시 호출됩니다 — WPF는 앱 종료 시 Unloaded를
    /// 보장하지 않으므로 종료 훅이 백스톱 역할을 한다. setter에 변경 감지가 있어
    /// 중복 호출은 저렴한 no-op입니다.
    /// </summary>
    public void PersistViewState()
    {
        // 초기화가 끝나기 전(맵 미선택/부분 적용) 상태는 저장하지 않는다 — 종료 백스톱이
        // 초기화 도중에도 달릴 수 있는데, 그때 저장하면 복원 대기 중인 팬과 어긋난
        // 반쪽 상태로 저장된 값을 덮어써 버린다
        if (!_initCompleted || string.IsNullOrEmpty(_currentMapKey)) return;

        // 네 값을 한 연결/트랜잭션으로 저장 — 부분 저장으로 맵 키와 줌/팬이 어긋나지 않는다
        SettingsService.Instance.SaveMapLastView(_currentMapKey, _zoomLevel, MapTranslate.X, MapTranslate.Y);
    }

    private async void OnDatabaseRefreshed(object? sender, EventArgs e)
    {
        try
        {
            // InvokeAsync(async ...)를 한 번만 await하면 내부 Task가 버려져(fire-and-forget)
            // 재로드 중 예외가 관측되지 않는다 — 이중 await로 완료/예외까지 관측한다
            await await Dispatcher.InvokeAsync(async () =>
            {
                if (!IsLoaded)
                {
                    // 탭 비활성 중에는 숨겨진 페이지에 재로드/레이아웃을 태우지 않고
                    // 재진입 캐치업(CatchUpAfterTabAwayAsync)으로 미룬다
                    _pendingDataRefresh = true;
                    return;
                }

                // DB 업데이트 후 마커 데이터 다시 로드
                await ReloadMarkerDataAsync();
            });
        }
        catch (Exception ex)
        {
            _log.Warning($"Failed to reload map data after DB refresh: {ex.Message}");
        }
    }

    /// <summary>
    /// DB 갱신 반영: 퀘스트 목표/탈출구 데이터를 다시 로드하고 마커와 드로어 갱신을 예약합니다.
    /// Two services start this for one data update, and the quests ask for a refresh of their own.
    /// The refresh is booked and not run here, so they share it.
    /// </summary>
    private async Task ReloadMarkerDataAsync()
    {
        // 퀘스트 목표 데이터 다시 로드
        await LoadQuestObjectivesAsync();

        // 탈출구 데이터 다시 로드
        await LoadExtractsAsync();

        // 퀘스트 마커와 드로어 갱신 예약
        _mapQuestsRefresh.Request();
    }

    private void OnLanguageChanged(object? sender, AppLanguage e)
    {
        UpdateLocalizedText();
    }

    private void UpdateLocalizedText()
    {
        // 상단 컨트롤 바
        TxtPageTitle.Text = _loc.MapPositionTracker;
        TxtMapLabel.Text = _loc.MapLabel;
        ChkShowQuestMarkers.Content = _loc.QuestMarkers;
        ChkShowExtractMarkers.Content = _loc.Extracts;
        BtnClearTrail.Content = _loc.ClearTrail;
        BtnFullScreen.Content = _loc.FullScreen;
        BtnExitFullScreen.Content = _loc.ExitFullScreen;
        BtnSettings.Content = _loc.Settings;

        // 추적 버튼 (상태에 따라)
        var isTracking = _trackerService?.IsWatching ?? false;
        BtnToggleTracking.Content = isTracking ? _loc.StopTracking : _loc.StartTracking;

        // 상태 표시 바
        if (!isTracking)
        {
            TxtStatus.Text = _loc.StatusWaiting;
        }
        TxtPositionLabel.Text = _loc.PositionLabel;
        TxtLastUpdateLabel.Text = _loc.LastUpdateLabel;

        // 퀘스트 드로어
        TxtQuestObjectivesTitle.Text = _loc.QuestObjectives;
        TxtMapProgressLabel.Text = _loc.ProgressOnThisMap;

        // 필터 콤보박스
        CmbStatusAll.Content = _loc.FilterAll;
        CmbStatusIncomplete.Content = _loc.FilterIncomplete;
        CmbStatusCompleted.Content = _loc.FilterCompleted;

        CmbTypeAll.Content = _loc.FilterAllTypes;
        CmbTypeVisit.Content = _loc.FilterVisit;
        CmbTypeMark.Content = _loc.FilterMark;
        CmbTypePlant.Content = _loc.FilterPlant;
        CmbTypeExtract.Content = _loc.FilterExtract;
        CmbTypeFind.Content = _loc.FilterFind;

        TxtCurrentMapOnly.Text = _loc.ThisMapOnly;
        TxtGroupByQuest.Text = _loc.GroupByQuest;

        // 설정 패널
        TxtSettingsTitle.Text = _loc.Settings;
        TxtScreenshotFolderLabel.Text = _loc.ScreenshotFolder;
        BtnAutoDetect.Content = _loc.AutoDetect;
        BtnBrowseFolder.Content = _loc.Browse;
        TxtMarkerSettingsLabel.Text = _loc.MarkerSettings;
        ChkHideCompletedObjectives.Content = _loc.HideCompletedObjectives;
        TxtQuestStyleLabel.Text = _loc.QuestStyle;
        TxtQuestNameSizeLabel.Text = _loc.QuestNameSize;
        TxtQuestMarkerSizeLabel.Text = _loc.QuestMarkerSize;
        TxtPlayerMarkerSizeLabel.Text = _loc.PlayerMarkerSize;
        TxtExtractSettingsLabel.Text = _loc.ExtractSettings;
        ChkShowPmcExtracts.Content = _loc.PmcExtracts;
        ChkShowScavExtracts.Content = _loc.ScavExtracts;
        TxtExtractNameSizeLabel.Text = _loc.ExtractNameSize;

        // 마커 색상 설정
        TxtMarkerColorsLabel.Text = _loc.MarkerColors;
        TxtColorVisit.Text = _loc.FilterVisit;
        TxtColorMark.Text = _loc.FilterMark;
        TxtColorPlant.Text = _loc.FilterPlant;
        TxtColorExtract.Text = _loc.FilterExtract;
        TxtColorFind.Text = _loc.FilterFind;
        BtnResetColors.Content = _loc.ResetColors;

        // 퀘스트 스타일 옵션
        CmbStyleIconOnly.Content = _loc.StyleIconOnly;
        CmbStyleGreenCircle.Content = _loc.StyleGreenCircle;
        CmbStyleIconWithName.Content = _loc.StyleIconWithName;
        CmbStyleCircleWithName.Content = _loc.StyleCircleWithName;

        // 맵 없음 안내
        TxtNoMapImage.Text = _loc.NoMapImage;
        TxtAddMapImageHint.Text = _loc.AddMapImageHint;
        TxtSetImagePathHint.Text = _loc.SetImagePathHint;

        // 줌 컨트롤
        BtnResetView.Content = _loc.ResetView;

        // 퀘스트 드로어가 열려있으면 새로고침
        if (QuestDrawerPanel?.Visibility == Visibility.Visible)
        {
            RefreshQuestDrawer();
            ScrollDrawerToSelectedObjective();
        }
    }

    private void LoadSettings()
    {
        // 모든 설정을 SettingsService(DB)에서 로드
        var settingsService = SettingsService.Instance;

        // 스크린샷 폴더 설정 (사용자 지정 경로 또는 자동 감지)
        var screenshotPath = settingsService.MapScreenshotPath;
        if (string.IsNullOrEmpty(screenshotPath))
        {
            screenshotPath = Models.Map.MapTrackerSettings.TryDetectScreenshotFolder() ??
                Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments) + "\\Escape from Tarkov\\Screenshots";
        }
        TxtScreenshotFolder.Text = screenshotPath;

        // 마커 크기 설정
        SliderMarkerSize.Value = settingsService.MapQuestMarkerSize;
        SliderPlayerMarkerSize.Value = settingsService.MapPlayerMarkerSize;
        UpdatePlayerMarkerSize(settingsService.MapPlayerMarkerSize);

        // 탈출구 설정 로드 (DB에서)
        _showPmcExtracts = settingsService.MapShowPmcExtracts;
        _showScavExtracts = settingsService.MapShowScavExtracts;
        _showTransitExtracts = settingsService.MapShowTransits;
        _extractNameTextSize = settingsService.MapExtractNameSize;
        _showExtractMarkers = settingsService.MapShowExtracts;
        _showQuestMarkers = settingsService.MapShowQuests;
        _questNameTextSize = settingsService.MapQuestNameSize;

        // 퀘스트 마커 스타일 및 완료 목표 숨기기 설정
        _questMarkerStyle = (QuestMarkerStyle)settingsService.MapQuestMarkerStyle;
        _hideCompletedObjectives = settingsService.MapHideCompletedObjectives;

        // UI 업데이트 (이벤트 트리거 방지를 위해 직접 설정)
        ChkShowPmcExtracts.IsChecked = _showPmcExtracts;
        ChkShowScavExtracts.IsChecked = _showScavExtracts;
        ChkShowTransitExtracts.IsChecked = _showTransitExtracts;
        SliderExtractTextSize.Value = _extractNameTextSize;
        ChkShowExtractMarkers.IsChecked = _showExtractMarkers;
        ChkShowQuestMarkers.IsChecked = _showQuestMarkers;
        CmbQuestMarkerStyle.SelectedIndex = (int)_questMarkerStyle;
        SliderQuestNameTextSize.Value = _questNameTextSize;
        ChkHideCompletedObjectives.IsChecked = _hideCompletedObjectives;

        // 컨테이너 가시성 설정
        if (ExtractMarkersContainer != null)
            ExtractMarkersContainer.Visibility = _showExtractMarkers ? Visibility.Visible : Visibility.Collapsed;
        if (QuestMarkersContainer != null)
            QuestMarkersContainer.Visibility = _showQuestMarkers ? Visibility.Visible : Visibility.Collapsed;

        // 마커 색상 UI 업데이트
        UpdateMarkerColorUI();

        // Map Markers 오버레이 설정 로드
        LoadMapMarkersSettings();
    }

    private void LoadMapMarkersSettings()
    {
        var mapSettings = MapSettings.Instance;

        _showPmcSpawnsMarker = mapSettings.ShowPmcSpawns;
        _showSniperScavsMarker = mapSettings.ShowSniperScavs;
        _showRoguesMarker = mapSettings.ShowRogues;
        _showCultistsMarker = mapSettings.ShowCultists;
        _showLeversMarkerOverlay = mapSettings.ShowLevers;
        _showBossesMarker = mapSettings.ShowBosses;

        // UI 업데이트
        ChkShowPmcSpawns.IsChecked = _showPmcSpawnsMarker;
        ChkShowSniperScavs.IsChecked = _showSniperScavsMarker;
        ChkShowRogues.IsChecked = _showRoguesMarker;
        ChkShowCultists.IsChecked = _showCultistsMarker;
        ChkShowLeversMarker.IsChecked = _showLeversMarkerOverlay;
        ChkShowBosses.IsChecked = _showBossesMarker;

        // SVG 아이콘 로드
        LoadMapMarkerIcons();
    }

    private void LoadMapMarkerIcons()
    {
        try
        {
            var basePath = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Assets", "DB", "Icons", "Markers");

            LoadSvgIcon(IconPmcSpawn, System.IO.Path.Combine(basePath, "PMC Spawn.svg"));
            LoadSvgIcon(IconSniperScav, System.IO.Path.Combine(basePath, "SniperScav.svg"));
            LoadSvgIcon(IconRogue, System.IO.Path.Combine(basePath, "Rogue.svg"));
            LoadSvgIcon(IconCultist, System.IO.Path.Combine(basePath, "Cultist.svg"));
            LoadSvgIcon(IconLever, System.IO.Path.Combine(basePath, "Lever.svg"));
            LoadSvgIcon(IconBoss, System.IO.Path.Combine(basePath, "Boss.svg"));
        }
        catch (Exception ex)
        {
            _log.Warning($"Failed to load map marker icons: {ex.Message}");
        }
    }

    private void LoadSvgIcon(SharpVectors.Converters.SvgViewbox svgViewbox, string path)
    {
        if (svgViewbox == null) return;

        try
        {
            if (File.Exists(path))
            {
                svgViewbox.Source = new Uri(path);
            }
        }
        catch (Exception ex)
        {
            _log.Warning($"Failed to load SVG icon {path}: {ex.Message}");
        }
    }

    /// <summary>
    /// 맵 콤보박스를 채우고 초기 선택을 적용합니다. selectKey가 주어지면 해당 맵을
    /// 선택하고(대소문자 무시), 없거나 목록에 없으면 첫 번째 맵으로 폴백합니다 —
    /// 첫 항목 기본값은 복원 결정의 폴백으로만 쓰인다 (index-0을 먼저 적용하면
    /// 저장된 맵 복원이 막히는 회귀가 재발한다).
    /// </summary>
    private void PopulateMapComboBox(string? selectKey = null)
    {
        if (_trackerService == null) return;
        CmbMapSelect.Items.Clear();
        foreach (var mapKey in _trackerService.GetAllMapKeys())
        {
            var config = _trackerService.GetMapConfig(mapKey);
            CmbMapSelect.Items.Add(new ComboBoxItem
            {
                Content = config?.DisplayName ?? mapKey,
                Tag = mapKey
            });
        }

        if (CmbMapSelect.Items.Count == 0) return;

        var selectIndex = FindComboIndexByTag(CmbMapSelect, selectKey);
        CmbMapSelect.SelectedIndex = selectIndex >= 0 ? selectIndex : 0;
    }

    /// <summary>
    /// Tag가 key와 (대소문자 무시) 일치하는 ComboBoxItem의 인덱스를 반환합니다. 없거나
    /// key가 비어 있으면 -1. 맵/층 콤보의 태그 검색이 모두 이 헬퍼를 쓴다 — 비교 규칙이
    /// 다섯 군데로 복제되어 어긋나는 것을 막는다.
    /// </summary>
    private static int FindComboIndexByTag(ComboBox combo, string? key)
    {
        if (string.IsNullOrEmpty(key)) return -1;

        for (int i = 0; i < combo.Items.Count; i++)
        {
            if (combo.Items[i] is ComboBoxItem item &&
                string.Equals(item.Tag as string, key, StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }
        return -1;
    }

    private void UpdateUI()
    {
        // 감시 상태에 따른 UI 업데이트
        var isWatching = _trackerService?.IsWatching ?? false;
        BtnToggleTracking.Content = isWatching ? _loc.StopTracking : _loc.StartTracking;

        var successBrush = TryFindResource("SuccessBrush") as Brush ?? Brushes.Green;
        var secondaryBrush = TryFindResource("TextSecondaryBrush") as Brush ?? Brushes.Gray;
        StatusIndicator.Fill = isWatching ? successBrush : secondaryBrush;
        TxtStatus.Text = isWatching ? _loc.StatusTracking : _loc.StatusWaiting;

        // Localization 적용
        UpdateLocalizedText();
    }

    #region 이벤트 핸들러 - 서비스

    private void OnPositionUpdated(object? sender, ScreenPosition position)
    {
        Dispatcher.Invoke(() =>
        {
            UpdateMarkerPosition(position);
            UpdateTrailPath();
            UpdateCoordinatesDisplay(position);

            // Y 좌표(높이)를 기반으로 층 자동 전환
            TryAutoSwitchFloor(position);

            // 자동 중앙 정렬이 활성화되어 있으면 플레이어 위치로 맵 이동
            if (_trackerService?.Settings.AutoCenterOnPosition == true)
            {
                CenterOnPosition(position);
            }
        });
    }

    /// <summary>
    /// 플레이어 위치로 맵을 중앙 정렬합니다.
    /// </summary>
    private void CenterOnPosition(ScreenPosition position)
    {
        var viewerWidth = MapViewerGrid.ActualWidth;
        var viewerHeight = MapViewerGrid.ActualHeight;

        if (viewerWidth <= 0 || viewerHeight <= 0) return;

        // 화면 중심을 플레이어 위치로 이동
        MapTranslate.X = viewerWidth / 2 - position.X * _zoomLevel;
        MapTranslate.Y = viewerHeight / 2 - position.Y * _zoomLevel;
    }

    /// <summary>
    /// X, Y, Z 좌표를 기반으로 층을 자동 전환합니다.
    /// DB의 MapFloorLocations 테이블에 설정된 범위를 사용합니다.
    /// XZ 범위가 설정된 영역은 해당 영역 내에서만 층이 전환됩니다.
    /// </summary>
    private void TryAutoSwitchFloor(ScreenPosition position)
    {
        // 현재 맵이 없거나 단일 층 맵이면 스킵
        if (string.IsNullOrEmpty(_currentMapKey))
            return;

        if (CmbFloorSelect.Visibility != Visibility.Visible)
            return;

        // 원본 EFT 좌표에서 X, Y, Z 가져오기
        var originalPos = position.OriginalPosition;
        if (originalPos == null)
            return;

        // FloorDetectionService로 층 감지 (X, Y, Z 좌표 모두 사용)
        // Z가 null인 경우 0으로 처리 (XZ 범위 체크 시 영향 없음)
        var detectedFloorId = FloorDetectionService.Instance.DetectFloor(
            _currentMapKey, originalPos.X, originalPos.Y, originalPos.Z ?? 0);
        // 어떤 Boundary에도 해당하지 않으면 main 층으로 기본 설정
        if (string.IsNullOrEmpty(detectedFloorId))
            detectedFloorId = "main";

        // 현재 층과 같으면 스킵
        if (string.Equals(_currentFloorId, detectedFloorId, StringComparison.OrdinalIgnoreCase))
            return;

        // 층 콤보박스에서 해당 층 찾아서 선택
        var floorIndex = FindComboIndexByTag(CmbFloorSelect, detectedFloorId);
        if (floorIndex >= 0)
        {
            CmbFloorSelect.SelectedIndex = floorIndex;
        }
    }

    private void OnErrorOccurred(object? sender, string message)
    {
        Dispatcher.Invoke(() =>
        {
            TxtStatus.Text = $"오류: {message}";
            TxtStatus.Foreground = TryFindResource("WarningBrush") as Brush ?? Brushes.Orange;
        });
    }

    private void OnStatusMessage(object? sender, string message)
    {
        Dispatcher.Invoke(() =>
        {
            TxtStatus.Text = message;
            TxtStatus.Foreground = TryFindResource("TextSecondaryBrush") as Brush ?? Brushes.Gray;
        });
    }

    private void OnWatchingStateChanged(object? sender, bool isWatching)
    {
        Dispatcher.Invoke(UpdateUI);
    }

    #endregion

    #region 자동 Tracking 및 맵 감시

    /// <summary>
    /// Map 탭 활성화 시 자동으로 Tracking을 시작합니다.
    /// </summary>
    private void StartAutoTracking()
    {
        if (_trackerService == null) return;

        // 이미 감시 중이면 스킵
        if (_trackerService.IsWatching) return;

        // 스크린샷 폴더가 설정되어 있으면 자동 시작
        if (!string.IsNullOrEmpty(_trackerService.Settings.ScreenshotFolderPath))
        {
            _trackerService.StartTracking();
        }
    }

    /// <summary>
    /// Map 탭 비활성화 시 Tracking을 중지합니다.
    /// </summary>
    private void StopAutoTracking()
    {
        if (_trackerService == null) return;

        if (_trackerService.IsWatching)
        {
            _trackerService.StopTracking();
        }
    }

    /// <summary>
    /// 레이드 이벤트 모니터링을 시작합니다 (자동 맵 전환 및 레이드 감지용).
    /// </summary>
    private void StartRaidEventMonitoring()
    {
        // 이벤트 구독 (해제 후 구독 — Loaded 중복 발화 시 이중 구독 방지)
        _raidEventService.RaidEvent -= OnRaidEvent;
        _raidEventService.RaidEvent += OnRaidEvent;

        // 사용자가 로그 모니터링을 꺼둔 경우에는 시작하지 않는다 — 탭 진입이 설정을
        // 무시하고 전역 감시를 켜면 안 된다 (MainWindow.AutoStartLogMonitoring과 동일 게이트)
        if (!SettingsService.Instance.LogMonitoringEnabled) return;

        // 모니터링은 보통 앱 전역에서 이미 실행 중이다 (MainWindow.AutoStartLogMonitoring).
        // 실행 중이 아닐 때만 시작해, 탭 진입마다 전역 FileSystemWatcher를
        // 헐어내고 재생성하는 낭비(및 이벤트 누락 틈)를 없앤다. 로그 폴더 경로가 바뀌면
        // MainWindow의 폴더 설정 핸들러가 즉시 재시작한다 (RestartLogMonitoring).
        if (!_raidEventService.IsMonitoring)
        {
            // Settings에서 설정된 로그 폴더 경로 사용
            var logFolderPath = SettingsService.Instance.LogFolderPath;
            _raidEventService.StartMonitoring(logFolderPath);
        }
    }

    /// <summary>
    /// 레이드 이벤트 모니터링을 중지합니다.
    /// </summary>
    private void StopRaidEventMonitoring()
    {
        // 이벤트 구독 해제 (페이지 전용 핸들러만)
        _raidEventService.RaidEvent -= OnRaidEvent;

        // 모니터링은 앱 전역에서 관리하므로 여기서 중지하지 않는다.
        // (PvP/PvE 자동 감지가 다른 탭에서도 동작해야 함)
    }

    /// <summary>
    /// 레이드 이벤트가 발생했을 때 호출됩니다.
    /// RaidStarted: 맵 자동 전환, 중앙 정렬, 맵별 줌 레벨 적용
    /// RaidEnded/Disconnected/NetworkTimeout/NetworkError: Trail 초기화
    /// </summary>
    private void OnRaidEvent(object? sender, EftRaidEventArgs e)
    {
        Dispatcher.Invoke(() =>
        {
            switch (e.EventType)
            {
                case EftRaidEventType.RaidStarted:
                    HandleRaidStarted(e);
                    break;

                case EftRaidEventType.RaidEnded:
                case EftRaidEventType.Disconnected:
                case EftRaidEventType.NetworkTimeout:
                case EftRaidEventType.NetworkError:
                    HandleRaidEnded(e);
                    break;
            }
        });
    }

    /// <summary>
    /// 레이드 시작 시 맵 자동 전환, 중앙 정렬, 맵별 줌 레벨 적용, Extraction 자동 스위칭
    /// </summary>
    private void HandleRaidStarted(EftRaidEventArgs e)
    {
        var mapKey = e.RaidInfo?.MapKey;
        if (string.IsNullOrEmpty(mapKey))
            return;

        ApplyRaidMapView(mapKey, e.RaidInfo?.RaidType ?? RaidType.Unknown);
        _lastAppliedRaidId = MapViewStatePersistence.GetRaidIdentity(e.RaidInfo);
    }

    /// <summary>
    /// 레이드에서 감지된 맵 상태를 페이지에 적용합니다: 진영별 탈출구 필터, (맵이 다르면)
    /// 이전 맵 줌 저장 → 맵 선택 변경 → 맵별 저장 줌 적용 → 중앙 정렬, Trail 초기화,
    /// 상태 표시. 같은 맵이면 뷰(줌/팬)는 건드리지 않고 필터/Trail/상태만 갱신한다.
    /// HandleRaidStarted(라이브 이벤트), ReconcileActiveRaid(탭 재진입), 그리고 콜드 런칭
    /// 초기화의 ActiveRaid 분기가 같은 규칙을 공유한다 — 세 경로가 따로 놀면 진영 필터가
    /// 조용히 빠지는 회귀(콜드 런칭 시 이전 세션의 체크 상태 잔존)가 재발한다.
    /// </summary>
    private void ApplyRaidMapView(string mapKey, RaidType raidType)
    {
        // PMC/SCAV에 따른 Extraction 자동 스위칭
        ApplyRaidTypeExtracts(raidType);

        if (!string.Equals(_currentMapKey, mapKey, StringComparison.OrdinalIgnoreCase))
        {
            // 맵 콤보박스에서 해당 맵 찾기 — 없으면(설정에서 제거된 맵 등) 전환하지 않는다
            var index = FindComboIndexByTag(CmbMapSelect, mapKey);
            if (index < 0) return;

            // 현재 맵의 줌 레벨 저장 (맵 전환 전에)
            if (!string.IsNullOrEmpty(_currentMapKey))
            {
                SaveMapZoomLevel(_currentMapKey, _zoomLevel);
            }

            // 맵 선택 변경 (이로 인해 CmbMapSelect_SelectionChanged가 호출됨)
            CmbMapSelect.SelectedIndex = index;

            // 해당 맵의 저장된 줌 레벨 적용 + 중앙 정렬
            SetZoom(LoadMapZoomLevel(mapKey));
            CenterMapInView();
        }

        // 새 레이드이므로 맵이 같아도 Trail은 초기화
        ClearTrailAndMarkers();

        var raidTypeStr = raidType == RaidType.PMC ? "PMC" : "SCAV";
        TxtStatus.Text = $"레이드 시작: {mapKey} ({raidTypeStr})";

        // SelectionChanged가 저장한 시점은 SetZoom/중앙 정렬 이전이므로, 최종 뷰로 한 번 더
        // 저장해 맵 키와 줌/팬이 어긋난 채 남지 않게 한다 (변경 감지로 저렴).
        PersistViewState();
    }

    /// <summary>
    /// 탭 재진입 시, 페이지가 언로드되어 RaidEvent를 놓친 동안의 레이드 변화를
    /// 반영합니다. 같은 맵에서 같은(또는 식별 불가한) 레이드가 계속 진행 중이면
    /// Trail·뷰를 보존하고, 맵이 다르거나 레이드 식별자가 바뀌었으면(언로드 중 같은
    /// 맵에서 새 레이드 시작) 진영 필터/Trail/뷰를 다시 적용합니다.
    /// </summary>
    private void ReconcileActiveRaid()
    {
        var raid = _raidEventService.CurrentRaid;
        var raidMapKey = MapViewStatePersistence.GetActiveRaidMapKey(raid);
        if (raidMapKey == null) return;

        var identity = MapViewStatePersistence.GetRaidIdentity(raid);
        var isSameMap = string.Equals(_currentMapKey, raidMapKey, StringComparison.OrdinalIgnoreCase);

        // 같은 맵 + 같은 레이드(식별자 일치) → 보존. 식별자가 없으면 새 레이드임을 증명할
        // 수 없으므로 보존 쪽으로 기운다 (진행 중 레이드의 Trail을 함부로 지우지 않는다).
        if (isSameMap && (identity == null || identity == _lastAppliedRaidId))
        {
            return;
        }

        ApplyRaidMapView(raidMapKey, raid?.RaidType ?? RaidType.Unknown);
        _lastAppliedRaidId = identity;
    }

    /// <summary>
    /// RaidType에 따라 Extraction 표시를 자동으로 스위칭합니다.
    /// PMC: PMC Extracts + Shared 표시, SCAV Extracts 숨김
    /// SCAV: SCAV Extracts 표시, PMC Extracts 숨김 (Shared는 PMC 설정을 따름)
    /// </summary>
    private void ApplyRaidTypeExtracts(RaidType raidType)
    {
        bool showPmc, showScav;

        switch (raidType)
        {
            case RaidType.PMC:
                showPmc = true;
                showScav = false;
                break;
            case RaidType.Scav:
                showPmc = false;
                showScav = true;
                break;
            default:
                // Unknown인 경우 둘 다 표시
                showPmc = true;
                showScav = true;
                break;
        }

        // 내부 상태 업데이트
        _showPmcExtracts = showPmc;
        _showScavExtracts = showScav;

        // UI 체크박스 업데이트 (이벤트 트리거 방지)
        ChkShowPmcExtracts.Checked -= ChkExtractFilter_Changed;
        ChkShowPmcExtracts.Unchecked -= ChkExtractFilter_Changed;
        ChkShowScavExtracts.Checked -= ChkExtractFilter_Changed;
        ChkShowScavExtracts.Unchecked -= ChkExtractFilter_Changed;

        ChkShowPmcExtracts.IsChecked = showPmc;
        ChkShowScavExtracts.IsChecked = showScav;

        ChkShowPmcExtracts.Checked += ChkExtractFilter_Changed;
        ChkShowPmcExtracts.Unchecked += ChkExtractFilter_Changed;
        ChkShowScavExtracts.Checked += ChkExtractFilter_Changed;
        ChkShowScavExtracts.Unchecked += ChkExtractFilter_Changed;

        // ExtractMarkerManager에 설정 적용
        if (_extractMarkerManager != null)
        {
            _extractMarkerManager.SetShowPmcExtracts(showPmc);
            _extractMarkerManager.SetShowScavExtracts(showScav);
        }

        // 마커 새로고침
        RefreshExtractMarkers();
    }

    /// <summary>
    /// 레이드 종료 시 Trail 초기화
    /// </summary>
    private void HandleRaidEnded(EftRaidEventArgs e)
    {
        _lastAppliedRaidId = null;
        ClearTrailAndMarkers();

        var mapKey = e.RaidInfo?.MapKey ?? _currentMapKey;
        var duration = e.RaidInfo?.Duration;
        var durationStr = duration.HasValue ? $" ({duration.Value.Minutes}분 {duration.Value.Seconds}초)" : "";
        TxtStatus.Text = $"레이드 종료: {mapKey}{durationStr}";
    }

    /// <summary>
    /// Trail과 플레이어 마커를 초기화합니다.
    /// </summary>
    private void ClearTrailAndMarkers()
    {
        _trackerService?.ClearTrail();
        TrailPath.Points.Clear();
        PlayerMarker.Visibility = Visibility.Collapsed;
        PlayerDot.Visibility = Visibility.Collapsed;
        TxtCoordinates.Text = "--";
        TxtLastUpdateTime.Text = "--";
    }

    /// <summary>
    /// 특정 맵의 줌 레벨을 DB에 저장합니다.
    /// </summary>
    private void SaveMapZoomLevel(string mapKey, double zoomLevel)
    {
        _mapZoomLevelCache[mapKey] = zoomLevel;

        // 백그라운드에서 DB에 저장
        _ = Task.Run(async () =>
        {
            try
            {
                var settingKey = $"map.zoomLevel.{mapKey}";
                await UserDataDbService.Instance.SetSettingAsync(
                    settingKey, zoomLevel.ToString("F2", CultureInfo.InvariantCulture));
            }
            catch
            {
                // 저장 실패 시 무시
            }
        });
    }

    /// <summary>
    /// 특정 맵의 저장된 줌 레벨을 로드합니다.
    /// </summary>
    private double LoadMapZoomLevel(string mapKey)
    {
        // 캐시에서 먼저 확인
        if (_mapZoomLevelCache.TryGetValue(mapKey, out var cachedZoom))
        {
            return cachedZoom;
        }

        // DB에서 로드
        try
        {
            var settingKey = $"map.zoomLevel.{mapKey}";
            var value = UserDataDbService.Instance.GetSetting(settingKey);
            if (!string.IsNullOrEmpty(value) && SettingsValue.TryParseDouble(value, out var zoom))
            {
                _mapZoomLevelCache[mapKey] = zoom;
                return zoom;
            }
        }
        catch
        {
            // 로드 실패 시 무시
        }

        // 기본값 1.0 (100%)
        return 1.0;
    }

    #endregion

    #region 이벤트 핸들러 - UI

    private void BtnToggleTracking_Click(object sender, RoutedEventArgs e)
    {
        if (_trackerService == null) return;
        if (_trackerService.IsWatching)
        {
            _trackerService.StopTracking();
        }
        else
        {
            _trackerService.StartTracking();
        }
    }

    private void BtnClearTrail_Click(object sender, RoutedEventArgs e)
    {
        _trackerService?.ClearTrail();
        TrailPath.Points.Clear();
        PlayerMarker.Visibility = Visibility.Collapsed;
        PlayerDot.Visibility = Visibility.Collapsed;
        TxtCoordinates.Text = "--";
        TxtLastUpdateTime.Text = "--";
    }

    private async Task InitializeOverlayServiceAsync()
    {
        try
        {
            await _overlayService.InitializeAsync();
            _log.Info("Overlay MiniMap service initialized");
        }
        catch (Exception ex)
        {
            _log.Error("Failed to initialize Overlay MiniMap service", ex);
        }
    }

    private void BtnSettings_Click(object sender, RoutedEventArgs e)
    {
        ToggleSettingsPanel(true);
    }

    private void BtnCloseSettings_Click(object sender, RoutedEventArgs e)
    {
        ToggleSettingsPanel(false);
    }

    private void ToggleSettingsPanel(bool show)
    {
        if (show)
        {
            SettingsColumn.Width = new GridLength(320);
            SettingsPanel.Visibility = Visibility.Visible;
            LoadCurrentMapSettings();
        }
        else
        {
            SettingsColumn.Width = new GridLength(0);
            SettingsPanel.Visibility = Visibility.Collapsed;
        }
    }

    private void CmbMapSelect_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (CmbMapSelect.SelectedItem is ComboBoxItem item && item.Tag is string mapKey)
        {
            _currentMapKey = mapKey;
            _trackerService?.SetCurrentMap(mapKey);

            // 맵 변경 시 Trail 초기화
            _trackerService?.ClearTrail();
            TrailPath.Points.Clear();
            PlayerMarker.Visibility = Visibility.Collapsed;
            PlayerDot.Visibility = Visibility.Collapsed;

            // 층 콤보박스 업데이트
            UpdateFloorComboBox(mapKey);

            ApplyMapViewForSelection(mapKey);
            LoadCurrentMapSettings();

            // 맵별 마커 스케일 적용 (플레이어 마커 크기 업데이트)
            var playerMarkerSize = _trackerService?.Settings.PlayerMarkerSize ?? 16;
            UpdatePlayerMarkerSize(playerMarkerSize);

            if (_extractService.IsLoaded)
            {
                RefreshExtractMarkers();
            }
            if (MapMarkerDbService.Instance.IsLoaded)
            {
                RefreshMapMarkers();
            }

            // 퀘스트 마커와, 열려있는 드로어의 내용 갱신 (드로어를 닫지 않음)
            RefreshMapQuests();
            ScrollDrawerToSelectedObjective();

            // 뷰 상태(맵/줌/팬) 즉시 저장 — Unloaded/종료 시점에만 의존하면 강제 종료 시
            // 유실된다. 맵 키만 저장하던 이전 방식과 달리 네 값을 한 트랜잭션으로 저장해,
            // 크래시 후 "새 맵 + 다른 맵의 옛 줌/팬" 조합이 복원되는 일을 막는다.
            // (초기 복원 중에는 _initCompleted 가드로 no-op — 방금 읽은 값 그대로다.)
            // 레이드 자동 전환/스크린샷 추적 같은 프로그램적 전환도 의도적으로 저장 대상이다:
            // PRD의 "마지막으로 본 맵" 의미론 (2026-07-24 딥 리뷰 질문에 Option 1로 확정).
            PersistViewState();
        }
    }

    /// <summary>
    /// 선택된 맵의 이미지를 로드하고 뷰(줌/팬)를 적용합니다. 저장된 뷰 복원이 대기 중이면
    /// 중앙 정렬 대신 그 뷰를 적용한다. centerView: false인 이유 — CenterMapInView는
    /// 뷰어가 미측정이면 자신을 지연 재호출하므로, 중앙 정렬을 태우면 복원된 팬을 나중에
    /// 덮어써 버린다. SetZoom은 LoadMapImage 이후: 마커 역스케일이 로드된 캔버스에
    /// 적용된다.
    /// </summary>
    private void ApplyMapViewForSelection(string mapKey)
    {
        var pendingView = _pendingViewRestore;
        _pendingViewRestore = null;

        if (pendingView != null)
        {
            LoadMapImage(mapKey, centerView: false);
            SetZoom(pendingView.ZoomLevel);
            MapTranslate.X = pendingView.TranslateX;
            MapTranslate.Y = pendingView.TranslateY;
        }
        else
        {
            LoadMapImage(mapKey);
        }
    }

    /// <summary>
    /// Global Keyboard Hook에서 NumPad 키가 눌렸을 때 호출됩니다.
    /// NumPad 0-5로 층을 선택합니다.
    /// </summary>
    private void OnFloorKeyPressed(int floorIndex)
    {
        // 층 콤보박스가 보이지 않으면 (단일 층 맵) 무시
        if (CmbFloorSelect.Visibility != Visibility.Visible)
            return;

        // 유효한 인덱스인지 확인
        if (floorIndex < 0 || floorIndex >= CmbFloorSelect.Items.Count)
            return;

        // 층 선택
        CmbFloorSelect.SelectedIndex = floorIndex;
    }

    private void CmbFloorSelect_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (CmbFloorSelect.SelectedItem is ComboBoxItem floorItem && floorItem.Tag is string floorId)
        {
            if (_currentFloorId != floorId)
            {
                _currentFloorId = floorId;

                // 층이 변경되면 맵 이미지 다시 로드 (화면 위치는 유지)
                if (!string.IsNullOrEmpty(_currentMapKey))
                {
                    LoadMapImage(_currentMapKey, centerView: false);

                    // 마커들도 새로고침 (층 정보에 따른 표시 업데이트)
                    RefreshExtractMarkers();
                    RefreshQuestMarkers();
                    RefreshMapMarkers();
                }
            }
        }
    }

    /// <summary>
    /// 층 콤보박스를 현재 맵의 층 정보로 업데이트합니다.
    /// </summary>
    private void UpdateFloorComboBox(string mapKey)
    {
        var config = _trackerService?.GetMapConfig(mapKey);
        var floors = config?.Floors;

        CmbFloorSelect.Items.Clear();
        _currentFloorId = null;

        if (floors == null || floors.Count == 0)
        {
            // 단일 층 맵: 층 선택 UI 숨김
            TxtFloorLabel.Visibility = Visibility.Collapsed;
            CmbFloorSelect.Visibility = Visibility.Collapsed;
            return;
        }

        // 다층 맵: 층 선택 UI 표시
        TxtFloorLabel.Visibility = Visibility.Visible;
        CmbFloorSelect.Visibility = Visibility.Visible;

        // 층 목록을 Order 순으로 정렬하여 추가
        var sortedFloors = floors.OrderBy(f => f.Order).ToList();
        int defaultIndex = 0;

        for (int i = 0; i < sortedFloors.Count; i++)
        {
            var floor = sortedFloors[i];
            CmbFloorSelect.Items.Add(new ComboBoxItem
            {
                Content = floor.DisplayName,
                Tag = floor.LayerId
            });

            if (floor.IsDefault)
            {
                defaultIndex = i;
            }
        }

        // 기본 층 선택
        if (CmbFloorSelect.Items.Count > 0)
        {
            CmbFloorSelect.SelectedIndex = defaultIndex;
            _currentFloorId = sortedFloors[defaultIndex].LayerId;
        }
    }

    private void BtnAutoDetect_Click(object sender, RoutedEventArgs e)
    {
        var detectedPath = MapTrackerSettings.TryDetectScreenshotFolder();
        if (!string.IsNullOrEmpty(detectedPath))
        {
            TxtScreenshotFolder.Text = detectedPath;
            _trackerService?.ChangeScreenshotFolder(detectedPath);
            // DB에 저장
            SettingsService.Instance.MapScreenshotPath = detectedPath;
            MessageBox.Show($"스크린샷 폴더를 찾았습니다:\n{detectedPath}", "자동 탐지 성공",
                MessageBoxButton.OK, MessageBoxImage.Information);
        }
        else
        {
            // 가능한 경로 목록 표시
            var possiblePaths = MapTrackerSettings.GetPossibleScreenshotPaths();
            if (possiblePaths.Count > 0)
            {
                var pathList = string.Join("\n", possiblePaths);
                MessageBox.Show($"스크린샷 폴더를 자동으로 찾지 못했습니다.\n\n발견된 EFT 폴더:\n{pathList}\n\n수동으로 선택해주세요.",
                    "자동 탐지 실패", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            else
            {
                MessageBox.Show("EFT 스크린샷 폴더를 찾을 수 없습니다.\n수동으로 폴더를 선택해주세요.",
                    "자동 탐지 실패", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }
    }

    private void BtnBrowseFolder_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog
        {
            Title = "스크린샷 폴더 선택",
            InitialDirectory = TxtScreenshotFolder.Text
        };

        if (dialog.ShowDialog() == true)
        {
            TxtScreenshotFolder.Text = dialog.FolderName;
            _trackerService?.ChangeScreenshotFolder(dialog.FolderName);
            // DB에 저장
            SettingsService.Instance.MapScreenshotPath = dialog.FolderName;
        }
    }

    private void SliderMarkerSize_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (TxtMarkerSize != null)
        {
            var size = (int)e.NewValue;
            TxtMarkerSize.Text = size.ToString();
            UpdateMarkerSize(size);

            // DB에 저장
            SettingsService.Instance.MapQuestMarkerSize = size;
        }
    }

    private void SliderPlayerMarkerSize_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (TxtPlayerMarkerSize != null)
        {
            var size = (int)e.NewValue;
            TxtPlayerMarkerSize.Text = size.ToString();
            UpdatePlayerMarkerSize(size);

            // DB에 저장
            SettingsService.Instance.MapPlayerMarkerSize = size;
        }
    }

    private void CmbQuestMarkerStyle_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (CmbQuestMarkerStyle.SelectedIndex < 0) return;

        _questMarkerStyle = (QuestMarkerStyle)CmbQuestMarkerStyle.SelectedIndex;

        // 설정 저장 (SettingsService를 통해 DB에 저장)
        SettingsService.Instance.MapQuestMarkerStyle = (int)_questMarkerStyle;

        // 마커 다시 그리기
        RefreshQuestMarkers();
    }

    private void SliderQuestNameTextSize_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (TxtQuestNameTextSize != null)
        {
            var size = (int)e.NewValue;
            TxtQuestNameTextSize.Text = size.ToString();
            _questNameTextSize = size;

            // DB에 저장
            SettingsService.Instance.MapQuestNameSize = size;

            // 마커 다시 그리기
            RefreshQuestMarkers();
        }
    }

    private void BtnFullScreen_Click(object sender, RoutedEventArgs e)
    {
        EnterFullScreen();
    }

    private void BtnExitFullScreen_Click(object sender, RoutedEventArgs e)
    {
        ExitFullScreen();
    }

    private void EnterFullScreen()
    {
        var mainWindow = Window.GetWindow(this) as MainWindow;
        if (mainWindow == null) return;

        // MainWindow의 공통 메뉴바 숨기기
        mainWindow.SetFullScreenMode(true);

        // Exit Full Screen 버튼 표시
        BtnExitFullScreen.Visibility = Visibility.Visible;
    }

    private void ExitFullScreen()
    {
        var mainWindow = Window.GetWindow(this) as MainWindow;
        if (mainWindow == null) return;

        // MainWindow의 공통 메뉴바 다시 표시
        mainWindow.SetFullScreenMode(false);

        // Exit Full Screen 버튼 숨기기
        BtnExitFullScreen.Visibility = Visibility.Collapsed;
    }

    private void BtnZoomIn_Click(object sender, RoutedEventArgs e)
    {
        // 다음 프리셋으로 줌
        var nextPreset = ZoomPresets.FirstOrDefault(p => p > _zoomLevel);
        var newZoom = nextPreset > 0 ? nextPreset : _zoomLevel * 1.25;
        ZoomToMouse(newZoom);
    }

    private void BtnZoomOut_Click(object sender, RoutedEventArgs e)
    {
        // 이전 프리셋으로 줌
        var prevPreset = ZoomPresets.LastOrDefault(p => p < _zoomLevel);
        var newZoom = prevPreset > 0 ? prevPreset : _zoomLevel * 0.8;
        ZoomToMouse(newZoom);
    }

    /// <summary>
    /// 마우스 위치를 중심으로 줌합니다.
    /// </summary>
    private void ZoomToMouse(double newZoom)
    {
        var oldZoom = _zoomLevel;
        newZoom = Math.Clamp(newZoom, MinZoom, MaxZoom);

        if (Math.Abs(newZoom - oldZoom) < 0.001) return;

        // 마우스 위치 가져오기 (MapViewerGrid 기준)
        var mousePos = Mouse.GetPosition(MapViewerGrid);

        // 마우스 위치에서 캔버스상의 실제 좌표 계산
        var canvasX = (mousePos.X - MapTranslate.X) / oldZoom;
        var canvasY = (mousePos.Y - MapTranslate.Y) / oldZoom;

        // 줌 후에도 마우스 위치가 동일한 캔버스 좌표를 가리키도록 translate 조정
        MapTranslate.X = mousePos.X - canvasX * newZoom;
        MapTranslate.Y = mousePos.Y - canvasY * newZoom;

        SetZoom(newZoom);
    }

    private void CmbZoomLevel_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (CmbZoomLevel.SelectedItem is string selected)
        {
            ParseAndSetZoom(selected);
        }
    }

    private void CmbZoomLevel_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            ParseAndSetZoom(CmbZoomLevel.Text);
            e.Handled = true;
        }
    }

    private void ParseAndSetZoom(string zoomText)
    {
        // "100%" 형식에서 숫자 추출
        var text = zoomText.Trim().TrimEnd('%');
        if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var percent))
        {
            SetZoom(percent / 100.0);
        }
    }

    private void BtnResetView_Click(object sender, RoutedEventArgs e)
    {
        // 줌을 100%로 초기화하고 맵을 중앙에 배치
        SetZoom(1.0);
        CenterMapInView();
    }

    #region 드래그 이벤트 핸들러

    private void MapViewer_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (NoMapPanel.Visibility == Visibility.Visible) return;

        _isDragging = true;
        _dragStartPoint = e.GetPosition(MapViewerGrid);
        _dragStartTranslateX = MapTranslate.X;
        _dragStartTranslateY = MapTranslate.Y;
        MapViewerGrid.CaptureMouse();
        MapCanvas.Cursor = Cursors.ScrollAll;
    }

    private void MapViewer_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_isDragging)
        {
            _isDragging = false;
            MapViewerGrid.ReleaseMouseCapture();
            MapCanvas.Cursor = Cursors.Arrow;
        }
    }

    private void MapViewer_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_isDragging) return;

        var currentPoint = e.GetPosition(MapViewerGrid);
        var deltaX = currentPoint.X - _dragStartPoint.X;
        var deltaY = currentPoint.Y - _dragStartPoint.Y;

        MapTranslate.X = _dragStartTranslateX + deltaX;
        MapTranslate.Y = _dragStartTranslateY + deltaY;
    }

    private void MapViewer_MouseWheel(object sender, MouseWheelEventArgs e)
    {
        // 마우스 위치를 중심으로 줌 (MapViewerGrid 기준)
        var mousePos = e.GetPosition(MapViewerGrid);
        var oldZoom = _zoomLevel;

        // 줌 계산
        var zoomFactor = e.Delta > 0 ? 1.15 : 0.87;
        var newZoom = Math.Clamp(_zoomLevel * zoomFactor, MinZoom, MaxZoom);

        if (Math.Abs(newZoom - oldZoom) < 0.001) return;

        // 마우스 위치에서 캔버스상의 실제 좌표 계산
        // mousePos = canvasPos * oldZoom + translate
        // canvasPos = (mousePos - translate) / oldZoom
        var canvasX = (mousePos.X - MapTranslate.X) / oldZoom;
        var canvasY = (mousePos.Y - MapTranslate.Y) / oldZoom;

        // 줌 후에도 마우스 위치가 동일한 캔버스 좌표를 가리키도록 translate 조정
        // mousePos = canvasPos * newZoom + newTranslate
        // newTranslate = mousePos - canvasPos * newZoom
        MapTranslate.X = mousePos.X - canvasX * newZoom;
        MapTranslate.Y = mousePos.Y - canvasY * newZoom;

        SetZoom(newZoom);
        e.Handled = true;
    }

    #endregion

    #endregion

    #region 맵/마커 관련 메서드

    private void LoadMapImage(string mapKey, bool centerView = true)
    {
        var config = _trackerService?.GetMapConfig(mapKey);
        if (config == null)
        {
            ShowNoMapPanel(true);
            return;
        }

        // ImagePath가 비어있으면 SvgFileName을 기반으로 경로 생성
        var imagePath = config.ImagePath;
        if (string.IsNullOrEmpty(imagePath) && !string.IsNullOrEmpty(config.SvgFileName))
        {
            imagePath = System.IO.Path.Combine("Assets", "DB", "Maps", config.SvgFileName);
        }

        // 상대 경로인 경우 앱 디렉토리 기준으로 변환
        if (!string.IsNullOrEmpty(imagePath) && !System.IO.Path.IsPathRooted(imagePath))
        {
            imagePath = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, imagePath);
        }

        if (string.IsNullOrEmpty(imagePath) || !File.Exists(imagePath))
        {
            ShowNoMapPanel(true);
            return;
        }

        try
        {
            var extension = System.IO.Path.GetExtension(imagePath).ToLowerInvariant();

            if (extension == ".svg")
            {
                // TarkovDBEditor 방식: SvgViewbox 직접 사용 (PNG 변환 없음)
                MapImage.Visibility = Visibility.Collapsed;
                MapSvg.Visibility = Visibility.Visible;

                // 층 필터링 정보 준비
                IEnumerable<string>? visibleFloors = null;
                IEnumerable<string>? allFloors = null;
                string? backgroundFloorId = null;
                double backgroundOpacity = 0.3;

                if (config.Floors != null && config.Floors.Count > 0 && !string.IsNullOrEmpty(_currentFloorId))
                {
                    allFloors = config.Floors.Select(f => f.LayerId);
                    visibleFloors = new[] { _currentFloorId };

                    // 기본 층(main)을 배경으로 반투명하게 표시
                    var defaultFloor = config.Floors.FirstOrDefault(f => f.IsDefault);
                    var currentFloor = config.Floors.FirstOrDefault(f =>
                        string.Equals(f.LayerId, _currentFloorId, StringComparison.OrdinalIgnoreCase));

                    if (defaultFloor != null && !string.Equals(_currentFloorId, defaultFloor.LayerId, StringComparison.OrdinalIgnoreCase))
                    {
                        backgroundFloorId = defaultFloor.LayerId;

                        // 지하층(Order < 0)을 선택한 경우 배경을 더 흐리게 표시
                        if (currentFloor != null && currentFloor.Order < 0)
                        {
                            backgroundOpacity = 0.15;
                        }
                    }
                }

                // 층 필터링이 필요한 경우 SVG 전처리 후 임시 파일로 로드
                if (visibleFloors != null)
                {
                    var preprocessor = new SvgStylePreprocessor();
                    var processedSvg = preprocessor.ProcessSvgFile(imagePath, visibleFloors, allFloors, backgroundFloorId, backgroundOpacity);

                    var tempPath = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"legacy_map_{Guid.NewGuid()}.svg");
                    File.WriteAllText(tempPath, processedSvg);
                    MapSvg.Source = new Uri(tempPath, UriKind.Absolute);
                }
                else
                {
                    MapSvg.Source = new Uri(imagePath, UriKind.Absolute);
                }

                MapSvg.Width = config.ImageWidth;
                MapSvg.Height = config.ImageHeight;
                MapCanvas.Width = config.ImageWidth;
                MapCanvas.Height = config.ImageHeight;
                Canvas.SetLeft(MapSvg, 0);
                Canvas.SetTop(MapSvg, 0);
            }
            else
            {
                // 비트맵 이미지 로드 (PNG, JPG 등)
                MapSvg.Visibility = Visibility.Collapsed;
                MapImage.Visibility = Visibility.Visible;

                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.UriSource = new Uri(imagePath, UriKind.Absolute);
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.EndInit();

                MapImage.Source = bitmap;
                MapCanvas.Width = bitmap.PixelWidth;
                MapCanvas.Height = bitmap.PixelHeight;

                // 이미지는 (0,0)에 위치
                Canvas.SetLeft(MapImage, 0);
                Canvas.SetTop(MapImage, 0);
            }

            ShowNoMapPanel(false);

            // 맵을 화면 중앙에 배치 (층 변경 시에는 위치 유지)
            if (centerView)
            {
                CenterMapInView();
            }
        }
        catch
        {
            ShowNoMapPanel(true);
        }
    }

    private void CenterMapInView()
    {
        // 뷰어 영역의 크기 가져오기
        var viewerWidth = MapViewerGrid.ActualWidth;
        var viewerHeight = MapViewerGrid.ActualHeight;

        // 맵 크기 가져오기
        var mapWidth = MapCanvas.Width;
        var mapHeight = MapCanvas.Height;

        // 뷰어가 아직 렌더링되지 않은 경우 Loaded 이벤트에서 다시 호출.
        // 알려진 한계(2026-07-24 딥 리뷰에서 검토 후 수용): 이 지연 재호출은 취소되지
        // 않으므로, 큐에 있는 동안 설정된 팬을 나중에 덮어쓸 수 있다 (좁은 경합 —
        // 최초 로드 중 레이드 시작 + 자동 센터링 + 그 사이 위치 갱신이 겹쳐야 발생).
        // 복원/층 전환 경로는 centerView: false로 이 경로 자체를 우회한다.
        if (viewerWidth <= 0 || viewerHeight <= 0)
        {
            Dispatcher.BeginInvoke(new Action(CenterMapInView), System.Windows.Threading.DispatcherPriority.Loaded);
            return;
        }

        // 줌 레벨을 고려하여 중앙 위치 계산
        var scaledMapWidth = mapWidth * _zoomLevel;
        var scaledMapHeight = mapHeight * _zoomLevel;

        // 맵을 뷰어 중앙에 배치하기 위한 이동량 계산
        var translateX = (viewerWidth - scaledMapWidth) / 2;
        var translateY = (viewerHeight - scaledMapHeight) / 2;

        MapTranslate.X = translateX;
        MapTranslate.Y = translateY;
    }

    private void ShowNoMapPanel(bool show)
    {
        NoMapPanel.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        // 맵이 없을 때는 둘 다 숨김, 있을 때는 LoadMapImage에서 관리
        if (show)
        {
            MapImage.Visibility = Visibility.Collapsed;
            MapSvg.Visibility = Visibility.Collapsed;
        }
    }

    private void LoadCurrentMapSettings()
    {
        // 설정 패널에서 맵 관련 설정이 제거되어 더 이상 필요하지 않음
    }

    private void UpdateMarkerPosition(ScreenPosition position)
    {
        // 현재 선택된 맵과 다른 경우 맵 전환
        if (!string.Equals(_currentMapKey, position.MapKey, StringComparison.OrdinalIgnoreCase))
        {
            // 맵 선택 변경
            var mapIndex = FindComboIndexByTag(CmbMapSelect, position.MapKey);
            if (mapIndex >= 0)
            {
                CmbMapSelect.SelectedIndex = mapIndex;
            }
        }

        var showDirection = (_trackerService?.Settings.ShowDirection ?? true) && position.Angle.HasValue;

        if (showDirection)
        {
            PlayerMarker.Visibility = Visibility.Visible;
            PlayerDot.Visibility = Visibility.Collapsed;

            // 마커 위치 설정 (Canvas 중심 기준)
            MarkerTranslation.X = position.X;
            MarkerTranslation.Y = position.Y;

            // 방향 화살표 회전 (화살표만 회전, 중심 원은 고정)
            var angle = position.Angle ?? 0;

            // The Lab 맵은 방향을 왼쪽으로 90도 회전
            if (string.Equals(_currentMapKey, "Labs", StringComparison.OrdinalIgnoreCase))
            {
                angle -= 90;
            }
            // Factory 맵은 방향을 오른쪽으로 90도 회전
            else if (string.Equals(_currentMapKey, "Factory", StringComparison.OrdinalIgnoreCase))
            {
                angle += 90;
            }

            MarkerRotation.Angle = angle;
        }
        else
        {
            PlayerMarker.Visibility = Visibility.Collapsed;
            PlayerDot.Visibility = Visibility.Visible;

            // 원형 마커 위치 (Canvas 중심 기준)
            DotTranslation.X = position.X;
            DotTranslation.Y = position.Y;
        }
    }

    private void UpdateTrailPath()
    {
        if (_trackerService == null) return;
        if (!_trackerService.Settings.ShowTrail) return;

        TrailPath.Points.Clear();
        foreach (var pos in _trackerService.TrailPositions)
        {
            TrailPath.Points.Add(new Point(pos.X, pos.Y));
        }
    }

    private void UpdateCoordinatesDisplay(ScreenPosition position)
    {
        var orig = position.OriginalPosition;
        if (orig != null)
        {
            var angleStr = orig.Angle.HasValue ? $", Angle: {orig.Angle:F1}°" : "";
            TxtCoordinates.Text = $"Map: {orig.MapName}, X: {orig.X:F2}, Y: {orig.Y:F2}{angleStr}";
        }
        else
        {
            TxtCoordinates.Text = $"X: {position.X:F0}, Y: {position.Y:F0}";
        }

        TxtLastUpdateTime.Text = DateTime.Now.ToString("HH:mm:ss");
    }

    private void UpdateMarkerSize(int size)
    {
        // 퀘스트 마커 크기 설정 저장
        if (_trackerService != null)
        {
            _trackerService.Settings.MarkerSize = size;
            _trackerService.SaveSettings();
            // 퀘스트 마커 새로고침
            RefreshQuestMarkers();
        }
    }

    private void UpdatePlayerMarkerSize(int size)
    {
        // 기본 크기(16)를 기준으로 스케일 계산
        var baseScale = size / 16.0;

        // 맵별 마커 스케일 적용
        var mapConfig = _trackerService?.GetMapConfig(_currentMapKey ?? "");
        var mapScale = mapConfig?.MarkerScale ?? 1.0;

        var scale = baseScale * mapScale;

        // PlayerMarker와 PlayerDot에 스케일 적용
        MarkerScale.ScaleX = scale;
        MarkerScale.ScaleY = scale;
        DotScale.ScaleX = scale;
        DotScale.ScaleY = scale;

        // 설정 저장
        if (_trackerService != null)
        {
            _trackerService.Settings.PlayerMarkerSize = size;
            _trackerService.SaveSettings();
        }
    }

    private void UpdateMarkerVisibility()
    {
        if (_trackerService == null) return;
        var current = _trackerService.CurrentPosition;
        if (current == null)
        {
            PlayerMarker.Visibility = Visibility.Collapsed;
            PlayerDot.Visibility = Visibility.Collapsed;
            return;
        }

        var showDirection = _trackerService.Settings.ShowDirection && current.Angle.HasValue;
        PlayerMarker.Visibility = showDirection ? Visibility.Visible : Visibility.Collapsed;
        PlayerDot.Visibility = showDirection ? Visibility.Collapsed : Visibility.Visible;
    }

    private void SetZoom(double zoom)
    {
        // 줌 범위 제한
        _zoomLevel = Math.Clamp(zoom, MinZoom, MaxZoom);
        MapScale.ScaleX = _zoomLevel;
        MapScale.ScaleY = _zoomLevel;

        // 콤보박스 텍스트 업데이트 (이벤트 트리거 방지)
        CmbZoomLevel.SelectionChanged -= CmbZoomLevel_SelectionChanged;
        CmbZoomLevel.Text = $"{_zoomLevel * 100:F0}%";
        CmbZoomLevel.SelectionChanged += CmbZoomLevel_SelectionChanged;

        // 마커들의 역스케일 업데이트 (고정 크기 유지)
        UpdateMarkerScales();
    }

    /// <summary>
    /// 모든 마커의 역스케일을 현재 줌 레벨에 맞게 업데이트합니다.
    /// </summary>
    private void UpdateMarkerScales()
    {
        var inverseScale = 1.0 / _zoomLevel;

        // 컴포넌트를 통해 퀘스트 마커 스케일 업데이트
        if (_questMarkerManager != null)
        {
            _questMarkerManager.SetZoomLevel(_zoomLevel);
            _questMarkerManager.UpdateMarkerScales();
        }

        // 컴포넌트를 통해 탈출구 마커 스케일 업데이트
        if (_extractMarkerManager != null)
        {
            _extractMarkerManager.SetZoomLevel(_zoomLevel);
            _extractMarkerManager.UpdateMarkerScales();
        }

        // 컴포넌트를 통해 Map Markers 스케일 업데이트
        if (_mapMarkersManager != null)
        {
            _mapMarkersManager.SetZoomLevel(_zoomLevel);
            _mapMarkersManager.UpdateMarkerScales();
        }

        // 플레이어 마커 업데이트
        UpdatePlayerMarkerScale(inverseScale);

        // Trail 두께 업데이트 (줌 레벨에 상관없이 일정한 두께 유지)
        UpdateTrailStrokeThickness(inverseScale);
    }

    /// <summary>
    /// Trail의 두께를 줌 레벨에 맞게 업데이트합니다 (고정 크기 유지).
    /// </summary>
    private void UpdateTrailStrokeThickness(double inverseScale)
    {
        // 기본 두께 2에 역스케일 적용
        TrailPath.StrokeThickness = 2.0 * inverseScale;
    }

    /// <summary>
    /// 플레이어 마커의 역스케일을 업데이트합니다.
    /// </summary>
    private void UpdatePlayerMarkerScale(double inverseScale)
    {
        if (MarkerScale != null)
        {
            MarkerScale.ScaleX = inverseScale;
            MarkerScale.ScaleY = inverseScale;
        }
        if (DotScale != null)
        {
            DotScale.ScaleX = inverseScale;
            DotScale.ScaleY = inverseScale;
        }
    }

    /// <summary>
    /// SVG 파일을 전처리(CSS 클래스→인라인 스타일 변환) 후 BitmapSource로 변환합니다.
    /// </summary>
    private BitmapSource? ConvertSvgToPngWithPreprocessing(string svgPath, int width, int height)
    {
        return ConvertSvgToPngWithPreprocessing(svgPath, width, height, null, null);
    }

    /// <summary>
    /// SVG 파일을 전처리(CSS 클래스→인라인 스타일 변환 + 층 필터링) 후 BitmapSource로 변환합니다.
    /// </summary>
    /// <param name="svgPath">SVG 파일 경로</param>
    /// <param name="width">출력 너비</param>
    /// <param name="height">출력 높이</param>
    /// <param name="visibleFloors">표시할 층 ID 목록. null이면 모든 층 표시.</param>
    /// <param name="allFloors">맵에 정의된 모든 층 ID 목록.</param>
    /// <param name="backgroundFloorId">배경으로 반투명하게 표시할 층의 ID (예: "main"). null이면 배경 층 없음.</param>
    /// <param name="backgroundOpacity">배경 층의 투명도 (0.0 ~ 1.0). 기본값 0.3</param>
    private BitmapSource? ConvertSvgToPngWithPreprocessing(
        string svgPath,
        int width,
        int height,
        IEnumerable<string>? visibleFloors,
        IEnumerable<string>? allFloors,
        string? backgroundFloorId = null,
        double backgroundOpacity = 0.3)
    {
        try
        {
            // 1. SVG 전처리: CSS 클래스를 인라인 스타일로 변환 + 층 필터링
            var preprocessor = new SvgStylePreprocessor();
            var processedSvg = preprocessor.ProcessSvgFile(svgPath, visibleFloors, allFloors, backgroundFloorId, backgroundOpacity);

            // 2. 전처리된 SVG를 렌더링
            return RenderSvgContent(processedSvg, width, height);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// SVG 콘텐츠 문자열을 BitmapSource로 렌더링합니다.
    /// width, height로 확대 렌더링하여 고해상도 출력을 지원합니다.
    /// </summary>
    private BitmapSource? RenderSvgContent(string svgContent, int width, int height)
    {
        try
        {
            var settings = new WpfDrawingSettings
            {
                IncludeRuntime = true,
                TextAsGeometry = false,
                OptimizePath = true,
                CultureInfo = CultureInfo.InvariantCulture,
                EnsureViewboxSize = false,
                EnsureViewboxPosition = false,
                IgnoreRootViewbox = false
            };

            // 문자열에서 SVG 읽기
            DrawingGroup? drawing;
            using (var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(svgContent)))
            {
                var converter = new FileSvgReader(settings);
                drawing = converter.Read(stream);
            }

            if (drawing == null)
                return null;

            var bounds = drawing.Bounds;

            // 스케일 계산: 지정된 width/height로 확대
            var scaleX = width / bounds.Width;
            var scaleY = height / bounds.Height;

            // DrawingVisual로 렌더링 - 스케일 적용하여 확대 렌더링
            var drawingVisual = new DrawingVisual();
            using (var drawingContext = drawingVisual.RenderOpen())
            {
                // 원점 이동 후 스케일 적용
                var transformGroup = new TransformGroup();
                transformGroup.Children.Add(new TranslateTransform(-bounds.X, -bounds.Y));
                transformGroup.Children.Add(new ScaleTransform(scaleX, scaleY));

                drawingContext.PushTransform(transformGroup);
                drawingContext.DrawDrawing(drawing);
                drawingContext.Pop();
            }

            // RenderTargetBitmap으로 변환 - 지정된 크기로 렌더링
            var renderTarget = new RenderTargetBitmap(
                width,
                height,
                96,
                96,
                PixelFormats.Pbgra32);

            renderTarget.Render(drawingVisual);
            renderTarget.Freeze();

            return renderTarget;
        }
        catch
        {
            return null;
        }
    }

    #endregion

    #region 퀘스트 목표 마커

    /// <summary>Loads the data only. The caller refreshes the markers.</summary>
    private async Task LoadQuestObjectivesAsync()
    {
        try
        {
            TxtStatus.Text = "Loading quest objectives...";

            await _objectiveService.EnsureLoadedAsync(msg =>
            {
                Dispatcher.Invoke(() => TxtStatus.Text = msg);
            });

            var count = _objectiveService.AllObjectives.Count;
            TxtStatus.Text = $"Loaded {count} quest objectives";
        }
        catch (Exception ex)
        {
            TxtStatus.Text = $"Error loading objectives: {ex.Message}";
        }
    }

    private void OnQuestProgressChanged(object? sender, EventArgs e)
    {
        Dispatcher.Invoke(RefreshMapQuests);
    }

    private void OnObjectiveProgressChanged(object? sender, ObjectiveProgressChangedEventArgs e)
    {
        Dispatcher.Invoke(RefreshMapQuests);
    }

    /// <summary>
    /// The profile values that decide a quest's status, as in QuestListPage. The map shows the
    /// objectives of Active quests, so each of them can change what is on it.
    /// </summary>
    private void SubscribeProfileSettings()
    {
        var settings = SettingsService.Instance;
        settings.HasEodEditionChanged += OnProfileSettingChanged;
        settings.HasUnheardEditionChanged += OnProfileSettingChanged;
        settings.PrestigeLevelChanged += OnProfileSettingChanged;
        settings.DspDecodeCountChanged += OnProfileSettingChanged;
        settings.PlayerLevelChanged += OnProfileSettingChanged;
        settings.ScavRepChanged += OnProfileSettingChanged;
        settings.PlayerFactionChanged += OnProfileSettingChanged;
        settings.TraderLoyaltyChanged += OnProfileSettingChanged;
    }

    /// <summary>Mirror of <see cref="SubscribeProfileSettings"/>. Keep the lists in sync.</summary>
    private void UnsubscribeProfileSettings()
    {
        var settings = SettingsService.Instance;
        settings.HasEodEditionChanged -= OnProfileSettingChanged;
        settings.HasUnheardEditionChanged -= OnProfileSettingChanged;
        settings.PrestigeLevelChanged -= OnProfileSettingChanged;
        settings.DspDecodeCountChanged -= OnProfileSettingChanged;
        settings.PlayerLevelChanged -= OnProfileSettingChanged;
        settings.ScavRepChanged -= OnProfileSettingChanged;
        settings.PlayerFactionChanged -= OnProfileSettingChanged;
        settings.TraderLoyaltyChanged -= OnProfileSettingChanged;
    }

    private void OnProfileSettingChanged<T>(object? sender, T e) => _mapQuestsRefresh.Request();

    private void OnQuestDataRefreshed(object? sender, EventArgs e) => _mapQuestsRefresh.Request();

    /// <summary>
    /// The scheduled refresh can run after the user has left the tab. A hidden page does no work:
    /// the way back in rebuilds the markers and the drawer.
    /// </summary>
    private void RefreshMapQuestsIfLoaded()
    {
        if (IsLoaded) RefreshMapQuests();
    }

    private void ChkShowQuestMarkers_Changed(object sender, RoutedEventArgs e)
    {
        _showQuestMarkers = ChkShowQuestMarkers?.IsChecked ?? true;
        if (QuestMarkersContainer != null)
        {
            QuestMarkersContainer.Visibility = _showQuestMarkers ? Visibility.Visible : Visibility.Collapsed;
        }

        // DB에 저장
        SettingsService.Instance.MapShowQuests = _showQuestMarkers;

        // The markers were not drawn while the switch was off, and the map can have changed since
        RefreshMapQuests();

        // 오버레이 맵도 새로고침
        OverlayMiniMapService.Instance.RefreshMap();
    }

    /// <summary>
    /// Refreshes everything on the page that the quests of the map decide: the markers, then the
    /// drawer if it is open. The order matters, because the drawer reads the objectives that the
    /// markers collected.
    /// <para>
    /// The drawer keeps its scroll position. A caller that acts for the user, on a click or on the
    /// return to the tab, also calls <see cref="ScrollDrawerToSelectedObjective"/>.
    /// </para>
    /// </summary>
    private void RefreshMapQuests()
    {
        RefreshQuestMarkers();

        if (QuestDrawerPanel?.Visibility == Visibility.Visible)
        {
            RefreshQuestDrawer();
        }
    }

    /// <summary>
    /// The sections that the map shows. The stored selection does nothing with a database that
    /// publishes no sections, and stays for later.
    /// </summary>
    private static IReadOnlySet<LoyaltySection> AppliedSections
        => MapSectionFilter.AppliedSelection(
            MapSettings.Instance.SelectedSections, QuestDbService.Instance.HasLoyaltySections);

    /// <summary>
    /// Checked and Unchecked rather than Click: a screen reader toggles the chip without a click.
    /// The chip also changes when a refresh writes the selection into it, and then it already
    /// agrees with the selection.
    /// </summary>
    private void SectionChip_Toggled(object sender, RoutedEventArgs e)
    {
        if (sender is ToggleButton { DataContext: MapSectionChip chip } button && button.IsChecked != chip.IsSelected)
            ToggleSection(chip.Section);
    }

    private void SectionOffer_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is MapSectionOffer offer) ToggleSection(offer.Section);
    }

    private void ToggleSection(LoyaltySection section)
    {
        MapSettings.Instance.SelectedSections = MapSectionFilter.Toggled(AppliedSections, section);
        RefreshMapQuests();
        ScrollDrawerToSelectedObjective();
    }

    private void RefreshQuestMarkers()
    {
        // 컴포넌트를 사용하여 마커 새로고침
        if (_questMarkerManager == null) return;

        // 컴포넌트 상태 동기화 (맵/층/줌 정보 필수!)
        _questMarkerManager.SetCurrentMap(_currentMapKey);
        _questMarkerManager.SetCurrentFloor(_currentFloorId);
        _questMarkerManager.SetZoomLevel(_zoomLevel);
        _questMarkerManager.SetShowQuestMarkers(_showQuestMarkers);
        _questMarkerManager.SetQuestMarkerStyle(_questMarkerStyle);
        _questMarkerManager.SetQuestNameTextSize(_questNameTextSize);
        _questMarkerManager.SetHideCompletedObjectives(_hideCompletedObjectives);
        _questMarkerManager.SetSelectedSections(AppliedSections);

        // 마커 새로고침
        _questMarkerManager.RefreshMarkers();

        // 컴포넌트에서 계산된 현재 맵 목표를 동기화 (Drawer 표시용)
        _currentMapObjectives = _questMarkerManager.GetCurrentMapObjectives();
    }

    /// <summary>
    /// Area 마커용 태그 클래스
    /// </summary>
    private class AreaMarkerTag
    {
        public TaskObjectiveWithLocation? Objective { get; set; }
        public bool IsArea { get; set; }
    }

    /// <summary>
    /// 마커의 Tag에서 TaskObjectiveWithLocation을 추출합니다.
    /// </summary>
    private static TaskObjectiveWithLocation? GetObjectiveFromTag(object? tag)
    {
        return tag switch
        {
            TaskObjectiveWithLocation obj => obj,
            AreaMarkerTag areaTag => areaTag.Objective,
            _ => null
        };
    }

    /// <summary>
    /// 마커의 실제 화면 위치를 반환합니다.
    /// Area 마커의 경우 내부 centerCanvas의 위치를 반환합니다.
    /// </summary>
    private static (double X, double Y) GetMarkerPosition(Canvas markerCanvas)
    {
        // Area 마커인 경우 centerCanvas의 위치 반환
        if (markerCanvas.Tag is AreaMarkerTag)
        {
            foreach (var child in markerCanvas.Children)
            {
                if (child is Canvas centerCanvas && centerCanvas.Tag is TaskObjectiveWithLocation)
                {
                    return (Canvas.GetLeft(centerCanvas), Canvas.GetTop(centerCanvas));
                }
            }
        }

        // 일반 마커의 경우 canvas 자체의 위치 반환
        return (Canvas.GetLeft(markerCanvas), Canvas.GetTop(markerCanvas));
    }

    /// <summary>
    /// 마커의 텍스트를 숨깁니다.
    /// Area 마커의 경우 내부 centerCanvas의 텍스트도 처리합니다.
    /// </summary>
    private static void HideMarkerText(Canvas markerCanvas)
    {
        SetMarkerTextVisibility(markerCanvas, Visibility.Collapsed);
    }

    /// <summary>
    /// 마커의 텍스트를 표시합니다.
    /// Area 마커의 경우 내부 centerCanvas의 텍스트도 처리합니다.
    /// </summary>
    private static void ShowMarkerText(Canvas markerCanvas)
    {
        SetMarkerTextVisibility(markerCanvas, Visibility.Visible);
    }

    /// <summary>
    /// 마커의 텍스트 가시성을 설정합니다.
    /// Area 마커의 경우 내부 centerCanvas의 텍스트도 처리합니다.
    /// </summary>
    private static void SetMarkerTextVisibility(Canvas markerCanvas, Visibility visibility)
    {
        // Area 마커인 경우 centerCanvas 내부 검사
        Canvas targetCanvas = markerCanvas;
        if (markerCanvas.Tag is AreaMarkerTag)
        {
            foreach (var child in markerCanvas.Children)
            {
                if (child is Canvas centerCanvas && centerCanvas.Tag is TaskObjectiveWithLocation)
                {
                    targetCanvas = centerCanvas;
                    break;
                }
            }
        }

        foreach (var child in targetCanvas.Children)
        {
            // 새 방식: StackPanel (퀘스트명 + 층 배지)
            if (child is StackPanel stackPanel)
            {
                stackPanel.Visibility = visibility;
            }
            // 이전 방식 호환: 직접 Border
            else if (child is Border border && border.Tag is TaskObjectiveWithLocation)
            {
                border.Visibility = visibility;
            }
        }
    }

    /// <summary>
    /// Objective의 층으로 맵 층을 변경합니다.
    /// </summary>
    private void SelectFloorForObjective(TaskObjectiveWithLocation objective)
    {
        // 다층 맵이 아니면 무시
        if (CmbFloorSelect.Visibility != Visibility.Visible)
            return;

        // 현재 맵에 있는 위치에서 FloorId 가져오기 (없으면 첫 번째 위치)
        var currentMap = string.IsNullOrEmpty(_currentMapKey) ? null : _trackerService?.GetMapConfig(_currentMapKey);
        var location = currentMap == null
            ? null
            : objective.Locations.FirstOrDefault(l => MapObjectives.IsOnMap(l, currentMap));

        if (location == null)
            location = objective.Locations.FirstOrDefault();

        if (location == null || string.IsNullOrEmpty(location.FloorId))
            return;

        // 현재 층과 같으면 무시
        if (string.Equals(_currentFloorId, location.FloorId, StringComparison.OrdinalIgnoreCase))
            return;

        // 층 콤보박스에서 해당 층 찾아서 선택
        var floorIndex = FindComboIndexByTag(CmbFloorSelect, location.FloorId);
        if (floorIndex >= 0)
        {
            CmbFloorSelect.SelectedIndex = floorIndex;
        }
    }

    #endregion

    #region 퀘스트 Drawer

    private void ShowQuestDrawer(TaskObjectiveWithLocation? selectedObjective = null)
    {
        // 선택 상태 저장 - ObjectiveId로 매칭하여 현재 _currentMapObjectives에서 찾기
        if (selectedObjective != null)
        {
            var matchingObjective = _currentMapObjectives.FirstOrDefault(o => o.ObjectiveId == selectedObjective.ObjectiveId);
            _selectedObjective = matchingObjective ?? selectedObjective;
        }
        else
        {
            _selectedObjective = null;
        }

        // 맵의 마커 하이라이트 업데이트 (컴포넌트에 위임)
        _questMarkerManager?.SetSelectedObjective(_selectedObjective);

        // Drawer 열기 (리사이즈 가능)
        QuestDrawerColumn.Width = new GridLength(320);
        QuestDrawerColumn.MinWidth = 250;
        QuestDrawerPanel.Visibility = Visibility.Visible;
        DrawerSplitter.Visibility = Visibility.Visible;

        // RefreshQuestDrawer()의 로직을 사용하여 다중 위치 지원
        RefreshQuestDrawer();
        ScrollDrawerToSelectedObjective();

        // 선택된 목표가 있으면 해당 위치로 맵 이동
        if (_selectedObjective != null)
        {
            CenterOnObjective(_selectedObjective);
        }
    }

    private void BtnCloseQuestDrawer_Click(object sender, RoutedEventArgs e)
    {
        CloseQuestDrawer();
    }

    private void BtnToggleDrawer_Click(object sender, RoutedEventArgs e)
    {
        if (QuestDrawerPanel.Visibility == Visibility.Visible)
        {
            CloseQuestDrawer();
        }
        else
        {
            OpenQuestDrawer();
        }
    }

    private void OpenQuestDrawer()
    {
        QuestDrawerColumn.Width = new GridLength(320);
        QuestDrawerColumn.MinWidth = 250;
        QuestDrawerPanel.Visibility = Visibility.Visible;
        DrawerSplitter.Visibility = Visibility.Visible;
        TxtDrawerToggleIcon.Text = "<<";

        // Drawer 내용 새로고침
        RefreshQuestDrawer();
        ScrollDrawerToSelectedObjective();
    }

    private void CloseQuestDrawer()
    {
        // 선택 상태 초기화
        _selectedObjective = null;
        _questMarkerManager?.SetSelectedObjective(null);

        QuestDrawerColumn.Width = new GridLength(0);
        QuestDrawerColumn.MinWidth = 0;
        QuestDrawerPanel.Visibility = Visibility.Collapsed;
        DrawerSplitter.Visibility = Visibility.Collapsed;
        TxtDrawerToggleIcon.Text = ">>";
    }

    private void QuestObjectiveItem_Click(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement element &&
            element.DataContext is QuestObjectiveViewModel vm)
        {
            // 선택 상태 업데이트 - _currentMapObjectives에서 매칭되는 객체 찾기
            _selectedObjective = _currentMapObjectives.FirstOrDefault(o => o.ObjectiveId == vm.Objective.ObjectiveId) ?? vm.Objective;

            // 해당 Objective의 층으로 변경
            SelectFloorForObjective(_selectedObjective);

            // 마커 하이라이트 업데이트 (컴포넌트에 위임)
            _questMarkerManager?.SetSelectedObjective(_selectedObjective);

            // 사이드바 리스트 업데이트 (선택 상태 반영) - RefreshQuestDrawer()를 호출하여 그룹화 상태 유지
            RefreshQuestDrawer();
            ScrollDrawerToSelectedObjective();

            // 해당 마커 위치로 맵 이동
            CenterOnObjective(_selectedObjective);
        }
    }

    private void WikiLinkButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button button && button.Tag is string wikiLink && !string.IsNullOrEmpty(wikiLink))
        {
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                {
                    FileName = wikiLink,
                    UseShellExecute = true
                });
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Failed to open wiki link: {ex.Message}");
            }
        }
    }

    private void CenterOnObjective(TaskObjectiveWithLocation objective)
    {
        if (string.IsNullOrEmpty(_currentMapKey)) return;

        var config = _trackerService?.GetMapConfig(_currentMapKey);
        if (config == null) return;

        // 현재 맵과 층에 맞는 위치 찾기
        var location = objective.Locations.FirstOrDefault(l =>
            MapObjectives.IsOnMap(l, config) &&
            (string.IsNullOrEmpty(_currentFloorId) || string.IsNullOrEmpty(l.FloorId) ||
             string.Equals(_currentFloorId, l.FloorId, StringComparison.OrdinalIgnoreCase)));

        // 현재 층에서 못 찾으면 같은 맵의 아무 위치나 찾기
        if (location == null)
        {
            location = objective.Locations.FirstOrDefault(l => MapObjectives.IsOnMap(l, config));
        }

        if (location == null) return;

        // TarkovDBEditor 방식: config.GameToScreenForPlayer 사용
        // QuestObjectiveLocation: X = game X, Y = game Z (수평면), Z = game Y (높이)
        var (screenX, screenY) = config.GameToScreenForPlayer(location.X, location.Y);

        // 맵 중심으로 이동 (현재 줌 레벨 고려)
        var viewerWidth = MapViewerGrid.ActualWidth;
        var viewerHeight = MapViewerGrid.ActualHeight;

        // 화면 중심을 마커 위치로 이동
        MapTranslate.X = viewerWidth / 2 - screenX * _zoomLevel;
        MapTranslate.Y = viewerHeight / 2 - screenY * _zoomLevel;
    }

    #endregion

    #region 탈출구 마커

    private async Task LoadExtractsAsync()
    {
        try
        {
            TxtStatus.Text = "Loading extract data...";

            await _extractService.EnsureLoadedAsync(msg =>
            {
                Dispatcher.Invoke(() => TxtStatus.Text = msg);
            });

            var count = _extractService.AllExtracts.Count;
            TxtStatus.Text = $"Loaded {count} extracts";

            if (!string.IsNullOrEmpty(_currentMapKey))
            {
                RefreshExtractMarkers();
            }
        }
        catch (Exception ex)
        {
            TxtStatus.Text = $"Error loading extracts: {ex.Message}";
        }
    }

    private void RefreshExtractMarkers()
    {
        // 컴포넌트를 사용하여 마커 새로고침
        if (_extractMarkerManager == null) return;

        // 컴포넌트 상태 동기화 (맵/층/줌 정보 필수!)
        _extractMarkerManager.SetCurrentMap(_currentMapKey);
        _extractMarkerManager.SetCurrentFloor(_currentFloorId);
        _extractMarkerManager.SetZoomLevel(_zoomLevel);
        _extractMarkerManager.SetShowExtractMarkers(_showExtractMarkers);
        _extractMarkerManager.SetShowPmcExtracts(_showPmcExtracts);
        _extractMarkerManager.SetShowScavExtracts(_showScavExtracts);
        _extractMarkerManager.SetShowTransitExtracts(_showTransitExtracts);
        _extractMarkerManager.SetExtractNameTextSize(_extractNameTextSize);

        // 마커 새로고침
        _extractMarkerManager.RefreshMarkers();
    }

    #endregion

    #region Map Markers (PMC Spawn, Sniper Scav, Rogue, Cultist, Boss, Lever)

    private async Task LoadMapMarkersAsync()
    {
        try
        {
            TxtStatus.Text = "Loading map markers...";

            await MapMarkerDbService.Instance.LoadMarkersAsync();

            var count = MapMarkerDbService.Instance.MarkerCount;
            TxtStatus.Text = $"Loaded {count} map markers";

            if (!string.IsNullOrEmpty(_currentMapKey))
            {
                RefreshMapMarkers();
            }
        }
        catch (Exception ex)
        {
            TxtStatus.Text = $"Error loading map markers: {ex.Message}";
        }
    }

    #endregion

    #region Floor Helpers

    /// <summary>
    /// 마커가 현재 선택된 층에 있는지 확인합니다.
    /// </summary>
    /// <param name="markerFloorId">마커의 FloorId</param>
    /// <returns>현재 층에 있으면 true, 다른 층이면 false</returns>
    private bool IsMarkerOnCurrentFloor(string? markerFloorId)
    {
        // 단일 층 맵이거나 층 선택이 없는 경우: 모든 마커를 현재 층으로 간주
        if (string.IsNullOrEmpty(_currentFloorId))
            return true;

        // 마커에 층 정보가 없는 경우: 기본 층(main)으로 간주
        if (string.IsNullOrEmpty(markerFloorId))
        {
            // 현재 선택된 층이 main이면 표시, 아니면 다른 층으로 처리
            return string.Equals(_currentFloorId, "main", StringComparison.OrdinalIgnoreCase);
        }

        // 층 ID 비교 (대소문자 무시)
        return string.Equals(_currentFloorId, markerFloorId, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// 층 정보를 가져옵니다 (화살표 방향, 짧은 표시 문자, 색상).
    /// </summary>
    /// <param name="markerFloorId">마커의 FloorId</param>
    /// <returns>(화살표, 층 표시, 색상) - 현재 층이면 null 반환</returns>
    private (string arrow, string floorText, Color color)? GetFloorIndicator(string? markerFloorId)
    {
        if (string.IsNullOrEmpty(_currentMapKey) || string.IsNullOrEmpty(_currentFloorId))
            return null;

        var config = _trackerService?.GetMapConfig(_currentMapKey);
        if (config?.Floors == null || config.Floors.Count == 0)
            return null;

        // 현재 층의 Order 가져오기
        var currentFloor = config.Floors.FirstOrDefault(f =>
            string.Equals(f.LayerId, _currentFloorId, StringComparison.OrdinalIgnoreCase));
        var currentOrder = currentFloor?.Order ?? 0;

        // 마커 층의 Order 가져오기 (FloorId가 없으면 main으로 간주)
        var effectiveFloorId = string.IsNullOrEmpty(markerFloorId) ? "main" : markerFloorId;
        var markerFloor = config.Floors.FirstOrDefault(f =>
            string.Equals(f.LayerId, effectiveFloorId, StringComparison.OrdinalIgnoreCase));
        var markerOrder = markerFloor?.Order ?? 0;

        // 같은 층이면 표시 안함
        if (currentOrder == markerOrder)
            return null;

        // 화살표 방향 결정 (마커가 현재 층보다 위에 있으면 ↑, 아래면 ↓)
        var isAbove = markerOrder > currentOrder;
        var arrow = isAbove ? "↑" : "↓";

        // 색상 결정 (위: 하늘색, 아래: 주황색)
        var color = isAbove
            ? Color.FromRgb(100, 181, 246)  // Light Blue
            : Color.FromRgb(255, 167, 38);  // Orange

        // 층 표시 문자 결정 (B: 지하, G: 기본층, 2/3: 2층/3층)
        string floorText;
        if (markerOrder < 0)
        {
            floorText = "B";
        }
        else if (markerOrder == 0)
        {
            floorText = "G";
        }
        else
        {
            floorText = (markerOrder + 1).ToString(); // Order 1 = 2층
        }

        return (arrow, floorText, color);
    }

    private List<List<MapExtract>> GroupExtractsByPosition(List<MapExtract> extracts)
    {
        var groups = new List<List<MapExtract>>();
        var used = new HashSet<string>();

        foreach (var extract in extracts)
        {
            if (used.Contains(extract.Id)) continue;

            var group = new List<MapExtract> { extract };
            used.Add(extract.Id);

            // 같은 위치(근접)의 다른 탈출구 찾기
            // 단, PMC+Scav 공용 탈출구만 그룹화 (같은 이름 또는 다른 진영이면서 매우 가까운 경우)
            foreach (var other in extracts)
            {
                if (used.Contains(other.Id)) continue;

                // 거리 계산
                var distance = Math.Sqrt(
                    Math.Pow(extract.X - other.X, 2) +
                    Math.Pow(extract.Z - other.Z, 2));

                // 그룹화 조건:
                // 1. 같은 이름이고 10유닛 이내 (PMC/Scav 공용 탈출구)
                // 2. 다른 진영이고 10유닛 이내 (PMC+Scav 겹치는 경우)
                var sameName = string.Equals(extract.Name, other.Name, StringComparison.OrdinalIgnoreCase);
                var differentFaction = extract.Faction != other.Faction;

                if (distance < 10 && (sameName || differentFaction))
                {
                    group.Add(other);
                    used.Add(other.Id);
                }
            }

            groups.Add(group);
        }

        return groups;
    }

    private (MapExtract extract, ExtractFaction faction) DetermineExtractDisplay(List<MapExtract> group)
    {
        if (group.Count == 1)
        {
            // Shared 탈출구는 PMC로 처리
            var faction = group[0].Faction == ExtractFaction.Shared ? ExtractFaction.Pmc : group[0].Faction;
            return (group[0], faction);
        }

        // PMC와 Scav 둘 다 있으면 PMC로 표시 (Shared도 PMC로 처리)
        var hasPmc = group.Any(e => e.Faction == ExtractFaction.Pmc || e.Faction == ExtractFaction.Shared);
        var hasScav = group.Any(e => e.Faction == ExtractFaction.Scav);

        if (hasPmc && hasScav)
        {
            // PMC 탈출구 정보를 기준으로, PMC로 표시
            var representative = group.FirstOrDefault(e => e.Faction == ExtractFaction.Pmc)
                ?? group.FirstOrDefault(e => e.Faction == ExtractFaction.Shared)
                ?? group[0];
            return (representative, ExtractFaction.Pmc);
        }

        // Shared는 PMC로 처리
        var resultFaction = group[0].Faction == ExtractFaction.Shared ? ExtractFaction.Pmc : group[0].Faction;
        return (group[0], resultFaction);
    }

    private bool ShouldShowExtract(ExtractFaction faction)
    {
        return faction switch
        {
            ExtractFaction.Pmc => _showPmcExtracts,
            ExtractFaction.Scav => _showScavExtracts,
            ExtractFaction.Shared => _showPmcExtracts, // Shared도 PMC 필터 사용
            ExtractFaction.Transit => _showTransitExtracts,
            _ => true
        };
    }

    #region Calibration Mode

    private void SaveCalibrationAndRefresh()
    {
        if (_trackerService == null) return;

        var config = _trackerService.GetMapConfig(_currentMapKey ?? "");
        if (config?.CalibrationPoints != null && config.CalibrationPoints.Count >= 3)
        {
            // 변환 행렬 재계산
            config.CalibratedTransform = _calibrationService.CalculateAffineTransform(config.CalibrationPoints);

            if (config.CalibratedTransform != null)
            {
                TxtStatus.Text = $"Calibration saved! ({config.CalibrationPoints.Count} points)";

                // 설정 저장
                _trackerService.SaveSettings();

                // 마커 새로고침
                RefreshExtractMarkers();
                RefreshQuestMarkers();
            }
            else
            {
                TxtStatus.Text = "Calibration calculation failed.";
            }
        }
        else
        {
            _trackerService.SaveSettings();
        }
    }

    private void SetupExtractMarkerForCalibration(FrameworkElement marker, MapExtract extract)
    {
        marker.Tag = extract;
        marker.Cursor = Cursors.SizeAll;
        marker.MouseLeftButtonDown += ExtractMarker_CalibrationMouseDown;
        marker.MouseMove += ExtractMarker_CalibrationMouseMove;
        marker.MouseLeftButtonUp += ExtractMarker_CalibrationMouseUp;
    }

    private void ExtractMarker_CalibrationMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (!_isCalibrationMode) return;
        if (sender is not FrameworkElement marker) return;

        _draggingExtractMarker = marker;
        _draggingExtract = marker.Tag as MapExtract;
        _extractDragStartPoint = e.GetPosition(ExtractMarkersContainer);
        _extractMarkerOriginalLeft = Canvas.GetLeft(marker);
        _extractMarkerOriginalTop = Canvas.GetTop(marker);

        marker.CaptureMouse();
        e.Handled = true;
    }

    private void ExtractMarker_CalibrationMouseMove(object sender, MouseEventArgs e)
    {
        if (!_isCalibrationMode || _draggingExtractMarker == null) return;

        var currentPoint = e.GetPosition(ExtractMarkersContainer);
        var deltaX = currentPoint.X - _extractDragStartPoint.X;
        var deltaY = currentPoint.Y - _extractDragStartPoint.Y;

        Canvas.SetLeft(_draggingExtractMarker, _extractMarkerOriginalLeft + deltaX);
        Canvas.SetTop(_draggingExtractMarker, _extractMarkerOriginalTop + deltaY);
    }

    private void ExtractMarker_CalibrationMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (!_isCalibrationMode || _draggingExtractMarker == null || _draggingExtract == null) return;

        _draggingExtractMarker.ReleaseMouseCapture();

        // 최종 위치 계산 (마커 중심 기준)
        var finalLeft = Canvas.GetLeft(_draggingExtractMarker);
        var finalTop = Canvas.GetTop(_draggingExtractMarker);

        // 마커 크기의 절반을 더해 중심점 계산
        var markerWidth = _draggingExtractMarker.ActualWidth > 0 ? _draggingExtractMarker.ActualWidth : 20;
        var markerHeight = _draggingExtractMarker.ActualHeight > 0 ? _draggingExtractMarker.ActualHeight : 20;
        var centerX = finalLeft + markerWidth / 2;
        var centerY = finalTop + markerHeight / 2;

        // 보정 포인트 추가
        var config = _trackerService?.GetMapConfig(_currentMapKey ?? "");
        if (config != null)
        {
            var calibrationPoint = new CalibrationPoint
            {
                Id = _draggingExtract.Id,
                Name = _draggingExtract.Name,
                GameX = _draggingExtract.X,
                GameZ = _draggingExtract.Z,
                ScreenX = centerX,
                ScreenY = centerY
            };

            var hasEnough = _calibrationService.AddCalibrationPoint(config, calibrationPoint);
            var pointCount = config.CalibrationPoints?.Count ?? 0;

            TxtStatus.Text = $"Calibration point set: {_draggingExtract.Name} ({pointCount} points)";
            if (pointCount >= 3)
            {
                TxtStatus.Text += " - Ready to apply!";
            }
            else
            {
                TxtStatus.Text += $" - Need {3 - pointCount} more points";
            }
        }

        _draggingExtractMarker = null;
        _draggingExtract = null;
        e.Handled = true;
    }

    #endregion

    private void ChkShowExtractMarkers_Changed(object sender, RoutedEventArgs e)
    {
        _showExtractMarkers = ChkShowExtractMarkers?.IsChecked ?? true;
        if (ExtractMarkersContainer != null)
        {
            ExtractMarkersContainer.Visibility = _showExtractMarkers ? Visibility.Visible : Visibility.Collapsed;
        }

        // DB에 저장
        SettingsService.Instance.MapShowExtracts = _showExtractMarkers;

        // 오버레이 맵도 새로고침
        OverlayMiniMapService.Instance.RefreshMap();
    }

    private void ChkExtractFilter_Changed(object sender, RoutedEventArgs e)
    {
        _showPmcExtracts = ChkShowPmcExtracts?.IsChecked ?? true;
        _showScavExtracts = ChkShowScavExtracts?.IsChecked ?? true;
        _showTransitExtracts = ChkShowTransitExtracts?.IsChecked ?? true;

        // DB에 저장
        var settingsService = SettingsService.Instance;
        settingsService.MapShowPmcExtracts = _showPmcExtracts;
        settingsService.MapShowScavExtracts = _showScavExtracts;
        settingsService.MapShowTransits = _showTransitExtracts;

        // 마커 새로고침
        RefreshExtractMarkers();

        // 오버레이 맵도 새로고침
        OverlayMiniMapService.Instance.RefreshMap();
    }

    private void SliderExtractTextSize_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (TxtExtractTextSize != null)
        {
            _extractNameTextSize = e.NewValue;
            TxtExtractTextSize.Text = e.NewValue.ToString("F0");

            // DB에 저장
            SettingsService.Instance.MapExtractNameSize = _extractNameTextSize;

            // 마커 새로고침
            if (_extractService.IsLoaded)
            {
                RefreshExtractMarkers();
            }
        }
    }

    private void MarkerColor_Click(object sender, MouseButtonEventArgs e)
    {
        if (sender is Border border && border.Tag is string objectiveType)
        {
            // Windows 색상 선택 대화상자 열기
            var colorDialog = new System.Windows.Forms.ColorDialog();

            // 현재 색상 설정
            if (border.Background is SolidColorBrush currentBrush)
            {
                var c = currentBrush.Color;
                colorDialog.Color = System.Drawing.Color.FromArgb(c.R, c.G, c.B);
            }

            if (colorDialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
            {
                var selectedColor = colorDialog.Color;
                var hexColor = $"#{selectedColor.R:X2}{selectedColor.G:X2}{selectedColor.B:X2}";

                // UI 업데이트
                border.Background = new SolidColorBrush(Color.FromRgb(selectedColor.R, selectedColor.G, selectedColor.B));

                // 설정 저장
                if (_trackerService != null)
                {
                    _trackerService.Settings.SetMarkerColor(objectiveType, hexColor);
                    _trackerService.SaveSettings();

                    // 마커 새로고침
                    RefreshQuestMarkers();
                }
            }
        }
    }

    private void BtnResetColors_Click(object sender, RoutedEventArgs e)
    {
        // 기본 색상으로 복원
        var defaultColors = new Dictionary<string, string>
        {
            { "visit", "#4CAF50" },
            { "mark", "#FF9800" },
            { "plantItem", "#9C27B0" },
            { "extract", "#2196F3" },
            { "findItem", "#FFEB3B" }
        };

        if (_trackerService != null)
        {
            _trackerService.Settings.MarkerColors = defaultColors;
            _trackerService.SaveSettings();
        }

        // UI 업데이트
        UpdateMarkerColorUI();

        // 마커 새로고침
        RefreshQuestMarkers();
    }

    private void UpdateMarkerColorUI()
    {
        if (_trackerService == null) return;
        var colors = _trackerService.Settings.MarkerColors;

        if (colors.TryGetValue("visit", out var visit))
            ColorVisit.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(visit));
        if (colors.TryGetValue("mark", out var mark))
            ColorMark.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(mark));
        if (colors.TryGetValue("plantItem", out var plant))
            ColorPlant.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(plant));
        if (colors.TryGetValue("extract", out var extract))
            ColorExtract.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(extract));
        if (colors.TryGetValue("findItem", out var find))
            ColorFind.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(find));
    }

    #endregion

    #region 퀘스트 목표 체크박스 이벤트

    private void ObjectiveCheckBox_Checked(object sender, RoutedEventArgs e)
    {
        if (sender is CheckBox checkBox && checkBox.Tag is TaskObjectiveWithLocation objective)
        {
            // ObjectiveId 기반 추적 + Quests 탭과 동기화를 위해 index도 함께 저장
            _progressService.SetObjectiveCompletedById(
                objective.ObjectiveId,
                true,
                objective.TaskNormalizedName,
                objective.ObjectiveIndex);
            // The progress event has already refreshed the markers and the drawer
            ScrollDrawerToSelectedObjective();
        }
    }

    private void ObjectiveCheckBox_Unchecked(object sender, RoutedEventArgs e)
    {
        if (sender is CheckBox checkBox && checkBox.Tag is TaskObjectiveWithLocation objective)
        {
            // ObjectiveId 기반 추적 + Quests 탭과 동기화를 위해 index도 함께 저장
            _progressService.SetObjectiveCompletedById(
                objective.ObjectiveId,
                false,
                objective.TaskNormalizedName,
                objective.ObjectiveIndex);
            // The progress event has already refreshed the markers and the drawer
            ScrollDrawerToSelectedObjective();
        }
    }

    private void ChkHideCompletedObjectives_Changed(object sender, RoutedEventArgs e)
    {
        _hideCompletedObjectives = ChkHideCompletedObjectives?.IsChecked ?? true;

        // 설정 저장 (SettingsService를 통해 DB에 저장)
        SettingsService.Instance.MapHideCompletedObjectives = _hideCompletedObjectives;

        // 마커와 Drawer 새로고침
        RefreshMapQuests();
        ScrollDrawerToSelectedObjective();

        // 오버레이 맵도 새로고침
        OverlayMiniMapService.Instance.RefreshMap();
    }

    private void RefreshQuestDrawer()
    {
        // UI 요소가 아직 초기화되지 않았으면 스킵
        if (QuestObjectivesList == null) return;

        var hasSections = QuestDbService.Instance.HasLoyaltySections;
        _sectionFilter.Update(
            hasSections, AppliedSections, _questMarkerManager?.UnfinishedQuestsBySection, _loc.CurrentLanguage);

        // 현재 맵의 목표들과 다른 맵의 목표들을 구분하여 표시
        var viewModels = new List<QuestObjectiveViewModel>();

        // 현재 맵의 활성 퀘스트들에 대해 모든 위치 정보 수집 (다른 맵 목표 포함)
        var processedQuestIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var allObjectivesForDrawer = new List<TaskObjectiveWithLocation>();

        foreach (var obj in _currentMapObjectives)
        {
            // 이 퀘스트의 다른 맵 목표도 가져오기 (QuestId 기반)
            if (!processedQuestIds.Contains(obj.QuestId))
            {
                processedQuestIds.Add(obj.QuestId);

                // 이 퀘스트의 모든 목표 가져오기 (QuestId 기반)
                var allTaskObjectives = _objectiveService.GetObjectivesForTaskById(obj.QuestId);

                foreach (var taskObj in allTaskObjectives)
                {
                    // 퀘스트 상태 확인 (ID 기반 조회 우선, NormalizedName은 fallback)
                    var task = _progressService.GetTaskById(taskObj.QuestId)
                        ?? _progressService.GetTask(taskObj.TaskNormalizedName);

                    if (task == null)
                        continue;

                    var status = _progressService.GetStatus(task);

                    if (status == QuestStatus.Active)
                    {
                        // 목표 인덱스 및 완료 상태 설정
                        taskObj.ObjectiveIndex = GetObjectiveIndex(task, taskObj.Description);
                        taskObj.IsCompleted = _progressService.IsObjectiveCompletedById(taskObj.ObjectiveId);
                        taskObj.Section = task.LoyaltySection;
                        allObjectivesForDrawer.Add(taskObj);
                    }
                }
            }
        }

        // 중복 제거 후 정렬
        var uniqueObjectives = allObjectivesForDrawer
            .GroupBy(o => o.ObjectiveId)
            .Select(g => g.First())
            .ToList();

        var currentMap = string.IsNullOrEmpty(_currentMapKey) ? null : _trackerService?.GetMapConfig(_currentMapKey);

        foreach (var obj in MapObjectives.InDrawerOrder(uniqueObjectives, currentMap))
        {
            // 현재 맵에 해당하는 위치의 FloorId로 층 표시 정보 가져오기
            var location = currentMap == null
                ? null
                : obj.Locations.FirstOrDefault(l => MapObjectives.IsOnMap(l, currentMap));
            var floorIndicator = location != null ? GetFloorIndicator(location.FloorId) : null;

            viewModels.Add(new QuestObjectiveViewModel(
                obj, _loc, _progressService,
                obj.ObjectiveId == _selectedObjective?.ObjectiveId,
                isOnCurrentMap: currentMap == null || MapObjectives.IsOnMap(obj, currentMap),
                _currentFloorId, floorIndicator,
                sectionLabel: hasSections
                    ? LocalizationService.GetLoyaltySectionShortName(_loc.CurrentLanguage, obj.Section)
                    : null));
        }

        // 맵별 진행률 업데이트 (필터 적용 전 전체 목표 기준)
        UpdateMapProgress(viewModels);

        // 필터 적용
        var filteredViewModels = ApplyDrawerFilters(viewModels);

        // 그룹화 적용
        QuestObjectivesList.ItemsSource = _drawerGroupByQuest
            ? ApplyQuestGrouping(filteredViewModels, questId => QuestDbService.Instance.GetQuestById(questId)?.WikiPageLink)
            : filteredViewModels;
    }

    /// <summary>
    /// Scrolls the drawer to the selected objective, if the list holds it. Only for a refresh that
    /// the user started: a refresh from the game log must not move the list while they read it.
    /// A language change and a return to the tab count as started by the user.
    /// </summary>
    private void ScrollDrawerToSelectedObjective()
    {
        if (_selectedObjective == null || QuestObjectivesList == null) return;

        var itemToScrollTo = QuestObjectivesList.Items.OfType<QuestObjectiveViewModel>()
            .FirstOrDefault(vm => vm.Objective.ObjectiveId == _selectedObjective.ObjectiveId);
        if (itemToScrollTo != null)
        {
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, () =>
            {
                ScrollToItemInItemsControl(QuestObjectivesList, itemToScrollTo);
            });
        }
    }

    /// <summary>
    /// <see cref="ScrollDrawerToSelectedObjective"/> for a caller whose refresh is only booked. The
    /// dispatcher runs work of one priority in order, so this runs after a refresh that
    /// <see cref="_mapQuestsRefresh"/> has already booked at the same priority.
    /// </summary>
    private void ScrollDrawerAfterBookedRefresh()
        => Dispatcher.BeginInvoke(
            System.Windows.Threading.DispatcherPriority.Background, ScrollDrawerToSelectedObjective);

    /// <summary>
    /// ItemsControl 내의 특정 항목으로 스크롤합니다.
    /// </summary>
    private void ScrollToItemInItemsControl(ItemsControl itemsControl, object item)
    {
        // ItemsControl의 부모 ScrollViewer 찾기
        var scrollViewer = FindVisualParent<ScrollViewer>(itemsControl);
        if (scrollViewer == null) return;

        // 항목의 컨테이너 찾기
        var container = itemsControl.ItemContainerGenerator.ContainerFromItem(item) as FrameworkElement;
        if (container == null) return;

        // 항목의 위치 계산
        var transform = container.TransformToAncestor(scrollViewer);
        var position = transform.Transform(new Point(0, 0));

        // 스크롤 (항목이 보이는 영역 중앙에 오도록)
        var targetOffset = scrollViewer.VerticalOffset + position.Y - scrollViewer.ViewportHeight / 3;
        scrollViewer.ScrollToVerticalOffset(Math.Max(0, targetOffset));
    }

    /// <summary>
    /// 시각적 트리에서 부모 요소를 찾습니다.
    /// </summary>
    private static T? FindVisualParent<T>(DependencyObject child) where T : DependencyObject
    {
        var parent = VisualTreeHelper.GetParent(child);
        while (parent != null)
        {
            if (parent is T found)
                return found;
            parent = VisualTreeHelper.GetParent(parent);
        }
        return null;
    }

    /// <summary>
    /// 퀘스트별로 목표를 그룹화하여 표시합니다. 섹션 순서가 먼저이고, 그 안에서 퀘스트명 순서입니다.
    /// </summary>
    internal static List<object> ApplyQuestGrouping(
        List<QuestObjectiveViewModel> viewModels, Func<string, string?> wikiPageLinkOf)
    {
        var result = new List<object>();
        var groupedByQuest = viewModels.GroupBy(vm => vm.Objective.TaskNormalizedName);

        foreach (var group in groupedByQuest
                     .OrderBy(g => LoyaltySections.Rank(g.First().Objective.Section))
                     .ThenBy(g => g.First().QuestName))
        {
            // 퀘스트 헤더 추가
            var firstObj = group.First();
            var completedCount = group.Count(vm => vm.IsChecked);
            var totalCount = group.Count();
            result.Add(new QuestGroupHeader
            {
                QuestName = firstObj.QuestName,
                QuestId = firstObj.Objective.QuestId,
                Progress = $"{completedCount}/{totalCount}",
                IsFullyCompleted = completedCount == totalCount,
                WikiLink = wikiPageLinkOf(firstObj.Objective.QuestId),
                SectionLabel = firstObj.SectionLabel
            });

            // 해당 퀘스트의 목표들 추가 (그룹화 플래그 설정)
            foreach (var vm in group)
            {
                vm.IsGrouped = true;
                result.Add(vm);
            }
        }

        return result;
    }

    /// <summary>
    /// 맵별 퀘스트 진행률을 업데이트합니다.
    /// </summary>
    private void UpdateMapProgress(List<QuestObjectiveViewModel> viewModels)
    {
        // UI 요소가 아직 초기화되지 않았으면 스킵
        if (TxtMapProgressCount == null || MapProgressBar == null) return;

        // 현재 맵의 목표만 카운트
        var currentMapObjectives = viewModels.Where(vm => vm.IsOnCurrentMap).ToList();
        var totalCount = currentMapObjectives.Count;
        var completedCount = currentMapObjectives.Count(vm => vm.IsChecked);

        // 진행률 텍스트 업데이트
        TxtMapProgressCount.Text = $"{completedCount}/{totalCount}";

        // 진행률 바 업데이트
        if (totalCount > 0)
        {
            var progressPercent = (double)completedCount / totalCount;
            // 부모 Border의 실제 너비를 계산하여 적용
            var parentBorder = MapProgressBar.Parent as Border;
            if (parentBorder != null)
            {
                // 레이아웃 업데이트 후 너비 계산
                parentBorder.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                var availableWidth = parentBorder.ActualWidth > 0 ? parentBorder.ActualWidth : 280; // 기본값 280
                MapProgressBar.Width = availableWidth * progressPercent;
            }
        }
        else
        {
            MapProgressBar.Width = 0;
        }
    }

    /// <summary>
    /// 목표 설명으로 목표 인덱스를 찾습니다.
    /// </summary>
    private static int GetObjectiveIndex(TarkovTask task, string description)
    {
        if (task.Objectives == null || task.Objectives.Count == 0) return -1;
        if (string.IsNullOrEmpty(description)) return -1;

        for (int i = 0; i < task.Objectives.Count; i++)
        {
            if (task.Objectives[i].Equals(description, StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        // 부분 매칭 시도
        for (int i = 0; i < task.Objectives.Count; i++)
        {
            if (task.Objectives[i].Contains(description, StringComparison.OrdinalIgnoreCase) ||
                description.Contains(task.Objectives[i], StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        return -1;
    }

    #endregion

    #region 퀘스트 드로어 필터링

    private void CmbStatusFilter_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        // 초기화 중에는 스킵
        if (!IsLoaded) return;

        if (CmbStatusFilter?.SelectedItem is ComboBoxItem item && item.Tag is string filter)
        {
            _drawerStatusFilter = filter;
            if (QuestDrawerPanel?.Visibility == Visibility.Visible)
            {
                RefreshQuestDrawer();
                ScrollDrawerToSelectedObjective();
            }
        }
    }

    private void CmbTypeFilter_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        // 초기화 중에는 스킵
        if (!IsLoaded) return;

        if (CmbTypeFilter?.SelectedItem is ComboBoxItem item && item.Tag is string filter)
        {
            _drawerTypeFilter = filter;
            if (QuestDrawerPanel?.Visibility == Visibility.Visible)
            {
                RefreshQuestDrawer();
                ScrollDrawerToSelectedObjective();
            }
        }
    }

    private void ChkCurrentMapOnly_Changed(object sender, RoutedEventArgs e)
    {
        // 초기화 중에는 스킵
        if (!IsLoaded) return;

        _drawerCurrentMapOnly = ChkCurrentMapOnly?.IsChecked ?? false;
        if (QuestDrawerPanel?.Visibility == Visibility.Visible)
        {
            RefreshQuestDrawer();
            ScrollDrawerToSelectedObjective();
        }
    }

    private void ChkGroupByQuest_Changed(object sender, RoutedEventArgs e)
    {
        // 초기화 중에는 스킵
        if (!IsLoaded) return;

        _drawerGroupByQuest = ChkGroupByQuest?.IsChecked ?? false;
        if (QuestDrawerPanel?.Visibility == Visibility.Visible)
        {
            RefreshQuestDrawer();
            ScrollDrawerToSelectedObjective();
        }
    }

    /// <summary>
    /// 필터를 적용하여 목표 목록을 필터링합니다.
    /// </summary>
    private List<QuestObjectiveViewModel> ApplyDrawerFilters(List<QuestObjectiveViewModel> viewModels)
    {
        var result = viewModels.AsEnumerable();

        // 완료/미완료 필터
        if (_drawerStatusFilter == "Incomplete")
        {
            result = result.Where(vm => !vm.IsChecked);
        }
        else if (_drawerStatusFilter == "Completed")
        {
            result = result.Where(vm => vm.IsChecked);
        }

        // 타입별 필터
        if (_drawerTypeFilter != "All")
        {
            result = result.Where(vm => vm.Objective.Type == _drawerTypeFilter);
        }

        // 현재 맵만 보기
        if (_drawerCurrentMapOnly)
        {
            result = result.Where(vm => vm.IsOnCurrentMap);
        }

        return result.ToList();
    }

    #endregion

    #region Map Markers 오버레이 이벤트 핸들러

    private void BtnToggleMapMarkersPanel_Click(object sender, RoutedEventArgs e)
    {
        _isMapMarkersPanelCollapsed = !_isMapMarkersPanelCollapsed;

        if (_isMapMarkersPanelCollapsed)
        {
            MapMarkersContent.Visibility = Visibility.Collapsed;
            BtnToggleMapMarkersPanel.Content = "▲";
        }
        else
        {
            MapMarkersContent.Visibility = Visibility.Visible;
            BtnToggleMapMarkersPanel.Content = "▼";
        }
    }

    private void ChkMapMarker_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded) return;

        var mapSettings = MapSettings.Instance;

        // 각 체크박스 상태 저장
        _showPmcSpawnsMarker = ChkShowPmcSpawns?.IsChecked ?? true;
        _showSniperScavsMarker = ChkShowSniperScavs?.IsChecked ?? true;
        _showRoguesMarker = ChkShowRogues?.IsChecked ?? true;
        _showCultistsMarker = ChkShowCultists?.IsChecked ?? true;
        _showLeversMarkerOverlay = ChkShowLeversMarker?.IsChecked ?? true;
        _showBossesMarker = ChkShowBosses?.IsChecked ?? true;

        // 설정 저장
        mapSettings.ShowPmcSpawns = _showPmcSpawnsMarker;
        mapSettings.ShowSniperScavs = _showSniperScavsMarker;
        mapSettings.ShowRogues = _showRoguesMarker;
        mapSettings.ShowCultists = _showCultistsMarker;
        mapSettings.ShowLevers = _showLeversMarkerOverlay;
        mapSettings.ShowBosses = _showBossesMarker;

        // 마커 새로고침
        RefreshMapMarkers();
    }

    /// <summary>
    /// Map Markers (PMC Spawn, Sniper Scav, Rogue, Cultist, Boss, Lever) 새로고침
    /// </summary>
    private void RefreshMapMarkers()
    {
        if (_mapMarkersManager == null) return;

        // 가시성 설정 업데이트
        _mapMarkersManager.SetShowPmcSpawns(_showPmcSpawnsMarker);
        _mapMarkersManager.SetShowSniperScavs(_showSniperScavsMarker);
        _mapMarkersManager.SetShowRogues(_showRoguesMarker);
        _mapMarkersManager.SetShowCultists(_showCultistsMarker);
        _mapMarkersManager.SetShowLevers(_showLeversMarkerOverlay);
        _mapMarkersManager.SetShowBosses(_showBossesMarker);

        // 현재 맵 및 층 설정
        _mapMarkersManager.SetCurrentMap(_currentMapKey);
        _mapMarkersManager.SetCurrentFloor(_currentFloorId);
        _mapMarkersManager.SetZoomLevel(_zoomLevel);

        // 마커 새로고침
        _mapMarkersManager.RefreshMarkers();
    }

    #endregion
}

/// <summary>
/// 퀘스트 목표 표시용 ViewModel
/// </summary>
public class QuestObjectiveViewModel
{
    public TaskObjectiveWithLocation Objective { get; }

    public string QuestName { get; }
    public string Description { get; }
    public string TypeDisplay { get; }
    public Brush TypeBrush { get; }
    public Visibility CompletedVisibility { get; }
    public bool IsSelected { get; }
    public Brush SelectionBorderBrush { get; }
    public Thickness SelectionBorderThickness { get; }

    // 체크박스용 프로퍼티
    public string ObjectiveId { get; }
    public bool IsChecked { get; set; }
    public TextDecorationCollection? TextDecoration { get; }
    public double ContentOpacity { get; }

    // 다른 맵 목표 표시용 프로퍼티
    public bool IsOnCurrentMap { get; }
    public string? OtherMapName { get; }
    public Visibility OtherMapBadgeVisibility { get; }
    public bool IsEnabled { get; }

    // 그룹화 표시용 프로퍼티
    public bool IsGrouped { get; set; }
    public Visibility QuestNameVisibility => IsGrouped ? Visibility.Collapsed : Visibility.Visible;
    public Thickness ItemMargin => IsGrouped ? new Thickness(16, 0, 0, 8) : new Thickness(0, 0, 0, 8);

    // 층 표시용 프로퍼티
    public string? FloorDisplay { get; }
    public Brush? FloorBrush { get; }
    public Visibility FloorBadgeVisibility { get; }

    /// <summary>The short name of the quest's section, or null when the data has no sections.</summary>
    public string? SectionLabel { get; }

    public QuestObjectiveViewModel(
        TaskObjectiveWithLocation objective,
        LocalizationService loc,
        QuestProgressService? progressService,
        bool isSelected,
        bool isOnCurrentMap,
        string? currentFloorId,
        (string arrow, string floorText, Color color)? floorIndicator,
        string? sectionLabel)
    {
        SectionLabel = sectionLabel;
        Objective = objective;
        IsSelected = isSelected;
        ObjectiveId = objective.ObjectiveId;

        QuestName = loc.CurrentLanguage == AppLanguage.KO && !string.IsNullOrEmpty(objective.TaskNameKo)
            ? objective.TaskNameKo
            : objective.TaskName;

        Description = loc.CurrentLanguage == AppLanguage.KO && !string.IsNullOrEmpty(objective.DescriptionKo)
            ? objective.DescriptionKo
            : objective.Description;

        TypeDisplay = GetTypeDisplay(objective.Type);
        TypeBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(objective.MarkerColor));

        // 체크박스 상태 설정 (ObjectiveId 기반 - 동일 설명 목표 개별 추적)
        if (progressService != null)
        {
            IsChecked = progressService.IsObjectiveCompletedById(objective.ObjectiveId);
        }
        else
        {
            IsChecked = objective.IsCompleted;
        }
        CompletedVisibility = IsChecked ? Visibility.Visible : Visibility.Collapsed;

        // 완료 시 스타일 변경
        TextDecoration = IsChecked ? TextDecorations.Strikethrough : null;
        ContentOpacity = IsChecked ? 0.5 : 1.0;

        // 선택 상태에 따른 테두리 스타일 (선택 시 1px 노란 테두리, 미선택 시 투명)
        SelectionBorderBrush = isSelected ? new SolidColorBrush(Color.FromRgb(255, 215, 0)) : Brushes.Transparent;
        SelectionBorderThickness = isSelected ? new Thickness(1.5) : new Thickness(0);

        IsOnCurrentMap = isOnCurrentMap;
        if (!isOnCurrentMap && objective.Locations.Count > 0)
        {
            // 다른 맵 이름 표시
            var otherLocation = objective.Locations.FirstOrDefault();
            OtherMapName = otherLocation?.MapName ?? "Other Map";
            OtherMapBadgeVisibility = Visibility.Visible;
            IsEnabled = false;
        }
        else
        {
            OtherMapBadgeVisibility = Visibility.Collapsed;
            IsEnabled = true;
        }

        // 층 정보 초기화 - floorIndicator가 있으면 화살표 포함 표시
        if (floorIndicator.HasValue)
        {
            var (arrow, floorText, indicatorColor) = floorIndicator.Value;
            FloorDisplay = $"{arrow}{floorText}";
            FloorBrush = new SolidColorBrush(indicatorColor);
            FloorBadgeVisibility = Visibility.Visible;
        }
        else if (objective.Locations.Count > 0)
        {
            var floorId = objective.Locations[0].FloorId;
            if (!string.IsNullOrEmpty(floorId) && !string.IsNullOrEmpty(currentFloorId) &&
                !string.Equals(floorId, currentFloorId, StringComparison.OrdinalIgnoreCase))
            {
                // 다른 층이지만 floorIndicator가 없는 경우 (fallback)
                FloorDisplay = GetFloorDisplayText(floorId);
                FloorBrush = new SolidColorBrush(GetFloorColor(floorId, currentFloorId));
                FloorBadgeVisibility = Visibility.Visible;
            }
            else
            {
                FloorBadgeVisibility = Visibility.Collapsed;
            }
        }
        else
        {
            FloorBadgeVisibility = Visibility.Collapsed;
        }
    }

    /// <summary>
    /// FloorId를 표시용 텍스트로 변환합니다.
    /// B = basement (main보다 아래), G = Ground (main), 2F, 3F 등
    /// </summary>
    public static string GetFloorDisplayText(string floorId)
    {
        // FloorId 패턴: "basement", "main", "first", "second", "third", "roof" 등
        return floorId.ToLowerInvariant() switch
        {
            "basement" or "basement1" or "basement-1" or "b1" => "B",
            "basement2" or "basement-2" or "b2" => "B2",
            "basement3" or "basement-3" or "b3" => "B3",
            "main" or "ground" or "1" or "first" => "G",
            "second" or "2" => "2F",
            "third" or "3" => "3F",
            "roof" or "rooftop" => "RF",
            _ => floorId.Length <= 3 ? floorId.ToUpperInvariant() : floorId.Substring(0, 2).ToUpperInvariant()
        };
    }

    /// <summary>
    /// 층에 따른 색상을 반환합니다.
    /// </summary>
    public static Color GetFloorColor(string floorId, string? currentFloorId)
    {
        // 현재 층과 같으면 회색, 다르면 강조색
        if (!string.IsNullOrEmpty(currentFloorId) &&
            string.Equals(floorId, currentFloorId, StringComparison.OrdinalIgnoreCase))
        {
            return Color.FromRgb(128, 128, 128); // 회색
        }

        // 지하층은 파란색, 기본층은 초록색, 상층은 주황색
        var lowerFloorId = floorId.ToLowerInvariant();
        if (lowerFloorId.Contains("basement") || lowerFloorId.StartsWith("b"))
        {
            return Color.FromRgb(33, 150, 243); // 파란색
        }
        if (lowerFloorId == "main" || lowerFloorId == "ground" || lowerFloorId == "1" || lowerFloorId == "first")
        {
            return Color.FromRgb(76, 175, 80); // 초록색
        }
        return Color.FromRgb(255, 152, 0); // 주황색
    }

    private static string GetTypeDisplay(string type) => type switch
    {
        "visit" => "Visit",
        "mark" => "Mark",
        "plantItem" => "Plant",
        "extract" => "Extract",
        "findItem" => "Find",
        _ => type
    };
}

/// <summary>
/// 퀘스트 그룹 헤더 (그룹화 시 사용)
/// </summary>
public class QuestGroupHeader
{
    public string QuestName { get; set; } = string.Empty;
    public string QuestId { get; set; } = string.Empty;
    public string Progress { get; set; } = string.Empty;
    public bool IsFullyCompleted { get; set; }
    public Brush HeaderBrush => IsFullyCompleted
        ? new SolidColorBrush(Color.FromRgb(76, 175, 80))  // Green
        : new SolidColorBrush(Color.FromRgb(197, 168, 74)); // Accent
    public TextDecorationCollection? TextDecoration => IsFullyCompleted ? TextDecorations.Strikethrough : null;
    public double Opacity => IsFullyCompleted ? 0.6 : 1.0;

    /// <summary>
    /// Wiki 링크 (DB의 WikiPageLink 사용)
    /// </summary>
    public string? WikiLink { get; set; }

    /// <summary>The short name of the quest's section, or null when the data has no sections.</summary>
    public string? SectionLabel { get; set; }

    public bool HasWikiLink => !string.IsNullOrEmpty(WikiLink);
}

/// <summary>
/// 퀘스트 드로어용 DataTemplateSelector
/// </summary>
public class QuestDrawerTemplateSelector : DataTemplateSelector
{
    public DataTemplate? GroupHeaderTemplate { get; set; }
    public DataTemplate? ObjectiveTemplate { get; set; }

    public override DataTemplate? SelectTemplate(object item, DependencyObject container)
    {
        if (item is QuestGroupHeader)
            return GroupHeaderTemplate;
        if (item is QuestObjectiveViewModel)
            return ObjectiveTemplate;
        return base.SelectTemplate(item, container);
    }
}
