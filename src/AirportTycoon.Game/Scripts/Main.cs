using AirportTycoon.Core.Build;
using AirportTycoon.Core.Logging;
using AirportTycoon.Core.Simulation;
using AirportTycoon.Game.Runtime;
using Godot;
using System.Threading;

namespace AirportTycoon.Game.Scripts;

public partial class Main : Control
{
    private const float DetailColumnDefaultWidth = 340.0f;
    private const float DetailColumnMinWidth = 240.0f;
    private const float DetailColumnMaxWidth = 420.0f;
    private const float DetailColumnCollapsedWidth = 32.0f;
    private const float TopHudHeight = 48.0f;
    private const string DetailSectionFlightInfo = "flight-info";
    private const string DetailSectionAssignment = "assignment";
    private const string DetailSectionGround = "ground";
    private const string DetailSectionPreview = "preview";
    private string _projectRoot = string.Empty;
    private string _logsRoot = string.Empty;
    private Label _clockLabel = null!;
    private Label _metricsLabel = null!;
    private Label _curfewLabel = null!;
    private Label _viewLabel = null!;
    private Label _versionLabel = null!;
    private Label _diagnosticMetricsLabel = null!;
    private Label _diagnosticLogLabel = null!;
    private MarginContainer _hudMargin = null!;
    private PanelContainer _warningCenterPanel = null!;
    private VBoxContainer _warningCenterList = null!;
    private VBoxContainer _toastContainer = null!;
    private Button _pauseButton = null!;
    private Button _oneXButton = null!;
    private Button _fourXButton = null!;
    private Button _sixteenXButton = null!;
    private Button _towerViewButton = null!;
    private Button _boardViewButton = null!;
    private Button _chainLayerButton = null!;
    private Button _airlineTagLayerButton = null!;
    private OptionButton _scenarioSelect = null!;
    private HBoxContainer _topBar = null!;
    private HSplitContainer _contentSplit = null!;
    private Control _viewStack = null!;
    private PanelContainer _detailPanel = null!;
    private ScrollContainer _detailScroll = null!;
    private Button _detailPanelToggleButton = null!;
    private Button _detailCollapsedStripButton = null!;
    private HBoxContainer _boardZoomButtons = null!;
    private Button _zoom15Button = null!;
    private Button _zoom30Button = null!;
    private Button _zoom60Button = null!;
    private ScrollContainer _boardScroll = null!;
    private SlotBoardControl _slotBoard = null!;
    private TowerViewControl _towerView = null!;
    private Label _selectionTitleLabel = null!;
    private Label _detailHintLabel = null!;
    private Label _statusValueLabel = null!;
    private Label _inboundStatusLabel = null!;
    private Label _inboundStatusValueLabel = null!;
    private Label _aircraftValueLabel = null!;
    private Label _slotValueLabel = null!;
    private Label _linkValueLabel = null!;
    private Label _contractLabel = null!;
    private Label _contractValueLabel = null!;
    private Label _waitingValueLabel = null!;
    private Label _passengerValueLabel = null!;
    private Label _satisfactionValueLabel = null!;
    private Label _previewValueLabel = null!;
    private Label _fleetStatusLabel = null!;
    private PanelContainer _dragTooltipPanel = null!;
    private Label _dragTooltipLabel = null!;
    private PanelContainer _daySummaryPanel = null!;
    private Label _daySummaryTitleLabel = null!;
    private Label _daySummaryMetricsLabel = null!;
    private Label _daySummaryIncidentsLabel = null!;
    private Label _daySummaryContributionLabel = null!;
    private Label _daySummaryAirlinesLabel = null!;
    private Button _daySummaryReplayButton = null!;
    private Button _daySummaryNextDayButton = null!;
    private PanelContainer? _statusBadgePanel;
    private PanelContainer? _waitingWarnPanel;
    private RecoveryQueuePanelControl _recoveryQueuePanel = null!;
    private VBoxContainer _recoveryQueueStack = null!;
    private Button _recoveryQueueHeaderButton = null!;
    private MarginContainer _recoveryQueueBody = null!;
    private PanelContainer _diversionPanel = null!;
    private Label _diversionTitleLabel = null!;
    private Label _diversionBodyLabel = null!;
    private Button _diversionAcceptButton = null!;
    private Button _diversionRejectButton = null!;
    private TitleScreenControl _titleScreen = null!;
    private AirportSelectScreenControl _airportSelectScreen = null!;
    private DayBriefingScreenControl _dayBriefingScreen = null!;
    private ConfirmationDialog _newCampaignOverwriteDialog = null!;

    private GameSimulationSession? _session;
    private GameSimulationSessionOptions? _defaultSessionOptions;
    private readonly Dictionary<int, string> _scenarioPathsByItem = new();
    private AirportLayout? _towerLayout;
    private TowerTrafficTracker? _towerTracker;
    private BoardSnapshot? _boardSnapshot;
    private string? _selectedFlightNumber;
    private string? _dragFlightNumber;
    private TimeSpan? _dragSlotTime;
    private string? _dragStandId;
    private string? _dragRejectionReason;
    private bool _isRotationShiftDrag;
    private IReadOnlyList<BoardSlotPreview> _slotPreviews = Array.Empty<BoardSlotPreview>();
    private IReadOnlyList<StandReassignPreview> _standPreviews = Array.Empty<StandReassignPreview>();
    private readonly Dictionary<string, ToastEntry> _toastEntries = new(StringComparer.OrdinalIgnoreCase);
    private readonly WarningCenterState _warningCenter = new();
    private string? _captureBoardPath;
    private string? _captureTowerPath;
    private string? _captureShellPath;
    private string? _captureShellScreen;
    private int _captureAdvanceMinutes;
    private bool _captureClearDragBeforeSave;
    private int _nextDayCycleCount;
    private int _nextDaySeedNonce;
    private double? _dragTooltipExpiresAtSeconds;
    private int _warningEventCount;
    private bool _suppressToasts;
    private bool _daySummaryShown;
    private bool _showChainLayer;
    private bool _showAirlineTagLayer;
    private ActiveView _activeView = ActiveView.Board;
    private string _runtimeVersion = string.Empty;
    private bool _diagnosticsEnabled;
    private double _lastRefreshDurationMilliseconds;
    private readonly Queue<string> _diagnosticLines = new();
    private string? _lastDiagnosticMessage;
    private string? _activeDiversionRequestId;
    private string? _activeDiversionToastKey;
    private readonly Dictionary<string, bool> _detailSectionExpanded = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _detailSectionTitles = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Button> _detailSectionHeaders = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Control> _detailSectionBodies = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<Control, double> _disclosureAnimationsUntil = new();
    private float _detailColumnWidth = DetailColumnDefaultWidth;
    private bool _detailColumnCollapsed;
    private int _boardHorizontalOffset;
    private bool _recoveryQueueExpanded;
    private bool _recoveryQueueActive;
    private int _recoveryQueueItemCount;
    private bool _isCampaignMode;
    private string _campaignAirportId = "GMP";
    private int _campaignDayNumber = 1;
    private string _campaignReputationSummary = "평판 B+";
    private string? _pendingCampaignScenarioPath;
    private CampaignSaveStore _campaignSaveStore = null!;
    private CampaignSaveData? _campaignSave;
    private IReadOnlyList<CampaignOffer> _campaignOffers = Array.Empty<CampaignOffer>();
    private bool _creatingNewCampaign;
    private bool _campaignSummarySaved;
    private bool _crashHandlersRegistered;
    private int _fatalExceptionHandled;

    public override void _Ready()
    {
        var repositoryRootHint = TryResolveRepositoryRootFromRes();
        _projectRoot = ResolveRuntimeRoot(repositoryRootHint);
        _logsRoot = string.Equals(_projectRoot, repositoryRootHint, StringComparison.OrdinalIgnoreCase)
            ? Path.Combine(_projectRoot, "logs")
            : ProjectSettings.GlobalizePath("user://logs");
        try
        {
        _hudMargin = GetNode<MarginContainer>("HudMargin");
        _clockLabel = GetNode<Label>("HudMargin/HudVBox/TopBar/ClockLabel");
        _topBar = GetNode<HBoxContainer>("HudMargin/HudVBox/TopBar");
        _contentSplit = GetNode<HSplitContainer>("HudMargin/HudVBox/ContentPanel/ContentMargin/ContentSplit");
        _viewStack = GetNode<Control>("HudMargin/HudVBox/ContentPanel/ContentMargin/ContentSplit/ViewStack");
        _detailPanel = GetNode<PanelContainer>("HudMargin/HudVBox/ContentPanel/ContentMargin/ContentSplit/DetailPanel");
        _detailScroll = GetNode<ScrollContainer>("HudMargin/HudVBox/ContentPanel/ContentMargin/ContentSplit/DetailPanel/DetailScroll");
        _metricsLabel = GetNode<Label>("HudMargin/HudVBox/TopBar/MetricsLabel");
        _curfewLabel = GetNode<Label>("HudMargin/HudVBox/TopBar/CurfewLabel");
        _viewLabel = GetNode<Label>("HudMargin/HudVBox/TopBar/ViewLabel");
        _versionLabel = GetNode<Label>("VersionLabel");
        _diagnosticMetricsLabel = GetNode<Label>("DiagnosticMetricsLabel");
        _diagnosticLogLabel = GetNode<Label>("DiagnosticLogLabel");
        _toastContainer = GetNode<VBoxContainer>("HudMargin/HudVBox/ContentPanel/ContentMargin/ContentSplit/ViewStack/ToastOverlay/ToastContainer");
        _warningCenterPanel = GetNode<PanelContainer>("WarningCenterPanel");
        _warningCenterList = GetNode<VBoxContainer>("WarningCenterPanel/WarningMargin/WarningList");
        _pauseButton = GetNode<Button>("HudMargin/HudVBox/TopBar/SpeedButtons/PauseButton");
        _oneXButton = GetNode<Button>("HudMargin/HudVBox/TopBar/SpeedButtons/OneXButton");
        _fourXButton = GetNode<Button>("HudMargin/HudVBox/TopBar/SpeedButtons/FourXButton");
        _sixteenXButton = GetNode<Button>("HudMargin/HudVBox/TopBar/SpeedButtons/SixteenXButton");
        _towerViewButton = GetNode<Button>("HudMargin/HudVBox/TopBar/ViewButtons/TowerViewButton");
        _boardViewButton = GetNode<Button>("HudMargin/HudVBox/TopBar/ViewButtons/BoardViewButton");
        _chainLayerButton = GetNode<Button>("HudMargin/HudVBox/TopBar/ChainLayerButton");
        _airlineTagLayerButton = GetNode<Button>("HudMargin/HudVBox/TopBar/AirlineTagLayerButton");
        _boardZoomButtons = GetNode<HBoxContainer>("HudMargin/HudVBox/TopBar/BoardZoomButtons");
        _zoom15Button = GetNode<Button>("HudMargin/HudVBox/TopBar/BoardZoomButtons/Zoom15Button");
        _zoom30Button = GetNode<Button>("HudMargin/HudVBox/TopBar/BoardZoomButtons/Zoom30Button");
        _zoom60Button = GetNode<Button>("HudMargin/HudVBox/TopBar/BoardZoomButtons/Zoom60Button");
        _boardScroll = GetNode<ScrollContainer>("HudMargin/HudVBox/ContentPanel/ContentMargin/ContentSplit/ViewStack/BoardScroll");
        _slotBoard = GetNode<SlotBoardControl>("HudMargin/HudVBox/ContentPanel/ContentMargin/ContentSplit/ViewStack/BoardScroll/SlotBoard");
        _towerView = GetNode<TowerViewControl>("HudMargin/HudVBox/ContentPanel/ContentMargin/ContentSplit/ViewStack/TowerView");
        _detailCollapsedStripButton = CreateDetailCollapsedStripButton();
        _detailCollapsedStripButton.Pressed += ExpandDetailPanelFromStrip;
        _detailPanel.AddChild(_detailCollapsedStripButton);
        _selectionTitleLabel = GetNode<Label>("HudMargin/HudVBox/ContentPanel/ContentMargin/ContentSplit/DetailPanel/DetailScroll/DetailMargin/DetailVBox/SelectionTitleLabel");
        _detailHintLabel = GetNode<Label>("HudMargin/HudVBox/ContentPanel/ContentMargin/ContentSplit/DetailPanel/DetailScroll/DetailMargin/DetailVBox/DetailHintLabel");
        _statusValueLabel = GetNode<Label>("HudMargin/HudVBox/ContentPanel/ContentMargin/ContentSplit/DetailPanel/DetailScroll/DetailMargin/DetailVBox/StatusValueLabel");
        _inboundStatusLabel = new Label { Text = "인바운드" };
        _inboundStatusValueLabel = new Label();
        _aircraftValueLabel = GetNode<Label>("HudMargin/HudVBox/ContentPanel/ContentMargin/ContentSplit/DetailPanel/DetailScroll/DetailMargin/DetailVBox/AircraftValueLabel");
        _slotValueLabel = GetNode<Label>("HudMargin/HudVBox/ContentPanel/ContentMargin/ContentSplit/DetailPanel/DetailScroll/DetailMargin/DetailVBox/SlotValueLabel");
        _linkValueLabel = GetNode<Label>("HudMargin/HudVBox/ContentPanel/ContentMargin/ContentSplit/DetailPanel/DetailScroll/DetailMargin/DetailVBox/LinkValueLabel");
        _contractLabel = new Label { Text = "계약" };
        _contractValueLabel = new Label { Text = "-" };
        _waitingValueLabel = GetNode<Label>("HudMargin/HudVBox/ContentPanel/ContentMargin/ContentSplit/DetailPanel/DetailScroll/DetailMargin/DetailVBox/WaitingValueLabel");
        _passengerValueLabel = GetNode<Label>("HudMargin/HudVBox/ContentPanel/ContentMargin/ContentSplit/DetailPanel/DetailScroll/DetailMargin/DetailVBox/PassengerValueLabel");
        _satisfactionValueLabel = GetNode<Label>("HudMargin/HudVBox/ContentPanel/ContentMargin/ContentSplit/DetailPanel/DetailScroll/DetailMargin/DetailVBox/SatisfactionValueLabel");
        _previewValueLabel = GetNode<Label>("HudMargin/HudVBox/ContentPanel/ContentMargin/ContentSplit/DetailPanel/DetailScroll/DetailMargin/DetailVBox/PreviewValueLabel");
        _fleetStatusLabel = GetNode<Label>("FleetStatusLabel");
        _dragTooltipPanel = GetNode<PanelContainer>("DragTooltipPanel");
        _dragTooltipLabel = GetNode<Label>("DragTooltipPanel/DragTooltipLabel");
        _toastContainer.MouseFilter = MouseFilterEnum.Ignore;
        _curfewLabel.MouseFilter = MouseFilterEnum.Stop;
        _curfewLabel.GuiInput += HandleWarningCounterInput;
        _warningCenterPanel.Visible = false;
        _warningCenterPanel.MouseFilter = MouseFilterEnum.Stop;
        _dragTooltipPanel.MouseFilter = MouseFilterEnum.Ignore;
        _diagnosticMetricsLabel.MouseFilter = MouseFilterEnum.Ignore;
        _diagnosticLogLabel.MouseFilter = MouseFilterEnum.Ignore;
        _titleScreen = GetNode<TitleScreenControl>("TitleScreen");
        _airportSelectScreen = GetNode<AirportSelectScreenControl>("AirportSelectScreen");
        _dayBriefingScreen = GetNode<DayBriefingScreenControl>("DayBriefingScreen");
        RefreshLayoutSizing();
        ConfigureHudButtonFocus();
        RebuildDetailPanelLayout();
        CreateDaySummaryOverlay();

        _runtimeVersion = VersionFileReader.ReadVersion(_projectRoot);
        _versionLabel.Text = $"v{_runtimeVersion}";
        _diagnosticsEnabled =
            _runtimeVersion.Contains("-dev", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(System.Environment.GetEnvironmentVariable("AIRPORTTYCOON_DIAGNOSTICS"), "1", StringComparison.OrdinalIgnoreCase);
        _diagnosticMetricsLabel.Visible = _diagnosticsEnabled;
        _diagnosticLogLabel.Visible = _diagnosticsEnabled;
        var window = GetWindow();
        window.Title = $"Airport Tycoon v{_runtimeVersion}";
        GD.Print(window.Title);

        var options = GameSimulationSession.CreateDefaultOptions(_projectRoot, _logsRoot, SceneFilePath, _runtimeVersion);
        _defaultSessionOptions = options;
        RegisterCrashHandlers();
        CreateScenarioSelector(options.ScenarioPath);
        ConfigureCampaignShell();

        _pauseButton.Pressed += TogglePause;
        _oneXButton.Pressed += () => SetSpeed(SimulationSpeed.OneX);
        _fourXButton.Pressed += () => SetSpeed(SimulationSpeed.FourX);
        _sixteenXButton.Pressed += () => SetSpeed(SimulationSpeed.SixteenX);
        _boardViewButton.Pressed += () => SetView(ActiveView.Board);
        _towerViewButton.Pressed += () => SetView(ActiveView.Tower);
        _chainLayerButton.Pressed += ToggleChainLayer;
        _airlineTagLayerButton.Pressed += ToggleAirlineTagLayer;
        _zoom15Button.Pressed += () => SetBoardZoom(BoardZoomLevel.OnePointFiveHours);
        _zoom30Button.Pressed += () => SetBoardZoom(BoardZoomLevel.ThreeHours);
        _zoom60Button.Pressed += () => SetBoardZoom(BoardZoomLevel.SixHours);
        _boardScroll.GetHScrollBar().ValueChanged += OnBoardScrollChanged;
        _slotBoard.FlightSelected += SelectFlight;
        _slotBoard.DragStarted += BeginDrag;
        _slotBoard.DragMoved += UpdateDragPreview;
        _slotBoard.DragReleased += CommitDragIfPossible;
        _slotBoard.StandDragStarted += BeginStandDrag;
        _slotBoard.StandDragMoved += UpdateStandDragPreview;
        _slotBoard.StandDragReleased += CommitStandDragIfPossible;
        _slotBoard.RotationShiftDragStarted += BeginRotationShiftDrag;
        _slotBoard.RotationShiftDragMoved += UpdateDragPreview;
        _slotBoard.RotationShiftDragReleased += CommitRotationShiftIfPossible;
        _slotBoard.LockedBlockDragAttempted += ShowLockedStandHint;
        _slotBoard.HorizontalPanRequested += PanBoardHorizontally;
        _slotBoard.DiagnosticEvent += RecordBoardDiagnosticEvent;
        _towerView.FlightSelected += SelectFlight;
        _recoveryQueuePanel.ConfirmRequested += ConfirmRecoveryQueue;
        _recoveryQueuePanel.FlightSelected += SelectFlight;
        _scenarioSelect.ItemSelected += OnScenarioSelected;
        _contentSplit.Connect(SplitContainer.SignalName.Dragged, Callable.From<long>(OnContentSplitDragged));

        _metricsLabel.Text = "OTP --   만족 --   평판 대기";
        _fleetStatusLabel.Text = "🚌 함대 없음";
        _captureBoardPath = System.Environment.GetEnvironmentVariable("AIRPORTTYCOON_CAPTURE_BOARD");
        _captureTowerPath = System.Environment.GetEnvironmentVariable("AIRPORTTYCOON_CAPTURE_TOWER");
        _captureShellPath = System.Environment.GetEnvironmentVariable("AIRPORTTYCOON_CAPTURE_SHELL_PATH");
        _captureShellScreen = System.Environment.GetEnvironmentVariable("AIRPORTTYCOON_CAPTURE_SHELL");
        _captureAdvanceMinutes = ParseCaptureMinutes(System.Environment.GetEnvironmentVariable("AIRPORTTYCOON_CAPTURE_SIM_MINUTES"));
        _captureClearDragBeforeSave = string.Equals(System.Environment.GetEnvironmentVariable("AIRPORTTYCOON_CAPTURE_CLEAR_DRAG"), "1", StringComparison.OrdinalIgnoreCase);
        _nextDayCycleCount = ParseCaptureMinutes(System.Environment.GetEnvironmentVariable("AIRPORTTYCOON_NEXT_DAY_CYCLES"));

        if (!string.IsNullOrWhiteSpace(_captureShellPath))
        {
            ShowShellCaptureScreen();
            CaptureViewSoon();
        }
        else if (ShouldStartCampaignContractCapture())
        {
            ApplyCampaignContractCaptureState();
            StartCampaignDay();
            ApplyStartupAutomation();
        }
        else if (ShouldAutoStartGameplayForAutomation())
        {
            StartGameplaySession(options, campaignMode: false, toastMessage: null, applyStartupAutomation: true);
        }
        else
        {
            ShowTitleScreen();
        }
        }
        catch (Exception exception)
        {
            HandleFatalException(exception, "Main._Ready");
        }
    }

    public override void _Process(double delta)
    {
        try
        {
        if (_session is null)
        {
            return;
        }

        _session.AdvanceFrame(delta);
        ConsumeRecords(_session.DrainNewRecords());

        if (_towerTracker is not null && !_session.IsPaused)
        {
            _towerTracker.Advance(delta, _session.CurrentSpeed);
        }

        RefreshViewsAndDetails();
        RefreshHud();
        TryShowDaySummary();
        PruneExpiredToasts();
        PruneExpiredDragTooltip();
        RefreshLayoutSizing();
        }
        catch (Exception exception)
        {
            HandleFatalException(exception, "Main._Process");
        }
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        try
        {
        if (_session is null || @event is not InputEventKey keyEvent || !keyEvent.Pressed || keyEvent.Echo)
        {
            return;
        }

        switch (keyEvent.Keycode)
        {
            case Key.Space:
                TogglePause();
                break;
            case Key.Key1:
                SetSpeed(SimulationSpeed.OneX);
                break;
            case Key.Key2:
                SetSpeed(SimulationSpeed.FourX);
                break;
            case Key.Key3:
                SetSpeed(SimulationSpeed.SixteenX);
                break;
            case Key.Tab:
                ToggleViewFromKeyboard();
                break;
            case Key.L:
                ToggleChainLayer();
                break;
            case Key.A:
                ToggleAirlineTagLayer();
                break;
            case Key.Escape:
                ClearDragState();
                RefreshViewsAndDetails();
                break;
            case Key.F:
                if (!string.IsNullOrWhiteSpace(_selectedFlightNumber) && _activeView == ActiveView.Tower)
                {
                    _towerView.FocusFlight(_selectedFlightNumber);
                }

                break;
        }
        }
        catch (Exception exception)
        {
            HandleFatalException(exception, "Main._UnhandledInput");
        }
    }

    public override void _Input(InputEvent @event)
    {
        try
        {
            if (_session is null)
            {
                return;
            }

            if (@event is not InputEventKey keyEvent ||
                !keyEvent.Pressed ||
                keyEvent.Echo)
            {
                return;
            }

            if (keyEvent.Keycode == Key.Tab)
            {
                ToggleViewFromKeyboard();
                GetViewport().SetInputAsHandled();
            }
            else if (keyEvent.Keycode == Key.L)
            {
                ToggleChainLayer();
                GetViewport().SetInputAsHandled();
            }
            else if (keyEvent.Keycode == Key.A)
            {
                ToggleAirlineTagLayer();
                GetViewport().SetInputAsHandled();
            }
            else if (keyEvent.Keycode == Key.Escape)
            {
                ClearDragState();
                RefreshViewsAndDetails();
                GetViewport().SetInputAsHandled();
            }
        }
        catch (Exception exception)
        {
            HandleFatalException(exception, "Main._Input");
        }
    }

    public override void _ExitTree()
    {
        if (_crashHandlersRegistered)
        {
            AppDomain.CurrentDomain.UnhandledException -= OnUnhandledException;
            TaskScheduler.UnobservedTaskException -= OnUnobservedTaskException;
            _crashHandlersRegistered = false;
        }

        DisposeCurrentSession();
    }

    private void DisposeCurrentSession()
    {
        var session = _session;
        _session = null;
        session?.Dispose();
    }

    private void TryInitializeTowerRuntime(string projectRoot, GameSimulationSession session)
    {
        var layoutPath = ResolveLayoutPath(projectRoot, session.ScenarioPath);
        if (!File.Exists(layoutPath))
        {
            _towerViewButton.Disabled = true;
            return;
        }

        _towerLayout = AirportLayoutLoader.Load(layoutPath, session.Scenario);
        _towerTracker = new TowerTrafficTracker(_towerLayout, session.Scenario);
    }

    private void SetSpeed(SimulationSpeed speed)
    {
        _session?.SetSpeed(speed);
        RefreshHud();
    }

    private void TogglePause()
    {
        _session?.TogglePause();
        RefreshHud();
    }

    private void SetView(ActiveView view)
    {
        if (view == ActiveView.Tower && _towerLayout is null)
        {
            view = ActiveView.Board;
        }

        _activeView = view;
        _boardScroll.Visible = view == ActiveView.Board;
        _towerView.Visible = view == ActiveView.Tower;
        _boardZoomButtons.Visible = view == ActiveView.Board;
        _chainLayerButton.Visible = view == ActiveView.Board;
        _airlineTagLayerButton.Visible = view == ActiveView.Board;
        _boardViewButton.SetPressedNoSignal(view == ActiveView.Board);
        _towerViewButton.SetPressedNoSignal(view == ActiveView.Tower);
        _chainLayerButton.SetPressedNoSignal(_showChainLayer);
        _airlineTagLayerButton.SetPressedNoSignal(_showAirlineTagLayer);
        _viewLabel.Text = view == ActiveView.Board ? "[보드]" : "[관제탑]";
    }

    private void ToggleChainLayer()
    {
        _showChainLayer = !_showChainLayer;
        _chainLayerButton.SetPressedNoSignal(_showChainLayer);
        _slotBoard.SetChainLayerVisible(_showChainLayer);
    }

    private void ToggleAirlineTagLayer()
    {
        _showAirlineTagLayer = !_showAirlineTagLayer;
        _airlineTagLayerButton.SetPressedNoSignal(_showAirlineTagLayer);
        _slotBoard.SetAirlineTagLayerVisible(_showAirlineTagLayer);
    }

    private void ToggleViewFromKeyboard()
    {
        SetView(_activeView == ActiveView.Board ? ActiveView.Tower : ActiveView.Board);
        if (!string.IsNullOrWhiteSpace(_selectedFlightNumber) && _activeView == ActiveView.Tower)
        {
            _towerView.FocusFlight(_selectedFlightNumber);
        }
    }

    private void ConfigureHudButtonFocus()
    {
        foreach (var button in new[] { _pauseButton, _oneXButton, _fourXButton, _sixteenXButton, _towerViewButton, _boardViewButton, _chainLayerButton, _airlineTagLayerButton, _zoom15Button, _zoom30Button, _zoom60Button })
        {
            button.FocusMode = FocusModeEnum.None;
        }
    }

    private void RebuildDetailPanelLayout()
    {
        var detailVBox = GetNode<VBoxContainer>("HudMargin/HudVBox/ContentPanel/ContentMargin/ContentSplit/DetailPanel/DetailScroll/DetailMargin/DetailVBox");
        var statusLabel = detailVBox.GetNode<Label>("StatusLabel");
        var aircraftLabel = detailVBox.GetNode<Label>("AircraftLabel");
        var slotLabel = detailVBox.GetNode<Label>("SlotLabel");
        var linkLabel = detailVBox.GetNode<Label>("LinkLabel");
        var waitingLabel = detailVBox.GetNode<Label>("WaitingLabel");
        var passengerLabel = detailVBox.GetNode<Label>("PassengerLabel");
        var satisfactionLabel = detailVBox.GetNode<Label>("SatisfactionLabel");
        var previewLabel = detailVBox.GetNode<Label>("PreviewLabel");
        slotLabel.Text = "활주로 배정";
        linkLabel.Text = "기체·게이트";
        waitingLabel.Text = "지상 대기";
        passengerLabel.Text = "탑승 현황";
        satisfactionLabel.Text = "승객 만족";
        previewLabel.Text = "재배정 영향";
        var existingChildren = detailVBox.GetChildren().Cast<Node>().ToArray();
        foreach (var child in existingChildren)
        {
            detailVBox.RemoveChild(child);
        }

        _selectionTitleLabel.AddThemeFontSizeOverride("font_size", 20);
        _selectionTitleLabel.Modulate = new Color("#F4F7FB");
        _detailHintLabel.Modulate = new Color("#8EA0BA");
        detailVBox.AddChild(_selectionTitleLabel);
        detailVBox.AddChild(_detailHintLabel);

        _detailSectionHeaders.Clear();
        _detailSectionBodies.Clear();
        _detailSectionTitles.Clear();

        _detailPanelToggleButton = CreateDisclosureHeaderButton("정보 패널");
        _detailPanelToggleButton.Pressed += ToggleDetailColumnCollapse;
        detailVBox.AddChild(_detailPanelToggleButton);
        AddDetailSection(detailVBox, DetailSectionFlightInfo, "편 정보", new[]
        {
            CreateDetailRow(statusLabel, _statusValueLabel, out _statusBadgePanel),
            CreateDetailRow(_inboundStatusLabel, _inboundStatusValueLabel),
            CreateDetailRow(aircraftLabel, _aircraftValueLabel),
        });
        AddDetailSection(detailVBox, DetailSectionAssignment, "배정 (활주로·게이트)", new[]
        {
            CreateDetailRow(slotLabel, _slotValueLabel),
            CreateDetailRow(linkLabel, _linkValueLabel),
            CreateDetailRow(_contractLabel, _contractValueLabel),
        });
        AddDetailSection(detailVBox, DetailSectionGround, "지상 대기·탑승 현황", new[]
        {
            CreateDetailRow(waitingLabel, _waitingValueLabel, out _waitingWarnPanel),
            CreateDetailRow(passengerLabel, _passengerValueLabel),
            CreateDetailRow(satisfactionLabel, _satisfactionValueLabel),
        });
        AddDetailSection(detailVBox, DetailSectionPreview, "프리뷰", new[]
        {
            CreateDetailRow(previewLabel, _previewValueLabel),
        });

        _recoveryQueuePanel = new RecoveryQueuePanelControl();
        _recoveryQueueStack = new VBoxContainer
        {
            Visible = false,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        _recoveryQueueHeaderButton = CreateDisclosureHeaderButton("복구 큐");
        _recoveryQueueHeaderButton.Pressed += ToggleRecoveryQueueSection;
        _recoveryQueueStack.AddChild(_recoveryQueueHeaderButton);
        _recoveryQueueBody = new MarginContainer();
        _recoveryQueueBody.AddThemeConstantOverride("margin_top", 4);
        _recoveryQueueBody.AddChild(_recoveryQueuePanel);
        _recoveryQueueStack.AddChild(_recoveryQueueBody);
        detailVBox.AddChild(_recoveryQueueStack);
        BuildDiversionPanel(detailVBox);
        RefreshDisclosureControls(animate: true);
    }

    private void BuildDiversionPanel(VBoxContainer parent)
    {
        _diversionPanel = new PanelContainer
        {
            Visible = false,
            CustomMinimumSize = new Vector2(0, 136),
        };
        _diversionPanel.AddThemeStyleboxOverride("panel", CreateFlatPanel(new Color("#121D28"), new Color("#E5A93D")));

        var margin = new MarginContainer();
        margin.AddThemeConstantOverride("margin_left", 10);
        margin.AddThemeConstantOverride("margin_top", 9);
        margin.AddThemeConstantOverride("margin_right", 10);
        margin.AddThemeConstantOverride("margin_bottom", 9);
        _diversionPanel.AddChild(margin);

        var root = new VBoxContainer();
        root.AddThemeConstantOverride("separation", 8);
        margin.AddChild(root);

        _diversionTitleLabel = new Label
        {
            Text = "다이버전 요청",
            ThemeTypeVariation = "HeaderSmall",
        };
        _diversionTitleLabel.AddThemeColorOverride("font_color", new Color("#FFD166"));
        root.AddChild(_diversionTitleLabel);

        _diversionBodyLabel = new Label
        {
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            Text = string.Empty,
        };
        _diversionBodyLabel.AddThemeFontSizeOverride("font_size", 13);
        _diversionBodyLabel.AddThemeColorOverride("font_color", new Color("#D9E4F2"));
        root.AddChild(_diversionBodyLabel);

        var actions = new HBoxContainer();
        actions.AddThemeConstantOverride("separation", 8);
        root.AddChild(actions);

        _diversionAcceptButton = new Button
        {
            Text = "수락",
            FocusMode = FocusModeEnum.None,
            CustomMinimumSize = new Vector2(72, 30),
        };
        _diversionRejectButton = new Button
        {
            Text = "거절",
            FocusMode = FocusModeEnum.None,
            CustomMinimumSize = new Vector2(72, 30),
        };
        _diversionAcceptButton.Pressed += AcceptActiveDiversion;
        _diversionRejectButton.Pressed += RejectActiveDiversion;
        actions.AddChild(_diversionAcceptButton);
        actions.AddChild(_diversionRejectButton);

        parent.AddChild(_diversionPanel);
    }

    private void CreateDaySummaryOverlay()
    {
        _daySummaryPanel = new PanelContainer
        {
            Visible = false,
            MouseFilter = MouseFilterEnum.Stop,
        };
        _daySummaryPanel.SetAnchorsPreset(LayoutPreset.Center);
        _daySummaryPanel.CustomMinimumSize = new Vector2(760, 560);
        _daySummaryPanel.OffsetLeft = -380;
        _daySummaryPanel.OffsetTop = -280;
        _daySummaryPanel.OffsetRight = 380;
        _daySummaryPanel.OffsetBottom = 280;
        _daySummaryPanel.AddThemeStyleboxOverride("panel", CreateFlatPanel(new Color(0.06f, 0.09f, 0.13f, 0.96f), new Color("#46688F")));

        var margin = new MarginContainer();
        margin.AddThemeConstantOverride("margin_left", 24);
        margin.AddThemeConstantOverride("margin_top", 22);
        margin.AddThemeConstantOverride("margin_right", 24);
        margin.AddThemeConstantOverride("margin_bottom", 22);
        _daySummaryPanel.AddChild(margin);

        var root = new VBoxContainer();
        root.AddThemeConstantOverride("separation", 14);
        margin.AddChild(root);

        _daySummaryTitleLabel = CreateSummaryLabel(28, new Color("#F4F7FB"));
        root.AddChild(_daySummaryTitleLabel);

        _daySummaryMetricsLabel = CreateSummaryLabel(16, new Color("#DCE6F5"));
        root.AddChild(_daySummaryMetricsLabel);

        _daySummaryIncidentsLabel = CreateSummaryLabel(14, new Color("#C9D4E5"));
        root.AddChild(_daySummaryIncidentsLabel);

        _daySummaryContributionLabel = CreateSummaryLabel(15, new Color("#F7D693"));
        root.AddChild(_daySummaryContributionLabel);

        _daySummaryAirlinesLabel = CreateSummaryLabel(14, new Color("#C9D4E5"));
        root.AddChild(_daySummaryAirlinesLabel);

        var buttons = new HBoxContainer();
        buttons.Alignment = BoxContainer.AlignmentMode.End;
        buttons.AddThemeConstantOverride("separation", 10);
        root.AddChild(buttons);

        _daySummaryReplayButton = CreateSummaryButton("리플레이 저장");
        _daySummaryNextDayButton = CreateSummaryButton("다음 날 ▶");
        _daySummaryReplayButton.Pressed += SaveReplayCopy;
        _daySummaryNextDayButton.Pressed += StartNextDay;
        buttons.AddChild(_daySummaryReplayButton);
        buttons.AddChild(_daySummaryNextDayButton);
        AddChild(_daySummaryPanel);
    }

    private void CreateScenarioSelector(string selectedScenarioPath)
    {
        var topBar = GetNode<HBoxContainer>("HudMargin/HudVBox/TopBar");
        _scenarioSelect = new OptionButton
        {
            CustomMinimumSize = new Vector2(132, 28),
            FocusMode = FocusModeEnum.None,
            ClipText = true,
            TooltipText = "시나리오 선택",
        };

        _scenarioPathsByItem.Clear();
        var scenariosDirectory = Path.Combine(_projectRoot, "data", "scenarios");
        var scenarioPaths = Directory.Exists(scenariosDirectory)
            ? Directory.GetFiles(scenariosDirectory, "*.json").OrderBy(path => path, StringComparer.OrdinalIgnoreCase).ToArray()
            : Array.Empty<string>();

        var selectedIndex = 0;
        foreach (var scenarioPath in scenarioPaths)
        {
            var index = _scenarioSelect.ItemCount;
            var label = ScenarioDescriptionCatalog.FormatSelectorLabel(Path.GetFileNameWithoutExtension(scenarioPath));
            _scenarioSelect.AddItem(label, index);
            _scenarioPathsByItem[index] = scenarioPath;
            if (string.Equals(Path.GetFullPath(scenarioPath), Path.GetFullPath(selectedScenarioPath), StringComparison.OrdinalIgnoreCase))
            {
                selectedIndex = index;
            }
        }

        if (_scenarioSelect.ItemCount == 0)
        {
            _scenarioSelect.AddItem("scenario 없음");
            _scenarioSelect.Disabled = true;
        }
        else
        {
            _scenarioSelect.Select(selectedIndex);
        }

        var viewButtonsIndex = topBar.GetChildren().Cast<Node>().ToList().FindIndex(node => node.Name == "ViewButtons");
        if (viewButtonsIndex >= 0)
        {
            topBar.AddChild(_scenarioSelect);
            topBar.MoveChild(_scenarioSelect, viewButtonsIndex);
        }
        else
        {
            topBar.AddChild(_scenarioSelect);
        }
    }

    private void OnScenarioSelected(long selectedIndex)
    {
        if (!_scenarioPathsByItem.TryGetValue((int)selectedIndex, out var scenarioPath))
        {
            return;
        }

        RestartSessionWithScenario(scenarioPath);
    }

    private void RestartSessionWithScenario(string scenarioPath, int? seed = null, string? toastMessage = null)
    {
        if (!File.Exists(scenarioPath))
        {
            PushUiToast($"시나리오 파일 없음: {Path.GetFileName(scenarioPath)}", isError: true);
            return;
        }

        try
        {
            var options = CreateOptionsForScenario(scenarioPath, seed);
            StartGameplaySession(
                options,
                campaignMode: false,
                toastMessage: toastMessage ?? $"시나리오 전환: {Path.GetFileNameWithoutExtension(scenarioPath)}",
                applyStartupAutomation: false);
        }
        catch (Exception exception)
        {
            PushUiToast($"시나리오 전환 실패: {exception.Message}", isError: true);
        }
    }

    private void StartNextDay()
    {
        if (_isCampaignMode)
        {
            _daySummaryPanel.Visible = false;
            _daySummaryShown = false;
            DisposeCurrentSession();
            ShowDayBriefingForAirport(_campaignAirportId);
            return;
        }

        var scenarioPath = _session?.ScenarioPath;
        if (string.IsNullOrWhiteSpace(scenarioPath))
        {
            PushUiToast("다음 날을 시작할 세션이 없습니다.", isError: true);
            return;
        }

        var scenarioName = Path.GetFileNameWithoutExtension(scenarioPath);
        RestartSessionWithScenario(
            scenarioPath,
            CreateNextDaySeed(),
            $"다음 날 준비: {scenarioName} — 시나리오 선택기에서 다른 하루도 고를 수 있습니다.");
    }

    private int CreateNextDaySeed()
    {
        unchecked
        {
            _nextDaySeedNonce++;
            return DateTime.UtcNow.Ticks.GetHashCode() ^ _nextDaySeedNonce ^ 20260705;
        }
    }

    private GameSimulationSessionOptions CreateOptionsForScenario(string scenarioPath, int? seed = null)
    {
        var sessionId = DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fffffff");
        var sessionDirectory = SessionLogPaths.CreateSessionDirectory(_logsRoot, sessionId);
        return new GameSimulationSessionOptions(
            scenarioPath,
            Path.Combine(sessionDirectory, "sim.jsonl"),
            Path.Combine(sessionDirectory, "replay.json"),
            SceneFilePath,
            _runtimeVersion,
            seed: seed ?? 20260705,
            initialSpeed: SimulationSpeed.OneX,
            allowLegacyPostOccupancyStandReassign: false);
    }

    private static Label CreateSummaryLabel(int fontSize, Color color)
    {
        var label = new Label
        {
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            Modulate = color,
        };
        label.AddThemeFontSizeOverride("font_size", fontSize);
        return label;
    }

    private static Button CreateSummaryButton(string text)
    {
        return new Button
        {
            Text = text,
            FocusMode = FocusModeEnum.None,
            CustomMinimumSize = new Vector2(120, 32),
        };
    }

    private void TryShowDaySummary()
    {
        if (_session is null || !_session.IsComplete || _daySummaryShown)
        {
            return;
        }

        _daySummaryShown = true;
        var summary = _session.BuildDaySummary(_campaignSave?.ActiveContracts);
        PersistCampaignDaySummary(summary);
        _daySummaryTitleLabel.Text = $"{summary.ScenarioId.ToUpperInvariant()} 운영 종료        등급 {summary.ReputationGrade}";
        _daySummaryMetricsLabel.Text =
            $"OTP {summary.OtpPercent}%  │ 평균 지연 {summary.AverageDelayMinutes:0.0}m  │ 최대 지연 {summary.MaximumDelayMinutes}m\n" +
            $"커퓨 위반 {summary.CurfewViolationCount}  │ 만족도 {summary.AverageSatisfaction}  │ 수익 {FormatCurrency(summary.Revenue)}";
        _daySummaryIncidentsLabel.Text = summary.Incidents.Count == 0
            ? "오늘의 사건\n- WARN/ERROR 이벤트 없음"
            : $"오늘의 사건\n{string.Join("\n", summary.Incidents.Select(incident => $"- {incident.Time:hh\\:mm} {incident.Title}"))}";
        _daySummaryContributionLabel.Text = $"당신의 기여\n재배정 {summary.ReassignmentCount}회로 지연 {summary.SavedDelayMinutes}분 절약";
        _daySummaryAirlinesLabel.Text = summary.Airlines.Count == 0
            ? $"평판 {summary.ReputationScore} · 항공사별 만족 데이터 없음"
            : $"평판 {summary.ReputationScore}\n{string.Join("  │  ", summary.Airlines.Select(airline => $"{airline.AirlineCode} {airline.Band}({airline.AverageSatisfaction})"))}";
        _metricsLabel.Text = $"OTP {summary.OtpPercent}%   만족 {summary.AverageSatisfaction}   평판 {summary.ReputationScore}";
        _daySummaryPanel.Visible = true;
        _daySummaryPanel.MoveToFront();
        AnimateDaySummaryOnce();
    }

    private void SaveReplayCopy()
    {
        if (_session is null || string.IsNullOrWhiteSpace(_session.ReplayPath) || !File.Exists(_session.ReplayPath))
        {
            PushUiToast("저장할 리플레이가 없습니다.", isError: true);
            return;
        }

        var target = Path.Combine(_logsRoot, $"replay-saved-{DateTime.Now:yyyyMMdd-HHmmss}.json");
        File.Copy(_session.ReplayPath, target, overwrite: true);
        PushUiToast($"리플레이 저장: {Path.GetFileName(target)}", isError: false);
    }

    private void AnimateDaySummaryOnce()
    {
        _daySummaryPanel.Modulate = new Color(1, 1, 1, 0);
        var tween = CreateTween();
        tween.TweenProperty(_daySummaryPanel, "modulate:a", 1.0f, 0.15d);
        tween.TweenProperty(_daySummaryMetricsLabel, "modulate:a", 0.15f, 0.08d);
        tween.TweenProperty(_daySummaryMetricsLabel, "modulate:a", 1.0f, 0.08d);
    }

    private void AddDetailSection(VBoxContainer parent, string key, string title, IEnumerable<Node> rows)
    {
        if (!_detailSectionExpanded.ContainsKey(key))
        {
            _detailSectionExpanded[key] = true;
        }

        _detailSectionTitles[key] = title;

        var header = CreateDisclosureHeaderButton(title);
        header.Pressed += () => ToggleDetailSection(key);
        _detailSectionHeaders[key] = header;
        parent.AddChild(header);

        var grid = new GridContainer
        {
            Columns = 1,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        grid.AddThemeConstantOverride("h_separation", 10);
        grid.AddThemeConstantOverride("v_separation", 6);
        _detailSectionBodies[key] = grid;
        parent.AddChild(grid);

        foreach (var row in rows)
        {
            grid.AddChild(row);
        }
    }

    private Button CreateDisclosureHeaderButton(string title)
    {
        var button = GD.Load<PackedScene>("res://Controls/DisclosureHeader.tscn").Instantiate<Button>();
        button.Text = $"▾ {title}";
        button.MouseFilter = MouseFilterEnum.Stop;
        button.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        button.AddThemeColorOverride("font_color", new Color("#C9D4E5"));
        button.AddThemeColorOverride("font_hover_color", new Color("#FFFFFF"));
        return button;
    }

    private Button CreateDetailCollapsedStripButton()
    {
        var button = new Button
        {
            Visible = false,
            Text = "▸\n⚠ 0\n↻ 0",
            Flat = true,
            FocusMode = FocusModeEnum.None,
            MouseFilter = MouseFilterEnum.Stop,
            CustomMinimumSize = new Vector2(DetailColumnCollapsedWidth, 0),
            SizeFlagsVertical = SizeFlags.ExpandFill,
            TooltipText = "정보 패널 펼치기",
        };
        button.AddThemeFontSizeOverride("font_size", 12);
        button.AddThemeColorOverride("font_color", new Color("#C9D4E5"));
        button.AddThemeColorOverride("font_hover_color", new Color("#FFFFFF"));
        return button;
    }

    private void ToggleDetailColumnCollapse()
    {
        SetDetailColumnCollapsed(!_detailColumnCollapsed);
    }

    private void ExpandDetailPanelFromStrip()
    {
        SetDetailColumnCollapsed(false);
    }

    private void SetDetailColumnCollapsed(bool collapsed)
    {
        _detailColumnCollapsed = collapsed;
        RefreshDetailColumnChrome();
        RefreshLayoutSizing();
    }

    private void RefreshDetailColumnChrome()
    {
        if (_detailScroll is not null)
        {
            _detailScroll.Visible = !_detailColumnCollapsed;
        }

        if (_detailCollapsedStripButton is not null)
        {
            _detailCollapsedStripButton.Visible = _detailColumnCollapsed;
            _detailCollapsedStripButton.Text = $"▸\n⚠ {_warningCenter.Count}\n↻ {_recoveryQueueItemCount}";
        }

        if (_detailPanelToggleButton is not null)
        {
            _detailPanelToggleButton.Text = _detailColumnCollapsed
                ? "▸ 정보 패널"
                : $"▾ 정보 패널 ({Math.Round(_detailColumnWidth)}px)";
            _detailPanelToggleButton.TooltipText = _detailColumnCollapsed ? "정보 패널 펼치기" : "정보 패널 접기";
        }
    }

    private void ToggleDetailSection(string key)
    {
        if (_recoveryQueueExpanded)
        {
            _recoveryQueueExpanded = false;
        }
        else
        {
            _detailSectionExpanded[key] = !_detailSectionExpanded.GetValueOrDefault(key, true);
        }

        RefreshDisclosureControls(animate: true);
    }

    private void ToggleRecoveryQueueSection()
    {
        if (!_recoveryQueueActive)
        {
            return;
        }

        _recoveryQueueExpanded = !_recoveryQueueExpanded;
        RefreshDisclosureControls();
    }

    private void RefreshRecoveryQueueStack(RecoveryQueueSnapshot snapshot)
    {
        _recoveryQueueActive = snapshot.IsActive && snapshot.Items.Count > 0;
        _recoveryQueueItemCount = snapshot.Items.Count;
        if (!_recoveryQueueActive)
        {
            _recoveryQueueExpanded = false;
        }

        RefreshDisclosureControls();
    }

    private void RefreshDisclosureControls(bool animate = false)
    {
        var stackFocus = _recoveryQueueActive && _recoveryQueueExpanded;
        foreach (var (key, body) in _detailSectionBodies)
        {
            var expanded = _detailSectionExpanded.GetValueOrDefault(key, true);
            var visible = expanded && !stackFocus;
            SetDisclosureBodyVisible(body, visible, animate);

            if (_detailSectionHeaders.TryGetValue(key, out var header))
            {
                var title = _detailSectionTitles.GetValueOrDefault(key, key);
                header.Text = $"{(visible ? "▾" : "▸")} {title}";
                header.TooltipText = visible ? "접기" : "펼치기";
            }
        }

        if (_recoveryQueueStack is not null)
        {
            _recoveryQueueStack.Visible = _recoveryQueueActive;
        }

        if (_recoveryQueueHeaderButton is not null)
        {
            _recoveryQueueHeaderButton.Text = $"{(_recoveryQueueExpanded ? "▾" : "▸")} 복구 큐 ({_recoveryQueueItemCount})";
            _recoveryQueueHeaderButton.TooltipText = _recoveryQueueExpanded ? "복구 큐 접기" : "복구 큐 펼치기";
        }

        if (_recoveryQueueBody is not null)
        {
            SetDisclosureBodyVisible(_recoveryQueueBody, _recoveryQueueActive && _recoveryQueueExpanded, animate);
        }

        if (_recoveryQueuePanel is not null)
        {
            _recoveryQueuePanel.Visible = _recoveryQueueActive && _recoveryQueueExpanded;
        }
    }

    private void SetDisclosureBodyVisible(Control body, bool visible, bool animate)
    {
        var now = GetNowSeconds();
        if (_disclosureAnimationsUntil.TryGetValue(body, out var untilSeconds) && untilSeconds > now && !animate)
        {
            return;
        }

        if (!animate)
        {
            _disclosureAnimationsUntil.Remove(body);
            body.Visible = visible;
            body.Modulate = WithAlpha(body.Modulate, 1.0f);
            return;
        }

        if (body.Visible == visible && body.Modulate.A >= 0.99f)
        {
            return;
        }

        _disclosureAnimationsUntil[body] = now + 0.12d;
        var tween = CreateTween();
        if (visible)
        {
            body.Visible = true;
            body.Modulate = WithAlpha(body.Modulate, 0.0f);
            tween.TweenProperty(body, "modulate:a", 1.0f, 0.10d);
            tween.Finished += () => _disclosureAnimationsUntil.Remove(body);
            return;
        }

        body.Modulate = WithAlpha(body.Modulate, 1.0f);
        tween.TweenProperty(body, "modulate:a", 0.0f, 0.10d);
        tween.Finished += () =>
        {
            body.Visible = false;
            body.Modulate = WithAlpha(body.Modulate, 1.0f);
            _disclosureAnimationsUntil.Remove(body);
        };
    }

    private static Color WithAlpha(Color color, float alpha)
    {
        return new Color(color.R, color.G, color.B, alpha);
    }

    private Node CreateDetailRow(Label label, Label valueLabel)
    {
        return CreateDetailRow(label, valueLabel, out _);
    }

    private Node CreateDetailRow(Label label, Label valueLabel, out PanelContainer panel)
    {
        StyleDetailLabel(label);
        StyleDetailValue(valueLabel);

        var pair = new HBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        pair.AddChild(label);
        panel = new PanelContainer
        {
            CustomMinimumSize = new Vector2(132, 0),
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        panel.AddThemeStyleboxOverride("panel", CreateFlatPanel(new Color(0.07f, 0.10f, 0.15f, 0.46f), new Color(0.20f, 0.28f, 0.39f, 0.55f)));
        panel.AddChild(valueLabel);
        pair.AddChild(panel);
        return pair;
    }

    private static void StyleDetailLabel(Label label)
    {
        label.CustomMinimumSize = new Vector2(58, 0);
        label.Modulate = new Color("#7D8EA8");
        label.AddThemeFontSizeOverride("font_size", 11);
    }

    private static void StyleDetailValue(Label label)
    {
        label.Modulate = new Color("#E8EEF7");
        label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        label.AddThemeFontSizeOverride("font_size", 12);
    }

    private static StyleBoxFlat CreateFlatPanel(Color background, Color border)
    {
        return new StyleBoxFlat
        {
            BgColor = background,
            BorderColor = border,
            BorderWidthLeft = 1,
            BorderWidthTop = 1,
            BorderWidthRight = 1,
            BorderWidthBottom = 1,
            CornerRadiusTopLeft = 5,
            CornerRadiusTopRight = 5,
            CornerRadiusBottomLeft = 5,
            CornerRadiusBottomRight = 5,
            ContentMarginLeft = 7,
            ContentMarginTop = 4,
            ContentMarginRight = 7,
            ContentMarginBottom = 4,
        };
    }

    private void SetBoardZoom(BoardZoomLevel zoom)
    {
        var centerTime = _slotBoard.GetViewportCenterTime(_boardHorizontalOffset, _boardScroll.Size.X);
        _slotBoard.SetZoom(zoom);
        RefreshBoardScrollRange();

        var targetScroll = _slotBoard.GetScrollXForCenterTime(centerTime, _boardScroll.Size.X);
        SetBoardHorizontalOffset(targetScroll);
        RefreshBoardZoomButtons();
    }

    private void RefreshLayoutSizing()
    {
        if (_topBar is null || _contentSplit is null || _viewStack is null || _boardScroll is null || _detailPanel is null)
        {
            return;
        }

        _topBar.CustomMinimumSize = new Vector2(0, TopHudHeight);
        _viewStack.CustomMinimumSize = Vector2.Zero;
        _viewStack.ClipContents = true;
        _boardScroll.CustomMinimumSize = Vector2.Zero;
        _boardScroll.ClipContents = true;
        RefreshBoardScrollRange();
        var availableWidth = _contentSplit.Size.X;
        var targetWidth = _detailColumnCollapsed ? DetailColumnCollapsedWidth : _detailColumnWidth;
        _detailPanel.CustomMinimumSize = new Vector2(_detailColumnCollapsed ? DetailColumnCollapsedWidth : DetailColumnMinWidth, 0);
        _contentSplit.AddThemeConstantOverride("separation", 10);
        if (availableWidth > targetWidth)
        {
            _contentSplit.SplitOffset = (int)Math.Max(0.0f, availableWidth - targetWidth);
        }

        RefreshDetailColumnChrome();
    }

    private void SelectFlight(string flightNumber)
    {
        if (_detailColumnCollapsed)
        {
            SetDetailColumnCollapsed(false);
        }

        _selectedFlightNumber = flightNumber;
        RefreshViewsAndDetails();
    }

    private void ConfirmRecoveryQueue(IReadOnlyList<string> orderedFlights)
    {
        if (_session is null)
        {
            return;
        }

        var result = _session.ConfirmRecoveryQueue(orderedFlights);
        if (!result.Applied)
        {
            PushUiToast($"복구 큐 확정 실패: {result.RejectionReason}", isError: true);
            return;
        }

        PushUiToast($"복구 큐 확정: {result.Assignments.Count}편 자동 배정", isError: false);
        ClearDragState();
        RefreshViewsAndDetails();
    }

    private void AcceptActiveDiversion()
    {
        if (_session is null || string.IsNullOrWhiteSpace(_activeDiversionRequestId))
        {
            return;
        }

        var requestId = _activeDiversionRequestId;
        var result = _session.AcceptDiversion(requestId);
        if (!result.Applied)
        {
            PushUiToast($"다이버전 수락 실패: {result.RejectionReason}", isError: true);
            return;
        }

        var slotText = result.AssignedSlot.HasValue ? result.AssignedSlot.Value.ToString(@"hh\:mm") : "--:--";
        _activeDiversionRequestId = null;
        RemoveActiveDiversionToast();
        PushUiToast($"다이버전 수락: {requestId} → {slotText}", isError: false);
        RefreshViewsAndDetails();
    }

    private void RejectActiveDiversion()
    {
        if (_session is null || string.IsNullOrWhiteSpace(_activeDiversionRequestId))
        {
            return;
        }

        var requestId = _activeDiversionRequestId;
        var result = _session.RejectDiversion(requestId);
        if (!result.Applied)
        {
            PushUiToast($"다이버전 거절 실패: {result.RejectionReason}", isError: true);
            return;
        }

        _activeDiversionRequestId = null;
        RemoveActiveDiversionToast();
        PushUiToast($"다이버전 거절: {requestId}", isError: false);
        RefreshViewsAndDetails();
    }

    private void BeginDrag(string flightNumber)
    {
        if (_session is null)
        {
            return;
        }

        _dragFlightNumber = flightNumber;
        _dragSlotTime = null;
        _dragRejectionReason = null;
        _isRotationShiftDrag = false;
        _slotPreviews = _session.BuildSlotPreviewMap(flightNumber);
        _selectedFlightNumber = flightNumber;
        RefreshViewsAndDetails();
    }

    private void BeginStandDrag(string flightNumber)
    {
        if (_session is null)
        {
            return;
        }

        _dragFlightNumber = flightNumber;
        _dragSlotTime = null;
        _dragStandId = null;
        _dragRejectionReason = null;
        _isRotationShiftDrag = false;
        _slotPreviews = Array.Empty<BoardSlotPreview>();
        _standPreviews = _session.BuildStandPreviewMap(flightNumber);
        _selectedFlightNumber = flightNumber;
        AddDiagnosticLine($"drag start {flightNumber} ({FindCurrentStandId(flightNumber) ?? "stand ?"})");
        ShowDragTooltip("↕ 스탠드 변경");
        RefreshViewsAndDetails();
    }

    private void ShowLockedStandHint(string flightNumber)
    {
        _selectedFlightNumber = flightNumber;
        ShowDragTooltip("착륙한 기체의 스탠드는 고정 — 출발을 미루려면 활주로 행의 ▲편명을 끄세요");
        RefreshViewsAndDetails();
    }

    private void BeginRotationShiftDrag(string flightNumber)
    {
        if (_session is null)
        {
            return;
        }

        _dragFlightNumber = flightNumber;
        _dragSlotTime = null;
        _dragStandId = null;
        _dragRejectionReason = null;
        _isRotationShiftDrag = true;
        _slotPreviews = _session.BuildRotationShiftPreviewMap(flightNumber);
        _standPreviews = Array.Empty<StandReassignPreview>();
        _selectedFlightNumber = flightNumber;
        ShowDragTooltip("↔ 시간 이동");
        RefreshViewsAndDetails();
    }

    private void UpdateDragPreview(TimeSpan? slotTime, Vector2 position)
    {
        ShowDragModeBadge(_isRotationShiftDrag ? "↔ 시간 이동" : "↔ 슬롯 배정", position);
        _dragSlotTime = slotTime;
        _dragStandId = null;
        _dragRejectionReason = null;

        if (_dragSlotTime.HasValue)
        {
            var preview = _slotPreviews.FirstOrDefault(item => item.SlotTime == _dragSlotTime.Value);
            _dragRejectionReason = preview?.RejectionReason;
        }

        RefreshBoardDragStateOnly();
    }

    private void UpdateStandDragPreview(string? standId, Vector2 position)
    {
        ShowDragModeBadge("↕ 스탠드 변경", position);
        _dragStandId = standId;
        _dragSlotTime = null;
        _dragRejectionReason = null;

        if (!string.IsNullOrWhiteSpace(_dragStandId))
        {
            var preview = _standPreviews.FirstOrDefault(item => string.Equals(item.StandId, _dragStandId, StringComparison.OrdinalIgnoreCase));
            _dragRejectionReason = preview?.RejectionReason;
            AddDiagnosticLine(preview is null
                ? $"stand preview {_dragStandId} -> 거부: preview 없음"
                : preview.CanApply
                    ? $"stand preview {_dragStandId} -> 가능 ({FormatPenaltyReason(preview.PenaltyMinutes, preview.PenaltyReason)})"
                    : $"stand preview {_dragStandId} -> 거부: {preview.RejectionReason ?? "이유 없음"}");
        }
        else
        {
            AddDiagnosticLine("stand preview 없음 -> 거부: 대상 행 판정 실패");
        }

        RefreshBoardDragStateOnly();
    }

    private void CommitDragIfPossible(TimeSpan? slotTime)
    {
        if (_session is null || string.IsNullOrWhiteSpace(_dragFlightNumber) || !slotTime.HasValue)
        {
            ClearDragState();
            RefreshViewsAndDetails();
            return;
        }

        var preview = _slotPreviews.FirstOrDefault(item => item.SlotTime == slotTime.Value);
        if (preview is null || !preview.CanApply)
        {
            PushUiToast(preview?.RejectionReason ?? "이 슬롯에는 배치할 수 없습니다.", isError: true);
            ClearDragState();
            RefreshViewsAndDetails();
            return;
        }

        var result = _session.ApplyReassign(_dragFlightNumber, slotTime.Value);
        if (result.Applied)
        {
            PushUiToast($"재배정 완료: {_dragFlightNumber} → {slotTime.Value:hh\\:mm}", isError: false);
        }
        else
        {
            PushUiToast(result.RejectionReason ?? "재배정이 거부되었습니다.", isError: true);
        }

        _selectedFlightNumber = _dragFlightNumber;
        ClearDragState();
        RefreshViewsAndDetails();
    }

    private void CommitRotationShiftIfPossible(TimeSpan? slotTime)
    {
        if (_session is null || string.IsNullOrWhiteSpace(_dragFlightNumber) || !slotTime.HasValue)
        {
            ClearDragState();
            RefreshViewsAndDetails();
            return;
        }

        var preview = _slotPreviews.FirstOrDefault(item => item.SlotTime == slotTime.Value);
        if (preview is null || !preview.CanApply)
        {
            PushUiToast(preview?.RejectionReason ?? "이 위치로 로테이션을 이동할 수 없습니다.", isError: true);
            ClearDragState();
            RefreshViewsAndDetails();
            return;
        }

        var result = _session.ApplyShiftRotationToArrivalSlot(_dragFlightNumber, slotTime.Value);
        if (result.Applied)
        {
            PushUiToast($"로테이션 시프트 완료: {_dragFlightNumber} → {slotTime.Value:hh\\:mm}", isError: false);
        }
        else
        {
            PushUiToast(result.RejectionReason ?? "로테이션 시프트가 거부되었습니다.", isError: true);
        }

        _selectedFlightNumber = _dragFlightNumber;
        ClearDragState();
        RefreshViewsAndDetails();
    }

    private void CommitStandDragIfPossible(string? standId, Vector2 position)
    {
        if (_session is null || string.IsNullOrWhiteSpace(_dragFlightNumber) || string.IsNullOrWhiteSpace(standId))
        {
            AddDiagnosticLine($"drop 무시: 대상 행 판정 실패({FormatVector(position)})");
            ClearDragState();
            RefreshViewsAndDetails();
            return;
        }

        var preview = _standPreviews.FirstOrDefault(item => string.Equals(item.StandId, standId, StringComparison.OrdinalIgnoreCase));
        if (preview is null || !preview.CanApply)
        {
            var rejectionReason = preview?.RejectionReason ?? "이 스탠드에는 배치할 수 없습니다.";
            AddDiagnosticLine($"drop 거부: {standId} -> {rejectionReason}");
            PushUiToast(rejectionReason, isError: true);
            ClearDragState();
            RefreshViewsAndDetails();
            return;
        }

        var result = _session.ApplyStandReassign(_dragFlightNumber, standId);
        if (result.Applied)
        {
            var suffix = result.PenaltyMinutes > 0 ? $" ({FormatPenaltyReason(result.PenaltyMinutes, result.PenaltyReason)})" : string.Empty;
            AddDiagnosticLine($"drop 적용: {_dragFlightNumber} -> {standId}{suffix}");
            PushUiToast($"스탠드 재배정 완료: {_dragFlightNumber} → {standId}{suffix}", isError: false);
        }
        else
        {
            var rejectionReason = result.RejectionReason ?? "스탠드 재배정이 거부되었습니다.";
            AddDiagnosticLine($"drop 거부: {standId} -> {rejectionReason}");
            PushUiToast(rejectionReason, isError: true);
        }

        _selectedFlightNumber = _dragFlightNumber;
        ClearDragState();
        RefreshViewsAndDetails();
    }

    private void RefreshViewsAndDetails()
    {
        if (_session is null)
        {
            return;
        }

        var startedAt = Time.GetTicksUsec();
        try
        {
            _boardSnapshot = _session.GetBoardSnapshot();
            if (string.IsNullOrWhiteSpace(_selectedFlightNumber) ||
                !_boardSnapshot.Flights.Any(flight => string.Equals(flight.FlightNumber, _selectedFlightNumber, StringComparison.OrdinalIgnoreCase)))
            {
                _selectedFlightNumber = _boardSnapshot.Flights
                    .OrderBy(flight => flight.SlotTime)
                    .FirstOrDefault()
                    ?.FlightNumber;
            }

            _slotBoard.SetContractRotationIds(BuildActiveContractRotationIds());
            ApplyStandGroupsToBoard();
            _slotBoard.SetBoardState(_boardSnapshot, _selectedFlightNumber, _dragFlightNumber, _dragSlotTime, _dragStandId, _dragRejectionReason, _slotPreviews, _standPreviews);
            RefreshBoardScrollRange();
            _towerView.SetTowerState(_towerLayout, _towerTracker?.BuildViewState(), _boardSnapshot, _selectedFlightNumber);
            var recoveryQueue = _session.BuildRecoveryQueue();
            _recoveryQueuePanel.SetQueue(recoveryQueue);
            RefreshRecoveryQueueStack(recoveryQueue);
            RefreshDiversionPanel();
            RefreshBoardZoomButtons();
            RefreshDetailPanel();
        }
        finally
        {
            _lastRefreshDurationMilliseconds = (Time.GetTicksUsec() - startedAt) / 1000.0d;
        }
    }

    private void RefreshBoardDragStateOnly()
    {
        if (_boardSnapshot is null)
        {
            RefreshViewsAndDetails();
            return;
        }

        _slotBoard.SetContractRotationIds(BuildActiveContractRotationIds());
        ApplyStandGroupsToBoard();
        _slotBoard.SetBoardState(_boardSnapshot, _selectedFlightNumber, _dragFlightNumber, _dragSlotTime, _dragStandId, _dragRejectionReason, _slotPreviews, _standPreviews);
    }

    private void ApplyStandGroupsToBoard()
    {
        _slotBoard.SetStandGroups(_towerLayout?.StandGroups);
        var collapsedGroups = ParseCaptureList(System.Environment.GetEnvironmentVariable("AIRPORTTYCOON_CAPTURE_COLLAPSED_STAND_GROUPS"));
        if (collapsedGroups.Count > 0)
        {
            _slotBoard.SetCollapsedStandGroups(collapsedGroups);
        }
    }

    private void RefreshDiversionPanel()
    {
        if (_session is null)
        {
            _activeDiversionRequestId = null;
            _diversionPanel.Visible = false;
            RemoveActiveDiversionToast();
            return;
        }

        var request = _session.GetDiversionRequests()
            .Where(item => item.IsVisible && item.Status == DiversionRequestStatus.Pending)
            .OrderBy(item => item.Definition.FuelDeadline)
            .FirstOrDefault();
        if (request is null)
        {
            _activeDiversionRequestId = null;
            _diversionPanel.Visible = false;
            RemoveActiveDiversionToast();
            return;
        }

        _activeDiversionRequestId = request.Definition.RequestId;
        var remaining = request.Definition.FuelDeadline - _session.CurrentTime;
        _diversionPanel.Visible = false;
        _diversionTitleLabel.Text = $"다이버전 요청 · {request.Definition.RequestId}";
        _diversionBodyLabel.Text =
            $"{request.Definition.Origin} 출발 {request.Definition.ArrivalFlightNumber}\n" +
            $"{request.Definition.AircraftTypeId} · {request.Definition.PassengerCount}명 · 연료 {FormatRemaining(remaining)}";
        PushDiversionDecisionToast(request, remaining);
    }

    private void RefreshDetailPanel()
    {
        var selectedFlight = _boardSnapshot?.Flights.FirstOrDefault(flight =>
            string.Equals(flight.FlightNumber, _selectedFlightNumber, StringComparison.OrdinalIgnoreCase));

        if (selectedFlight is null)
        {
            _selectionTitleLabel.Text = "편 선택 대기";
            _detailHintLabel.Text = "보드 블록 또는 관제탑 기체를 클릭하면 상세 정보가 표시됩니다.";
            _statusValueLabel.Text = "-";
            _inboundStatusValueLabel.Text = "-";
            _aircraftValueLabel.Text = "-";
            _slotValueLabel.Text = "-";
            _linkValueLabel.Text = "-";
            _contractValueLabel.Text = "-";
            _waitingValueLabel.Text = "-";
            _passengerValueLabel.Text = "-";
            _satisfactionValueLabel.Text = "-";
            _previewValueLabel.Text = "보드에서 드래그를 시작하면 영향 편 델타가 여기에 표시됩니다.";
            ApplyDetailPanelState(null);
            return;
        }

        var icon = selectedFlight.OperationType == RunwayOperationType.Arrival ? "▼" : "▲";
        _selectionTitleLabel.Text = $"{icon}{selectedFlight.FlightNumber}";
        _detailHintLabel.Text = $"{selectedFlight.RunwayId} · {selectedFlight.RotationId}";
        _statusValueLabel.Text = FormatDisplayStatus(selectedFlight.StatusText);
        _inboundStatusValueLabel.Text = BuildInboundStatusSummary(selectedFlight);
        _aircraftValueLabel.Text = selectedFlight.AircraftId;
        _slotValueLabel.Text = BuildRunwayTimingSummary(selectedFlight);
        _linkValueLabel.Text = BuildLinkSummary(selectedFlight);
        _contractValueLabel.Text = BuildContractSummary(selectedFlight);
        _waitingValueLabel.Text = selectedFlight.WaitingReason is null
            ? "지상 대기 없음"
            : selectedFlight.ExpectedWaitMinutes.HasValue
                ? $"{FormatWaitingReason(selectedFlight.WaitingReason)}, {FormatExpectedWait(selectedFlight.ExpectedWaitMinutes.Value)}"
                : $"{FormatWaitingReason(selectedFlight.WaitingReason)}, 해소 시각 계산 중";
        _passengerValueLabel.Text = BuildPassengerSummary(selectedFlight);
        _satisfactionValueLabel.Text = BuildSatisfactionSummary(selectedFlight);
        _previewValueLabel.Text = BuildPreviewSummary(selectedFlight.FlightNumber);
        ApplyDetailPanelState(selectedFlight);
    }

    private void ApplyDetailPanelState(BoardFlightSnapshot? selectedFlight)
    {
        if (_statusBadgePanel is not null)
        {
            var background = selectedFlight?.VisualStatus switch
            {
                BoardFlightVisualStatus.Delay => new Color(0.48f, 0.33f, 0.10f, 0.80f),
                BoardFlightVisualStatus.Danger => new Color(0.50f, 0.12f, 0.12f, 0.84f),
                BoardFlightVisualStatus.Waiting => new Color(0.42f, 0.30f, 0.09f, 0.84f),
                BoardFlightVisualStatus.Active => new Color(0.05f, 0.27f, 0.31f, 0.84f),
                BoardFlightVisualStatus.Done => new Color(0.09f, 0.13f, 0.20f, 0.76f),
                _ => new Color(0.09f, 0.18f, 0.28f, 0.78f),
            };
            var border = selectedFlight?.VisualStatus switch
            {
                BoardFlightVisualStatus.Delay or BoardFlightVisualStatus.Waiting => new Color("#E5A93D"),
                BoardFlightVisualStatus.Danger => new Color("#F09090"),
                BoardFlightVisualStatus.Active => new Color("#35C4D7"),
                _ => new Color("#46688F"),
            };
            _statusBadgePanel.AddThemeStyleboxOverride("panel", CreateFlatPanel(background, border));
        }

        if (_waitingWarnPanel is null)
        {
            return;
        }

        var hasWarning = selectedFlight?.WaitingReason is not null;
        _waitingWarnPanel.AddThemeStyleboxOverride("panel", hasWarning
            ? CreateFlatPanel(new Color(0.32f, 0.22f, 0.07f, 0.86f), new Color("#E5A93D"))
            : CreateFlatPanel(new Color(0.07f, 0.10f, 0.15f, 0.46f), new Color(0.20f, 0.28f, 0.39f, 0.55f)));
    }

    private static string BuildLinkSummary(BoardFlightSnapshot selectedFlight)
    {
        var standText = string.IsNullOrWhiteSpace(selectedFlight.CurrentStandId)
            ? "미배정"
            : selectedFlight.CurrentStandType.HasValue
                ? $"{selectedFlight.CurrentStandId} ({FormatStandType(selectedFlight.CurrentStandType.Value)})"
                : selectedFlight.CurrentStandId;
        var penaltyText = selectedFlight.CurrentStandType == StandType.Remote
            ? " / 리모트 — 버스 +10분"
            : string.Empty;
        return $"{selectedFlight.LinkedFlightNumber} / 기체 {selectedFlight.AircraftId} / 스탠드 {standText}{penaltyText}";
    }

    private IReadOnlyList<string> BuildActiveContractRotationIds()
    {
        if (!_isCampaignMode || _campaignSave?.ActiveContracts is null)
        {
            return Array.Empty<string>();
        }

        return _boardSnapshot?.Flights
            .Select(flight => flight.RotationId)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Where(rotationId => FindActiveContractForRotation(rotationId) is not null)
            .ToArray() ?? Array.Empty<string>();
    }

    private string BuildContractSummary(BoardFlightSnapshot selectedFlight)
    {
        var contract = FindActiveContractForRotation(selectedFlight.RotationId);
        if (contract is null)
        {
            return "일반 운항";
        }

        return $"{contract.DisplayName} · 잔여 {contract.RemainingDays}일 · 출발 보너스 {contract.RevenueBonusPerDeparture:N0}원";
    }

    private CampaignContractSaveData? FindActiveContractForRotation(string rotationId)
    {
        if (!_isCampaignMode || _campaignSave?.ActiveContracts is null)
        {
            return null;
        }

        return _campaignSave.ActiveContracts.FirstOrDefault(contract =>
            contract.RemainingDays > 0 &&
            !string.IsNullOrWhiteSpace(contract.ContractId) &&
            rotationId.StartsWith($"{contract.ContractId}-", StringComparison.OrdinalIgnoreCase));
    }

    private static string BuildInboundStatusSummary(BoardFlightSnapshot selectedFlight)
    {
        if (selectedFlight.InboundStatus == InboundFlightStatus.None || string.IsNullOrWhiteSpace(selectedFlight.InboundStatusText))
        {
            return "-";
        }

        var etaText = selectedFlight.InboundEta.HasValue
            ? $" / ETA {selectedFlight.InboundEta.Value:hh\\:mm}"
            : string.Empty;
        return $"{selectedFlight.InboundStatusText}{etaText}";
    }

    private static string FormatDisplayStatus(string statusText)
    {
        return string.IsNullOrWhiteSpace(statusText)
            ? "-"
            : statusText.Replace("BusQueue", "버스 대기", StringComparison.OrdinalIgnoreCase);
    }

    private static string FormatWaitingReason(string waitingReason)
    {
        return waitingReason switch
        {
            _ when string.Equals(waitingReason, "BusQueue", StringComparison.OrdinalIgnoreCase) => "버스 대기",
            _ => waitingReason,
        };
    }

    private static string FormatExpectedWait(int expectedWaitMinutes)
    {
        return expectedWaitMinutes >= 1000
            ? "해소 시각 계산 중"
            : $"예상 {expectedWaitMinutes}분";
    }

    private static string FormatPredictedDelay(int predictedDelayMinutes)
    {
        return predictedDelayMinutes >= 1000
            ? "예상 대기 중"
            : $"예상 {predictedDelayMinutes}m";
    }

    private static string FormatPenaltyReason(int penaltyMinutes, string? penaltyReason)
    {
        return !string.IsNullOrWhiteSpace(penaltyReason)
            ? penaltyReason
            : $"+{penaltyMinutes}m";
    }

    private static string BuildPassengerSummary(BoardFlightSnapshot selectedFlight)
    {
        if (selectedFlight.PassengerCount <= 0)
        {
            return "승객 데이터 없음";
        }

        var phaseText = selectedFlight.PassengerPhase.HasValue
            ? FormatPassengerPhase(selectedFlight.PassengerPhase.Value)
            : "미집계";
        var onboardWaitText = selectedFlight.OnboardWaitMinutes > 0
            ? $" / 기내대기 {selectedFlight.OnboardWaitMinutes}분"
            : string.Empty;
        return $"{selectedFlight.PassengerCount}명 / {phaseText}{onboardWaitText}";
    }

    private static string BuildSatisfactionSummary(BoardFlightSnapshot selectedFlight)
    {
        if (selectedFlight.PassengerCount <= 0)
        {
            return "승객 데이터 없음";
        }

        return $"점수 {selectedFlight.SatisfactionScore} / 지연 -{selectedFlight.DelayPenalty} / 버스 -{selectedFlight.RemotePenalty} / 기내대기 -{selectedFlight.OnboardWaitPenalty}";
    }

    private string BuildPreviewSummary(string selectedFlightNumber)
    {
        if (!_dragSlotTime.HasValue)
        {
            if (!string.IsNullOrWhiteSpace(_dragStandId))
            {
                var standPreview = _standPreviews.FirstOrDefault(item => string.Equals(item.StandId, _dragStandId, StringComparison.OrdinalIgnoreCase));
                if (standPreview is null)
                {
                    return "선택한 스탠드 프리뷰를 계산하지 못했습니다.";
                }

                if (!standPreview.CanApply)
                {
                    return $"배치 불가: {standPreview.RejectionReason}";
                }

                return standPreview.PenaltyMinutes > 0
                    ? $"스탠드 배치 가능: {_dragStandId} / {FormatPenaltyReason(standPreview.PenaltyMinutes, standPreview.PenaltyReason)}"
                    : $"스탠드 배치 가능: {_dragStandId} / 정상";
            }

            return _activeView == ActiveView.Board
                ? "드래그를 시작하면 영향 편 델타가 여기에 표시됩니다."
                : "관제탑 뷰에서는 선택 편 정보만 공유됩니다.";
        }

        var preview = _slotPreviews.FirstOrDefault(item => item.SlotTime == _dragSlotTime.Value);
        if (preview is null)
        {
            return "해당 슬롯 프리뷰를 계산하지 못했습니다.";
        }

        if (!preview.CanApply)
        {
            return $"배치 불가: {preview.RejectionReason}";
        }

        var affectedFlights = preview.AffectedFlights
            .Where(flight => flight.DelayDeltaMinutes != 0 || string.Equals(flight.FlightNumber, selectedFlightNumber, StringComparison.OrdinalIgnoreCase))
            .ToArray();
        var downstream = affectedFlights
            .Where(flight => flight.CascadeDepth > 0 && flight.DelayDeltaMinutes != 0)
            .ToArray();
        var downstreamTotal = downstream.Where(flight => flight.DelayDeltaMinutes > 0).Sum(flight => flight.DelayDeltaMinutes);
        var curfewText = downstream.Any(flight => flight.IsCurfewThreat) ? " / 커퓨 위협" : string.Empty;
        var fuelText = BuildFuelPreviewSummary(affectedFlights);
        var summary = downstream.Length > 0
            ? $"후속 {downstream.Length}편 · 총 +{downstreamTotal}m{curfewText}"
            : "후속 영향 없음";
        var affected = affectedFlights
            .Select(flight =>
            {
                var threat = flight.IsCurfewThreat ? " / 커퓨" : string.Empty;
                var fuel = flight.HoldingBudgetMinutes > 0
                    ? $" / 공중 대기 +{flight.HoldingDelayMinutes}m / 여유 {flight.HoldingRemainingMinutes}m"
                    : string.Empty;
                return $"{flight.FlightNumber} {(flight.DelayDeltaMinutes > 0 ? "+" : string.Empty)}{flight.DelayDeltaMinutes}m / {FormatPredictedDelay(flight.PredictedDelayMinutes)}{threat}{fuel}";
            })
            .ToArray();

        var actionText = _isRotationShiftDrag ? "시프트 가능" : "배치 가능";
        var summaryWithFuel = string.IsNullOrWhiteSpace(fuelText) ? summary : $"{summary} / {fuelText}";
        return affected.Length == 0
            ? $"{actionText}: {_dragSlotTime.Value:hh\\:mm} ({summaryWithFuel})"
            : $"{actionText}: {_dragSlotTime.Value:hh\\:mm} / {summaryWithFuel}\n{string.Join("\n", affected)}";
    }

    private static string BuildFuelPreviewSummary(IReadOnlyList<ReassignAffectedFlight> affectedFlights)
    {
        var fuelFlight = affectedFlights
            .Where(flight => flight.HoldingBudgetMinutes > 0)
            .OrderBy(flight => flight.HoldingRemainingMinutes)
            .FirstOrDefault();
        if (fuelFlight is null)
        {
            return string.Empty;
        }

        return $"공중 대기 +{fuelFlight.HoldingDelayMinutes}m / 여유 {fuelFlight.HoldingRemainingMinutes}m";
    }

    private void ConsumeRecords(IReadOnlyList<SimEventRecord> records)
    {
        if (_towerTracker is not null)
        {
            _towerTracker.ApplyEvents(records);
        }

        foreach (var record in records)
        {
            if (_warningCenter.Apply(record))
            {
                _warningEventCount = _warningCenter.Count;
                RefreshWarningCenterPanel();
            }
        }

        if (_suppressToasts)
        {
            return;
        }

        foreach (var record in records)
        {
            if (string.Equals(record.Type, "DiversionRequested", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var level = GetField(record, "level");
            if (!string.Equals(level, "WARN", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(level, "ERROR", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (string.Equals(level, "WARN", StringComparison.OrdinalIgnoreCase))
            {
                _warningEventCount = _warningCenter.Count;
            }

            var content = BuildEventToastContent(record, level!);
            PushUiToast(
                content,
                string.Equals(level, "ERROR", StringComparison.OrdinalIgnoreCase) ? ToastSeverity.Error : ToastSeverity.Warning,
                targetFlight: content.TargetFlight);
        }
    }

    private static string BuildRunwayTimingSummary(BoardFlightSnapshot flight)
    {
        var actualTime = flight.SlotTime + TimeSpan.FromMinutes(Math.Max(0, flight.DelayMinutes));
        var action = flight.OperationType == RunwayOperationType.Arrival ? "예상 도착" : "예상 이륙";
        var delayText = flight.DelayMinutes > 0 ? $" (+{flight.DelayMinutes}분)" : string.Empty;
        return $"슬롯 {flight.SlotTime:hh\\:mm} · {action} {actualTime:hh\\:mm}{delayText}\n{flight.RunwayId}";
    }

    private void PushUiToast(string message, bool isError)
    {
        var severity = isError ? ToastSeverity.Error : ToastSeverity.Info;
        var title = isError ? "⛔ 조작 거부" : message;
        var body = isError ? message : null;
        PushUiToast(new ToastContent(title, body, null), severity);
    }

    private void PushUiToast(string message, ToastSeverity severity)
    {
        PushUiToast(new ToastContent(message, null, null), severity);
    }

    private void PushUiToast(ToastContent content, ToastSeverity severity, string? dedupeKey = null, bool persist = false, string? targetFlight = null, Action<HBoxContainer>? configureActions = null)
    {
        var key = dedupeKey ?? $"{severity}:{content.Title}:{content.Body}";
        var lifetime = ToastExpiryPolicy.GetLifetime(severity.ToString());
        var expiresAt = !persist && lifetime.HasValue ? GetNowSeconds() + lifetime.Value.TotalSeconds : (double?)null;
        if (_toastEntries.TryGetValue(key, out var existing))
        {
            existing.TitleLabel.Text = content.Title;
            existing.BodyLabel.Text = content.Body ?? string.Empty;
            existing.BodyLabel.Visible = !string.IsNullOrWhiteSpace(content.Body);
            existing.TargetFlight = targetFlight ?? content.TargetFlight;
            existing.ExpiresAtSeconds = expiresAt;
            existing.Panel.MoveToFront();
            return;
        }

        var panel = new PanelContainer();
        var style = new StyleBoxFlat
        {
            BgColor = severity == ToastSeverity.Error ? new Color("#3C171B") : new Color("#241A0D"),
            BorderColor = severity == ToastSeverity.Error ? new Color("#E05252") : new Color("#E5A93D"),
            BorderWidthLeft = 1,
            BorderWidthTop = 1,
            BorderWidthRight = 1,
            BorderWidthBottom = 1,
            CornerRadiusTopLeft = 8,
            CornerRadiusTopRight = 8,
            CornerRadiusBottomLeft = 8,
            CornerRadiusBottomRight = 8,
        };
        panel.MouseFilter = MouseFilterEnum.Stop;
        panel.GuiInput += @event =>
        {
            if (@event is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true })
            {
                JumpToFlight(targetFlight ?? content.TargetFlight);
            }
        };
        panel.AddThemeStyleboxOverride("panel", style);

        var margin = new MarginContainer();
        margin.AddThemeConstantOverride("margin_left", 10);
        margin.AddThemeConstantOverride("margin_top", 8);
        margin.AddThemeConstantOverride("margin_right", 10);
        margin.AddThemeConstantOverride("margin_bottom", 8);

        var root = new VBoxContainer();
        root.AddThemeConstantOverride("separation", 3);

        var header = new HBoxContainer();
        header.AddThemeConstantOverride("separation", 6);
        var titleLabel = new Label
        {
            Text = content.Title,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            CustomMinimumSize = new Vector2(212, 0),
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        titleLabel.AddThemeFontSizeOverride("font_size", 15);
        titleLabel.Modulate = severity == ToastSeverity.Error
            ? new Color(0.96f, 0.44f, 0.37f)
            : new Color(0.98f, 0.79f, 0.33f);

        var closeButton = new Button
        {
            Text = "X",
            FocusMode = FocusModeEnum.None,
            CustomMinimumSize = new Vector2(24, 22),
        };
        closeButton.Pressed += () => RemoveToastByKey(key);

        header.AddChild(titleLabel);
        header.AddChild(closeButton);
        root.AddChild(header);

        var bodyLabel = new Label
        {
            Text = content.Body ?? string.Empty,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            CustomMinimumSize = new Vector2(250, 0),
            Visible = !string.IsNullOrWhiteSpace(content.Body),
        };
        bodyLabel.AddThemeFontSizeOverride("font_size", 12);
        bodyLabel.Modulate = severity == ToastSeverity.Error
            ? new Color(0.98f, 0.72f, 0.68f)
            : new Color(0.76f, 0.66f, 0.48f);
        root.AddChild(bodyLabel);

        if (configureActions is not null)
        {
            var actions = new HBoxContainer();
            actions.AddThemeConstantOverride("separation", 6);
            configureActions(actions);
            root.AddChild(actions);
        }

        margin.AddChild(root);
        panel.AddChild(margin);
        _toastContainer.AddChild(panel);
        _toastEntries[key] = new ToastEntry(key, panel, titleLabel, bodyLabel, expiresAt)
        {
            TargetFlight = targetFlight ?? content.TargetFlight,
        };

        while (_toastContainer.GetChildCount() > 3)
        {
            var oldestInfo = _toastEntries.Values
                .Where(entry => entry.ExpiresAtSeconds.HasValue)
                .OrderBy(entry => entry.ExpiresAtSeconds.GetValueOrDefault(double.MaxValue))
                .FirstOrDefault();
            if (oldestInfo is null)
            {
                break;
            }

            RemoveToast(oldestInfo);
        }
    }

    private void PushDiversionDecisionToast(DiversionRequestSnapshot request, TimeSpan remaining)
    {
        var key = $"diversion:{request.Definition.RequestId}";
        if (!string.Equals(_activeDiversionToastKey, key, StringComparison.OrdinalIgnoreCase))
        {
            RemoveActiveDiversionToast();
            _activeDiversionToastKey = key;
        }

        var title = $"⚠ 다이버전 요청 {request.Definition.ArrivalFlightNumber}";
        var body = $"{request.Definition.Origin} 출발 · {request.Definition.AircraftTypeId} · {request.Definition.PassengerCount}명 · 연료 {FormatRemaining(remaining)}";
        PushUiToast(
            new ToastContent(title, body, request.Definition.ArrivalFlightNumber),
            ToastSeverity.Warning,
            dedupeKey: key,
            persist: true,
            targetFlight: request.Definition.ArrivalFlightNumber,
            configureActions: actions =>
            {
                var accept = new Button
                {
                    Text = "수락",
                    FocusMode = FocusModeEnum.None,
                    CustomMinimumSize = new Vector2(64, 28),
                };
                accept.Pressed += AcceptActiveDiversion;
                var reject = new Button
                {
                    Text = "거절",
                    FocusMode = FocusModeEnum.None,
                    CustomMinimumSize = new Vector2(64, 28),
                };
                reject.Pressed += RejectActiveDiversion;
                actions.AddChild(accept);
                actions.AddChild(reject);
            });
    }

    private void RemoveActiveDiversionToast()
    {
        if (string.IsNullOrWhiteSpace(_activeDiversionToastKey))
        {
            return;
        }

        RemoveToastByKey(_activeDiversionToastKey);
        _activeDiversionToastKey = null;
    }

    private void PruneExpiredToasts()
    {
        var now = GetNowSeconds();
        foreach (var entry in _toastEntries.Values.Where(entry => entry.ExpiresAtSeconds.HasValue && entry.ExpiresAtSeconds.Value <= now).ToArray())
        {
            RemoveToast(entry);
        }
    }

    private void RemoveToast(ToastEntry entry)
    {
        _toastEntries.Remove(entry.Key);
        if (entry.Panel.GetParent() == _toastContainer)
        {
            _toastContainer.RemoveChild(entry.Panel);
        }

        entry.Panel.QueueFree();
    }

    private void RemoveToastByKey(string key)
    {
        if (_toastEntries.TryGetValue(key, out var entry))
        {
            RemoveToast(entry);
        }
    }

    private void JumpToFlight(string? flightNumber)
    {
        if (string.IsNullOrWhiteSpace(flightNumber) || _boardSnapshot is null)
        {
            return;
        }

        var target = _boardSnapshot.Flights.FirstOrDefault(flight =>
            string.Equals(flight.FlightNumber, flightNumber, StringComparison.OrdinalIgnoreCase));
        if (target is null)
        {
            return;
        }

        _selectedFlightNumber = target.FlightNumber;
        SetView(ActiveView.Board);
        var targetScroll = _slotBoard.GetRecommendedScrollX(target.SlotTime, _boardScroll.Size.X);
        SetBoardHorizontalOffset(targetScroll);
        RefreshViewsAndDetails();
    }

    private static double GetNowSeconds()
    {
        return Time.GetTicksMsec() / 1000.0d;
    }

    private void RefreshHud()
    {
        if (_session is null)
        {
            return;
        }

        _clockLabel.Text = _session.CurrentTime.ToString(@"hh\:mm");
        _clockLabel.Modulate = _session.IsPaused ? new Color(0.65f, 0.73f, 0.79f) : Colors.White;

        var curfewTime = _session.CurfewTime ?? _session.EndTime;
        var remaining = curfewTime - _session.CurrentTime;
        var warningCounter = _warningEventCount > 0 ? $"   ⚠ {_warningEventCount}" : string.Empty;
        var expectedMissCount = CountExpectedCurfewMisses(curfewTime);
        var expectedMissText = expectedMissCount > 0 ? $"   못 뜸 {expectedMissCount}" : string.Empty;
        _curfewLabel.Text = $"커퓨 - {FormatRemaining(remaining)}{expectedMissText}{warningCounter}";
        _curfewLabel.Modulate = remaining <= TimeSpan.FromMinutes(20)
            ? new Color("#F09090")
            : remaining <= TimeSpan.FromMinutes(60)
                ? new Color("#E5A93D")
                : new Color("#C9D4E5");

        _pauseButton.SetPressedNoSignal(_session.IsPaused);
        _oneXButton.SetPressedNoSignal(!_session.IsPaused && _session.CurrentSpeed == SimulationSpeed.OneX);
        _fourXButton.SetPressedNoSignal(!_session.IsPaused && _session.CurrentSpeed == SimulationSpeed.FourX);
        _sixteenXButton.SetPressedNoSignal(!_session.IsPaused && _session.CurrentSpeed == SimulationSpeed.SixteenX);
        _metricsLabel.Text = BuildMetricsText();
        _fleetStatusLabel.Text = BuildFleetStatusText();
        RefreshDiagnosticsOverlay();
    }

    private int CountExpectedCurfewMisses(TimeSpan curfewTime)
    {
        if (_boardSnapshot is null)
        {
            return 0;
        }

        return _boardSnapshot.Flights.Count(flight =>
            flight.OperationType == RunwayOperationType.Departure &&
            flight.Phase != FlightPhase.Departed &&
            flight.Phase != FlightPhase.Diverted &&
            flight.SlotTime + TimeSpan.FromMinutes(Math.Max(0, flight.DelayMinutes)) > curfewTime);
    }

    private void HandleWarningCounterInput(InputEvent @event)
    {
        if (@event is not InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true })
        {
            return;
        }

        if (_warningCenter.Count <= 0)
        {
            _warningCenterPanel.Visible = false;
            return;
        }

        RefreshWarningCenterPanel();
        _warningCenterPanel.Visible = !_warningCenterPanel.Visible;
        GetViewport().SetInputAsHandled();
    }

    private void RefreshWarningCenterPanel()
    {
        foreach (var child in _warningCenterList.GetChildren())
        {
            child.QueueFree();
        }

        if (_warningCenter.Count == 0)
        {
            _warningCenterPanel.Visible = false;
            return;
        }

        foreach (var entry in _warningCenter.Entries)
        {
            var row = new PanelContainer();
            row.MouseFilter = MouseFilterEnum.Stop;
            row.AddThemeStyleboxOverride("panel", CreateFlatPanel(new Color("#111B28"), new Color("#E5A93D")));
            row.GuiInput += @event =>
            {
                if (@event is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } &&
                    !string.IsNullOrWhiteSpace(entry.TargetFlight))
                {
                    SelectFlight(entry.TargetFlight);
                    JumpToFlight(entry.TargetFlight);
                    _warningCenterPanel.Visible = false;
                    GetViewport().SetInputAsHandled();
                }
            };

            var margin = new MarginContainer();
            margin.AddThemeConstantOverride("margin_left", 9);
            margin.AddThemeConstantOverride("margin_top", 7);
            margin.AddThemeConstantOverride("margin_right", 9);
            margin.AddThemeConstantOverride("margin_bottom", 7);
            row.AddChild(margin);

            var text = new Label
            {
                Text = $"{entry.Title}\n{entry.Summary}",
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                CustomMinimumSize = new Vector2(292, 0),
            };
            text.AddThemeFontSizeOverride("font_size", 12);
            text.Modulate = new Color("#F4F7FB");
            margin.AddChild(text);
            _warningCenterList.AddChild(row);
        }
    }

    private string BuildMetricsText()
    {
        if (_boardSnapshot is null || _boardSnapshot.Flights.Count == 0)
        {
            return "OTP --   만족 --   평판 대기";
        }

        var departures = _boardSnapshot.Flights.Where(flight => flight.OperationType == RunwayOperationType.Departure).ToArray();
        if (departures.Length == 0)
        {
            return "OTP --   만족 --   평판 대기";
        }

        var onTimeCount = departures.Count(flight => flight.DelayMinutes <= 0);
        var otp = (int)Math.Round(onTimeCount * 100.0d / departures.Length, MidpointRounding.AwayFromZero);
        var averageSatisfaction = (int)Math.Round(departures.Average(flight => flight.SatisfactionScore), MidpointRounding.AwayFromZero);
        return $"OTP {otp}%   만족 {averageSatisfaction}   평판 대기";
    }

    private string BuildFleetStatusText()
    {
        if (_boardSnapshot?.BusFleet is null)
        {
            return "🚌 함대 없음";
        }

        return $"🚌 {_boardSnapshot.BusFleet.ActiveBuses}/{_boardSnapshot.BusFleet.FleetCount} 운행중 · 대기 큐 {_boardSnapshot.BusFleet.QueuedTrips}편";
    }

    private void RecordBoardDiagnosticEvent(string message)
    {
        AddDiagnosticLine(message);
    }

    private void AddDiagnosticLine(string message)
    {
        if (!_diagnosticsEnabled || string.IsNullOrWhiteSpace(message))
        {
            return;
        }

        if (string.Equals(_lastDiagnosticMessage, message, StringComparison.Ordinal))
        {
            return;
        }

        _lastDiagnosticMessage = message;
        var timeText = _session?.CurrentTime.ToString(@"hh\:mm\:ss") ?? "--:--:--";
        _diagnosticLines.Enqueue($"{timeText} {message}");
        while (_diagnosticLines.Count > 3)
        {
            _diagnosticLines.Dequeue();
        }

        RefreshDiagnosticsOverlay();
    }

    private void RefreshDiagnosticsOverlay()
    {
        if (!_diagnosticsEnabled)
        {
            return;
        }

        _diagnosticMetricsLabel.Text =
            $"draw {_slotBoard.LastDrawDurationMilliseconds:F1}ms · refresh {_lastRefreshDurationMilliseconds:F1}ms · fps {Engine.GetFramesPerSecond():F0}";
        _diagnosticLogLabel.Text = _diagnosticLines.Count == 0
            ? "진단 로그 대기"
            : string.Join("\n", _diagnosticLines);
    }

    private string? FindCurrentStandId(string flightNumber)
    {
        return _boardSnapshot?.Flights
            .FirstOrDefault(flight => string.Equals(flight.FlightNumber, flightNumber, StringComparison.OrdinalIgnoreCase))
            ?.CurrentStandId;
    }

    private static string FormatVector(Vector2 position)
    {
        return $"x={position.X:F0},y={position.Y:F0}";
    }

    private void ClearDragState(bool clearTooltip = true)
    {
        _dragFlightNumber = null;
        _dragSlotTime = null;
        _dragStandId = null;
        _dragRejectionReason = null;
        _isRotationShiftDrag = false;
        _slotPreviews = Array.Empty<BoardSlotPreview>();
        _standPreviews = Array.Empty<StandReassignPreview>();
        if (clearTooltip)
        {
            _dragTooltipPanel.Visible = false;
            _dragTooltipLabel.Text = string.Empty;
            _dragTooltipExpiresAtSeconds = null;
        }
    }

    private void ShowDragTooltip(string message)
    {
        _dragTooltipLabel.Text = message;
        _dragTooltipPanel.Visible = !string.IsNullOrWhiteSpace(message);
        _dragTooltipExpiresAtSeconds = _dragTooltipPanel.Visible ? GetNowSeconds() + 3.0d : null;
    }

    private void ShowDragModeBadge(string message, Vector2 boardPosition)
    {
        _dragTooltipPanel.GlobalPosition = _slotBoard.GlobalPosition + boardPosition + new Vector2(16.0f, 18.0f);
        _dragTooltipLabel.Text = message;
        _dragTooltipPanel.Visible = true;
        _dragTooltipExpiresAtSeconds = null;
    }

    private void PruneExpiredDragTooltip()
    {
        if (_dragTooltipExpiresAtSeconds.HasValue && _dragTooltipExpiresAtSeconds.Value <= GetNowSeconds())
        {
            _dragTooltipPanel.Visible = false;
            _dragTooltipLabel.Text = string.Empty;
            _dragTooltipExpiresAtSeconds = null;
        }
    }

    private void FastForwardForCapture(int simMinutes)
    {
        if (_session is null || simMinutes <= 0)
        {
            return;
        }

        _suppressToasts = true;
        try
        {
            var targetTime = _session.CurrentTime + TimeSpan.FromMinutes(simMinutes);
            _session.SetSpeed(SimulationSpeed.SixteenX);

            var iterations = 0;
            var maxIterations = Math.Max(240, simMinutes * 2);
            while (_session.CurrentTime < targetTime && !_session.IsComplete && iterations < maxIterations)
            {
                _session.AdvanceFrame(1.0d);
                ConsumeRecords(_session.DrainNewRecords());
                _towerTracker?.Advance(1.0d, _session.CurrentSpeed);
                iterations++;
            }

            _session.TogglePause();
        }
        finally
        {
            _suppressToasts = false;
        }
    }

    private void RunNextDayCyclesForCapture()
    {
        if (_nextDayCycleCount <= 0)
        {
            return;
        }

        _suppressToasts = true;
        try
        {
            for (var index = 0; index < _nextDayCycleCount; index++)
            {
                CompleteCurrentSessionForCapture();
                TryShowDaySummary();
                StartNextDay();
            }

            CompleteCurrentSessionForCapture();
            TryShowDaySummary();
        }
        finally
        {
            _suppressToasts = false;
        }
    }

    private void CompleteCurrentSessionForCapture()
    {
        if (_session is null)
        {
            return;
        }

        var iterations = 0;
        _session.SetSpeed(SimulationSpeed.SixteenX);
        while (!_session.IsComplete && iterations < 2400)
        {
            _session.AdvanceFrame(30.0d);
            ConsumeRecords(_session.DrainNewRecords());
            iterations++;
        }

        if (!_session.IsComplete)
        {
            throw new InvalidOperationException("다음 날 검증 중 하루 종료까지 진행하지 못했습니다.");
        }

        SetBoardHorizontalOffset(_boardHorizontalOffset);
        RefreshViewsAndDetails();
        RefreshHud();
    }

    private void ApplyCaptureDragPreviewIfRequested()
    {
        if (_session is null)
        {
            return;
        }

        var flightNumber = System.Environment.GetEnvironmentVariable("AIRPORTTYCOON_CAPTURE_DRAG_FLIGHT");
        var slotText = System.Environment.GetEnvironmentVariable("AIRPORTTYCOON_CAPTURE_DRAG_SLOT");
        if (string.IsNullOrWhiteSpace(flightNumber) ||
            string.IsNullOrWhiteSpace(slotText) ||
            !TimeSpan.TryParseExact(slotText, @"hh\:mm", null, out var slotTime))
        {
            return;
        }

        _dragFlightNumber = flightNumber;
        _selectedFlightNumber = flightNumber;
        _dragSlotTime = slotTime;
        _dragStandId = null;
        _dragRejectionReason = null;
        _isRotationShiftDrag = string.Equals(System.Environment.GetEnvironmentVariable("AIRPORTTYCOON_CAPTURE_DRAG_ROTATION"), "1", StringComparison.OrdinalIgnoreCase);
        _slotPreviews = _isRotationShiftDrag
            ? _session.BuildRotationShiftPreviewMap(flightNumber)
            : _session.BuildSlotPreviewMap(flightNumber);
        _standPreviews = Array.Empty<StandReassignPreview>();
        _dragRejectionReason = _slotPreviews.FirstOrDefault(item => item.SlotTime == slotTime)?.RejectionReason;
        RefreshViewsAndDetails();
    }

    private void ApplyCaptureRecoveryQueueDragPreviewIfRequested()
    {
        var value = System.Environment.GetEnvironmentVariable("AIRPORTTYCOON_CAPTURE_RECOVERY_DRAG");
        if (string.IsNullOrWhiteSpace(value))
        {
            return;
        }

        var parts = value.Split(':', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length != 2 ||
            !int.TryParse(parts[0], out var fromIndex) ||
            !int.TryParse(parts[1], out var hoverIndex))
        {
            return;
        }

        _recoveryQueuePanel.ShowDragPreviewForCapture(fromIndex, hoverIndex);
    }

    private void ApplyCaptureDisclosureIfRequested()
    {
        var collapsedSections = System.Environment.GetEnvironmentVariable("AIRPORTTYCOON_CAPTURE_DETAIL_COLLAPSED");
        if (!string.IsNullOrWhiteSpace(collapsedSections))
        {
            foreach (var section in collapsedSections.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var key = ResolveDetailSectionKey(section);
                if (key is not null)
                {
                    _detailSectionExpanded[key] = false;
                }
            }
        }

        if (string.Equals(System.Environment.GetEnvironmentVariable("AIRPORTTYCOON_CAPTURE_RECOVERY_EXPANDED"), "1", StringComparison.OrdinalIgnoreCase))
        {
            _recoveryQueueExpanded = _recoveryQueueActive;
        }

        RefreshDisclosureControls();
    }

    private void ApplyCaptureDetailColumnIfRequested()
    {
        var widthText = System.Environment.GetEnvironmentVariable("AIRPORTTYCOON_CAPTURE_DETAIL_WIDTH");
        if (float.TryParse(widthText, out var width))
        {
            _detailColumnWidth = Math.Clamp(width, DetailColumnMinWidth, DetailColumnMaxWidth);
        }

        if (string.Equals(System.Environment.GetEnvironmentVariable("AIRPORTTYCOON_CAPTURE_DETAIL_COLUMN_COLLAPSED"), "1", StringComparison.OrdinalIgnoreCase))
        {
            _detailColumnCollapsed = true;
        }

        RefreshDetailColumnChrome();
        RefreshLayoutSizing();
    }

    private static string? ResolveDetailSectionKey(string value)
    {
        return value.Trim().ToLowerInvariant() switch
        {
            "flight" or "flight-info" or "info" => DetailSectionFlightInfo,
            "assignment" or "assign" or "slot" => DetailSectionAssignment,
            "ground" or "passenger" or "satisfaction" => DetailSectionGround,
            "preview" => DetailSectionPreview,
            _ => null,
        };
    }

    private void ApplyCaptureWarningCenterIfRequested()
    {
        if (!string.Equals(System.Environment.GetEnvironmentVariable("AIRPORTTYCOON_CAPTURE_WARNING_CENTER"), "1", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        RefreshWarningCenterPanel();
        _warningCenterPanel.Visible = _warningCenter.Count > 0;
    }

    private void ApplyCaptureBoardZoomIfRequested()
    {
        var zoomText = System.Environment.GetEnvironmentVariable("AIRPORTTYCOON_CAPTURE_BOARD_ZOOM");
        if (string.IsNullOrWhiteSpace(zoomText))
        {
            return;
        }

        var zoom = zoomText.Trim().ToLowerInvariant() switch
        {
            "1.5h" => BoardZoomLevel.OnePointFiveHours,
            "3h" => BoardZoomLevel.ThreeHours,
            "6h" => BoardZoomLevel.SixHours,
            _ => (BoardZoomLevel?)null,
        };

        if (zoom.HasValue)
        {
            SetBoardZoom(zoom.Value);
        }
    }

    private void ApplyCaptureChainLayerIfRequested()
    {
        if (!string.Equals(System.Environment.GetEnvironmentVariable("AIRPORTTYCOON_CAPTURE_CHAIN_LAYER"), "1", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        _showChainLayer = true;
        _chainLayerButton.SetPressedNoSignal(true);
        _slotBoard.SetChainLayerVisible(true);
    }

    private void ApplyCaptureAirlineTagLayerIfRequested()
    {
        if (!string.Equals(System.Environment.GetEnvironmentVariable("AIRPORTTYCOON_CAPTURE_AIRLINE_TAG_LAYER"), "1", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        _showAirlineTagLayer = true;
        _airlineTagLayerButton.SetPressedNoSignal(true);
        _slotBoard.SetAirlineTagLayerVisible(true);
    }

    private void ApplyCaptureContractSelectionIfRequested()
    {
        if (!string.Equals(System.Environment.GetEnvironmentVariable("AIRPORTTYCOON_CAPTURE_SELECT_CONTRACT"), "1", StringComparison.OrdinalIgnoreCase) ||
            _boardSnapshot is null)
        {
            return;
        }

        var contractFlight = _boardSnapshot.Flights
            .OrderBy(flight => flight.SlotTime)
            .FirstOrDefault(flight => FindActiveContractForRotation(flight.RotationId) is not null);
        if (contractFlight is null)
        {
            return;
        }

        _selectedFlightNumber = contractFlight.FlightNumber;
        RefreshViewsAndDetails();
    }

    private async void CaptureViewSoon()
    {
        try
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

            var isShellCapture = !string.IsNullOrWhiteSpace(_captureShellPath);
            var outputPath = isShellCapture
                ? _captureShellPath
                : !string.IsNullOrWhiteSpace(_captureTowerPath) ? _captureTowerPath : _captureBoardPath;
            if (string.IsNullOrWhiteSpace(outputPath))
            {
                return;
            }

            if (isShellCapture)
            {
                _titleScreen.MoveToFront();
                if (_airportSelectScreen.Visible)
                {
                    _airportSelectScreen.MoveToFront();
                }
                else if (_dayBriefingScreen.Visible)
                {
                    _dayBriefingScreen.MoveToFront();
                }
            }
            else if (!string.IsNullOrWhiteSpace(_captureTowerPath))
            {
                SetView(ActiveView.Tower);
            }
            else
            {
                SetView(ActiveView.Board);
            }

            var directory = Path.GetDirectoryName(outputPath);
            if (!string.IsNullOrWhiteSpace(directory))
            {
                Directory.CreateDirectory(directory);
            }

            if (!isShellCapture)
            {
                RefreshViewsAndDetails();
            }
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

            if (!isShellCapture && string.IsNullOrWhiteSpace(_captureTowerPath) && _boardSnapshot is not null)
            {
                var targetScroll = _dragSlotTime.HasValue
                    ? _slotBoard.GetScrollXForCenterTime(_dragSlotTime.Value, _boardScroll.Size.X)
                    : _slotBoard.GetRecommendedScrollX(_boardSnapshot.CurrentTime, _boardScroll.Size.X);
                SetBoardHorizontalOffset(targetScroll);
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            }

            if (_captureClearDragBeforeSave)
            {
                ClearDragState();
                RefreshViewsAndDetails();
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            }

            var image = GetViewport().GetTexture()?.GetImage();
            if (image is null)
            {
                GD.Print($"View capture skipped: viewport texture unavailable path={outputPath}");
                if (!string.Equals(System.Environment.GetEnvironmentVariable("AIRPORTTYCOON_CAPTURE_EXIT"), "0", StringComparison.OrdinalIgnoreCase))
                {
                    GetTree().Quit();
                }

                return;
            }

            var saveError = image.SavePng(outputPath);
            if (!isShellCapture && string.IsNullOrWhiteSpace(_captureTowerPath) && _boardSnapshot is not null)
            {
                GD.Print(
                    $"Board render metrics: flights={_boardSnapshot.Flights.Count} zoom={_slotBoard.Zoom} drawMs={_slotBoard.LastDrawDurationMilliseconds:F3}");
            }

            GD.Print($"View capture save result: {saveError} path={outputPath}");

            if (!string.Equals(System.Environment.GetEnvironmentVariable("AIRPORTTYCOON_CAPTURE_EXIT"), "0", StringComparison.OrdinalIgnoreCase))
            {
                GetTree().Quit();
            }
        }
        catch (Exception exception)
        {
            HandleFatalException(exception, "Main.CaptureViewSoon");
        }
    }

    private void RegisterCrashHandlers()
    {
        if (_crashHandlersRegistered)
        {
            return;
        }

        AppDomain.CurrentDomain.UnhandledException += OnUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;
        _crashHandlersRegistered = true;
    }

    private void OnUnhandledException(object sender, UnhandledExceptionEventArgs args)
    {
        var exception = args.ExceptionObject as Exception ?? new InvalidOperationException($"미처리 예외 객체: {args.ExceptionObject}");
        HandleFatalException(exception, "AppDomain.UnhandledException");
    }

    private void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs args)
    {
        HandleFatalException(args.Exception, "TaskScheduler.UnobservedTaskException");
        args.SetObserved();
    }

    private void HandleFatalException(Exception exception, string context)
    {
        if (Interlocked.Exchange(ref _fatalExceptionHandled, 1) != 0)
        {
            return;
        }

        try
        {
            CrashReportWriter.Write(
                ResolveCrashSessionDirectory(),
                context,
                exception,
                _session?.GetRecentRecords(200));
        }
        catch (Exception crashWriteException)
        {
            GD.PushError($"crash.txt 기록 실패: {crashWriteException}");
        }

        GD.PushError($"치명적 예외 발생 ({context}): {exception}");
        if (IsInsideTree())
        {
            GetTree().Quit(1);
        }
    }

    private string ResolveCrashSessionDirectory()
    {
        if (_session is not null)
        {
            var sessionDirectory = Path.GetDirectoryName(_session.SimLogPath);
            if (!string.IsNullOrWhiteSpace(sessionDirectory))
            {
                return sessionDirectory;
            }
        }

        var logsRoot = string.IsNullOrWhiteSpace(_logsRoot)
            ? Path.Combine(Path.GetTempPath(), "AirportTycoon", "logs")
            : _logsRoot;
        return SessionLogPaths.CreateSessionDirectory(logsRoot, $"crash-{DateTime.UtcNow:yyyyMMdd-HHmmss}");
    }

    private static string ResolveLayoutPath(string projectRoot, string scenarioPath)
    {
        var scenarioStem = Path.GetFileNameWithoutExtension(scenarioPath);
        var airportId = scenarioStem.Split('-', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault() ?? "gmp";
        var inferredPath = Path.Combine(projectRoot, "data", "airports", $"{airportId.ToLowerInvariant()}-layout.json");
        if (File.Exists(inferredPath))
        {
            return inferredPath;
        }

        return Path.Combine(projectRoot, "data", "airports", "gmp-layout.json");
    }

    private static int ParseCaptureMinutes(string? value)
    {
        return int.TryParse(value, out var minutes) ? Math.Max(0, minutes) : 0;
    }

    private static IReadOnlyList<string> ParseCaptureList(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return Array.Empty<string>();
        }

        return value
            .Split(new[] { ',', ';', '|' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(item => !string.IsNullOrWhiteSpace(item))
            .ToArray();
    }

    private static ToastContent BuildEventToastContent(SimEventRecord record, string level)
    {
        var isError = string.Equals(level, "ERROR", StringComparison.OrdinalIgnoreCase);
        var icon = isError ? "⛔" : "⚠";
        var flight = GetField(record, "flight") ?? GetField(record, "departureFlight") ?? GetField(record, "arrivalFlight") ?? "미상";
        var reason = GetField(record, "reason");

        if (string.Equals(record.Type, "TurnAroundWarning", StringComparison.OrdinalIgnoreCase))
        {
            var readyAt = GetField(record, "readyAt") ?? GetField(record, "turnaroundReadyAt") ?? "--:--";
            var slot = GetField(record, "slot") ?? GetField(record, "scheduledSlot") ?? "--:--";
            return new ToastContent(
                $"{icon} {flight} 지상 준비 시간 부족",
                $"{readyAt} 준비 예상 · {slot} 출발 슬롯보다 늦어 출발 지연 예상",
                flight);
        }

        if (string.Equals(record.Type, "StandOverlapForecast", StringComparison.OrdinalIgnoreCase))
        {
            var stand = GetField(record, "stand") ?? GetField(record, "standId") ?? "스탠드";
            var arrival = GetField(record, "arrivalFlight");
            var departure = GetField(record, "departureFlight");
            return new ToastContent(
                $"{icon} {stand} 스탠드 계획 겹침 예상",
                departure is not null && arrival is not null
                    ? $"{departure} 출발이 늦어져 {arrival} 도착 때까지 스탠드가 비지 않을 예정 — 둘 중 하나를 재배정하세요"
                    : "출발 지연으로 다음 도착 전까지 스탠드가 비지 않을 예정 — 둘 중 하나를 재배정하세요",
                arrival ?? departure ?? flight);
        }

        if (string.Equals(record.Type, "StandOverlapMaterialized", StringComparison.OrdinalIgnoreCase))
        {
            var stand = GetField(record, "stand") ?? GetField(record, "standId") ?? "스탠드";
            var arrival = GetField(record, "arrivalFlight") ?? flight;
            var occupiedBy = GetField(record, "occupiedBy");
            return new ToastContent(
                $"{icon} {stand} 스탠드 겹침 발생 — {arrival} 게이트 대기로",
                string.IsNullOrWhiteSpace(occupiedBy)
                    ? "해당 스탠드가 아직 비어 있지 않습니다 — 트레이에서 빈 스탠드로 배정하세요"
                    : $"{occupiedBy}가 아직 스탠드에 있습니다 — 트레이에서 빈 스탠드로 배정하세요",
                arrival);
        }

        if (string.Equals(record.Type, "GateHoldReminder", StringComparison.OrdinalIgnoreCase))
        {
            var waitMinutes = GetField(record, "waitMinutes");
            return new ToastContent(
                $"{icon} {flight} 게이트 대기 장기화",
                waitMinutes is null
                    ? "스탠드를 배정하지 못해 지상 대기가 계속되고 있습니다 — 트레이에서 빈 스탠드로 배정하세요"
                    : $"게이트 대기 {FormatElapsed(int.Parse(waitMinutes, System.Globalization.CultureInfo.InvariantCulture))} 경과 — 트레이에서 빈 스탠드로 배정하세요",
                flight);
        }

        if (string.Equals(record.Type, "CurfewViolation", StringComparison.OrdinalIgnoreCase))
        {
            var curfewTime = GetField(record, "curfewTime") ?? "--:--";
            var actualDeparture = GetField(record, "actualDeparture") ?? "--:--";
            var exceededMinutes = GetField(record, "exceededMinutes");
            return new ToastContent(
                $"{icon} {flight} 커퓨 초과 이륙",
                exceededMinutes is null
                    ? $"{curfewTime} 커퓨 이후 {actualDeparture}에 출발했습니다 — 정산에서 평판/수익 페널티가 적용됩니다"
                    : $"{curfewTime} 커퓨를 {exceededMinutes}분 초과해 {actualDeparture} 출발 — 정산에서 평판/수익 페널티가 적용됩니다",
                flight);
        }

        if (string.Equals(record.Type, "SlotAssignmentRejected", StringComparison.OrdinalIgnoreCase))
        {
            return new ToastContent(
                $"{icon} {flight} 슬롯 배정 거부",
                reason ?? "현재 조건에서는 해당 슬롯으로 이동할 수 없습니다.",
                flight);
        }

        return new ToastContent(
            $"{icon} {flight} 운항 경고",
            reason ?? "운항 상태를 확인하고 필요하면 재배정하세요.",
            flight);
    }

    private static string FormatElapsed(int minutes)
    {
        var safeMinutes = Math.Max(0, minutes);
        return $"{safeMinutes / 60}:{safeMinutes % 60:00}";
    }

    private static string? GetField(SimEventRecord record, string fieldName)
    {
        return record.Fields
            .FirstOrDefault(field => string.Equals(field.Name, fieldName, StringComparison.OrdinalIgnoreCase))
            ?.ToDisplayString();
    }

    private static string FormatRemaining(TimeSpan remaining)
    {
        if (remaining < TimeSpan.Zero)
        {
            remaining = TimeSpan.Zero;
        }

        return $"{(int)remaining.TotalHours:00}:{remaining.Minutes:00}";
    }

    private static string FormatCurrency(int value)
    {
        var sign = value >= 0 ? "+" : "-";
        var absolute = Math.Abs(value);
        if (absolute >= 1_000_000)
        {
            return $"{sign}₩{absolute / 1_000_000.0d:0.#}M";
        }

        return $"{sign}₩{absolute:N0}";
    }

    private static string FormatPassengerPhase(PassengerPhase phase)
    {
        return phase switch
        {
            PassengerPhase.OnboardArrival => "도착 기내",
            PassengerPhase.Deplaning => "하기 중",
            PassengerPhase.Turnaround => "터미널 대기",
            PassengerPhase.Boarding => "탑승 중",
            PassengerPhase.Departed => "출발 완료",
            _ => "미상",
        };
    }

    private static string FormatStandType(StandType standType)
    {
        return standType switch
        {
            StandType.ContactSingle => "일반",
            StandType.ContactDouble => "대형기",
            StandType.Remote => "버스",
            _ => "미상",
        };
    }

    private void OnBoardScrollChanged(double value)
    {
        SetBoardHorizontalOffset((int)Math.Round(value));
    }

    private void OnContentSplitDragged(long offset)
    {
        if (_detailPanel is null || _detailColumnCollapsed)
        {
            return;
        }

        var actualWidth = _detailPanel.Size.X;
        if (actualWidth <= 0.0f && _contentSplit is not null)
        {
            actualWidth = Math.Max(0.0f, _contentSplit.Size.X - offset);
        }

        _detailColumnWidth = Math.Clamp(actualWidth, DetailColumnMinWidth, DetailColumnMaxWidth);
        RefreshDetailColumnChrome();
    }

    private void PanBoardHorizontally(float deltaX)
    {
        SetBoardHorizontalOffset(_boardHorizontalOffset + (int)Math.Round(deltaX));
    }

    private void RefreshBoardScrollRange()
    {
        if (_boardScroll is null || _slotBoard is null)
        {
            return;
        }

        var viewportWidth = Math.Max(1.0f, _boardScroll.Size.X);
        var maxOffset = _slotBoard.GetMaxHorizontalViewportOffset(viewportWidth);
        var scrollBar = _boardScroll.GetHScrollBar();
        scrollBar.MinValue = 0.0d;
        scrollBar.Page = viewportWidth;
        scrollBar.MaxValue = maxOffset + viewportWidth;
        SetBoardHorizontalOffset(_boardHorizontalOffset);
    }

    private void SetBoardHorizontalOffset(int value)
    {
        if (_boardScroll is null || _slotBoard is null)
        {
            _boardHorizontalOffset = Math.Max(0, value);
            return;
        }

        var maxOffset = (int)Math.Round(_slotBoard.GetMaxHorizontalViewportOffset(Math.Max(1.0f, _boardScroll.Size.X)));
        var target = Math.Clamp(value, 0, maxOffset);
        if (_boardHorizontalOffset == target && Math.Abs(_boardScroll.GetHScrollBar().Value - target) < 0.01d)
        {
            _slotBoard.SetHorizontalViewportOffset(target);
            return;
        }

        _boardHorizontalOffset = target;
        _boardScroll.ScrollHorizontal = 0;
        _boardScroll.GetHScrollBar().SetValueNoSignal(target);
        _slotBoard.SetHorizontalViewportOffset(target);
    }

    private void RefreshBoardZoomButtons()
    {
        _zoom15Button.SetPressedNoSignal(_slotBoard.Zoom == BoardZoomLevel.OnePointFiveHours);
        _zoom30Button.SetPressedNoSignal(_slotBoard.Zoom == BoardZoomLevel.ThreeHours);
        _zoom60Button.SetPressedNoSignal(_slotBoard.Zoom == BoardZoomLevel.SixHours);
    }

    private static string? TryResolveRepositoryRootFromRes()
    {
        var resRoot = ProjectSettings.GlobalizePath("res://");
        if (string.IsNullOrWhiteSpace(resRoot))
        {
            return null;
        }

        foreach (var candidate in new[]
                 {
                     Path.GetFullPath(Path.Combine(resRoot, "..", "..")),
                     Path.GetFullPath(Path.Combine(resRoot, "..")),
                     Path.GetFullPath(resRoot),
                 })
        {
            if (File.Exists(Path.Combine(candidate, "AirportTycoon.sln")) &&
                File.Exists(Path.Combine(candidate, "VERSION")) &&
                Directory.Exists(Path.Combine(candidate, "data")))
            {
                return candidate;
            }
        }

        return null;
    }

    private static string ResolveRuntimeRoot(string? preferredRoot)
    {
        foreach (var candidate in EnumerateRuntimeRootCandidates(preferredRoot))
        {
            if (File.Exists(Path.Combine(candidate, "VERSION")) &&
                Directory.Exists(Path.Combine(candidate, "data")))
            {
                return candidate;
            }
        }

        throw new DirectoryNotFoundException("VERSION/data 를 포함한 런타임 루트를 찾지 못했습니다.");
    }

    private static IEnumerable<string> EnumerateRuntimeRootCandidates(string? preferredRoot)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void AddCandidate(string? path, List<string> list)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return;
            }

            var fullPath = Path.GetFullPath(path);
            if (seen.Add(fullPath))
            {
                list.Add(fullPath);
            }
        }

        var candidates = new List<string>();
        AddCandidate(preferredRoot, candidates);
        AddCandidate(AppContext.BaseDirectory, candidates);
        AddCandidate(Directory.GetCurrentDirectory(), candidates);

        var current = new DirectoryInfo(AppContext.BaseDirectory);
        for (var depth = 0; depth < 4 && current is not null; depth++)
        {
            AddCandidate(current.FullName, candidates);
            current = current.Parent;
        }

        return candidates;
    }

    private enum ActiveView
    {
        Board,
        Tower,
    }

    private enum ToastSeverity
    {
        Info,
        Warning,
        Error,
    }

    private readonly struct ToastContent
    {
        public ToastContent(string title, string? body, string? targetFlight)
        {
            Title = title;
            Body = body;
            TargetFlight = targetFlight;
        }

        public string Title { get; }

        public string? Body { get; }

        public string? TargetFlight { get; }
    }

    private sealed class ToastEntry
    {
        public ToastEntry(string key, PanelContainer panel, Label titleLabel, Label bodyLabel, double? expiresAtSeconds)
        {
            Key = key;
            Panel = panel;
            TitleLabel = titleLabel;
            BodyLabel = bodyLabel;
            ExpiresAtSeconds = expiresAtSeconds;
        }

        public string Key { get; }

        public PanelContainer Panel { get; }

        public Label TitleLabel { get; }

        public Label BodyLabel { get; }

        public string? TargetFlight { get; set; }

        public double? ExpiresAtSeconds { get; set; }
    }
}
