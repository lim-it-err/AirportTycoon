using AirportTycoon.Core.Build;
using AirportTycoon.Core.Logging;
using AirportTycoon.Core.Simulation;
using AirportTycoon.Game.Runtime;
using Godot;

namespace AirportTycoon.Game.Scripts;

public partial class Main : Control
{
    private Label _clockLabel = null!;
    private Label _metricsLabel = null!;
    private Label _curfewLabel = null!;
    private Label _viewLabel = null!;
    private Label _versionLabel = null!;
    private VBoxContainer _toastContainer = null!;
    private Button _pauseButton = null!;
    private Button _oneXButton = null!;
    private Button _fourXButton = null!;
    private Button _sixteenXButton = null!;
    private SlotBoardControl _slotBoard = null!;
    private Label _selectionTitleLabel = null!;
    private Label _detailHintLabel = null!;
    private Label _statusValueLabel = null!;
    private Label _aircraftValueLabel = null!;
    private Label _slotValueLabel = null!;
    private Label _linkValueLabel = null!;
    private Label _waitingValueLabel = null!;
    private Label _previewValueLabel = null!;
    private PanelContainer _dragTooltipPanel = null!;
    private Label _dragTooltipLabel = null!;

    private GameSimulationSession? _session;
    private BoardSnapshot? _boardSnapshot;
    private string? _selectedFlightNumber;
    private string? _dragFlightNumber;
    private TimeSpan? _dragSlotTime;
    private string? _dragRejectionReason;
    private IReadOnlyList<BoardSlotPreview> _slotPreviews = Array.Empty<BoardSlotPreview>();
    private string? _captureBoardPath;

    public override void _Ready()
    {
        _clockLabel = GetNode<Label>("HudMargin/HudVBox/TopBar/ClockLabel");
        _metricsLabel = GetNode<Label>("HudMargin/HudVBox/TopBar/MetricsLabel");
        _curfewLabel = GetNode<Label>("HudMargin/HudVBox/TopBar/CurfewLabel");
        _viewLabel = GetNode<Label>("HudMargin/HudVBox/TopBar/ViewLabel");
        _versionLabel = GetNode<Label>("VersionLabel");
        _toastContainer = GetNode<VBoxContainer>("ToastContainer");
        _pauseButton = GetNode<Button>("HudMargin/HudVBox/TopBar/SpeedButtons/PauseButton");
        _oneXButton = GetNode<Button>("HudMargin/HudVBox/TopBar/SpeedButtons/OneXButton");
        _fourXButton = GetNode<Button>("HudMargin/HudVBox/TopBar/SpeedButtons/FourXButton");
        _sixteenXButton = GetNode<Button>("HudMargin/HudVBox/TopBar/SpeedButtons/SixteenXButton");
        _slotBoard = GetNode<SlotBoardControl>("HudMargin/HudVBox/ContentPanel/ContentMargin/ContentSplit/BoardScroll/SlotBoard");
        _selectionTitleLabel = GetNode<Label>("HudMargin/HudVBox/ContentPanel/ContentMargin/ContentSplit/DetailPanel/DetailMargin/DetailVBox/SelectionTitleLabel");
        _detailHintLabel = GetNode<Label>("HudMargin/HudVBox/ContentPanel/ContentMargin/ContentSplit/DetailPanel/DetailMargin/DetailVBox/DetailHintLabel");
        _statusValueLabel = GetNode<Label>("HudMargin/HudVBox/ContentPanel/ContentMargin/ContentSplit/DetailPanel/DetailMargin/DetailVBox/StatusValueLabel");
        _aircraftValueLabel = GetNode<Label>("HudMargin/HudVBox/ContentPanel/ContentMargin/ContentSplit/DetailPanel/DetailMargin/DetailVBox/AircraftValueLabel");
        _slotValueLabel = GetNode<Label>("HudMargin/HudVBox/ContentPanel/ContentMargin/ContentSplit/DetailPanel/DetailMargin/DetailVBox/SlotValueLabel");
        _linkValueLabel = GetNode<Label>("HudMargin/HudVBox/ContentPanel/ContentMargin/ContentSplit/DetailPanel/DetailMargin/DetailVBox/LinkValueLabel");
        _waitingValueLabel = GetNode<Label>("HudMargin/HudVBox/ContentPanel/ContentMargin/ContentSplit/DetailPanel/DetailMargin/DetailVBox/WaitingValueLabel");
        _previewValueLabel = GetNode<Label>("HudMargin/HudVBox/ContentPanel/ContentMargin/ContentSplit/DetailPanel/DetailMargin/DetailVBox/PreviewValueLabel");
        _dragTooltipPanel = GetNode<PanelContainer>("DragTooltipPanel");
        _dragTooltipLabel = GetNode<Label>("DragTooltipPanel/DragTooltipLabel");

        var projectRoot = Path.GetFullPath(Path.Combine(ProjectSettings.GlobalizePath("res://"), "..", ".."));
        var version = VersionFileReader.ReadVersion(projectRoot);
        _versionLabel.Text = $"v{version}";
        _viewLabel.Text = "[보드]";
        var window = GetWindow();
        window.Title = $"Airport Tycoon v{version}";
        GD.Print(window.Title);

        var options = GameSimulationSession.CreateDefaultOptions(projectRoot, SceneFilePath, version);
        _session = new GameSimulationSession(options);

        _pauseButton.Pressed += TogglePause;
        _oneXButton.Pressed += () => SetSpeed(SimulationSpeed.OneX);
        _fourXButton.Pressed += () => SetSpeed(SimulationSpeed.FourX);
        _sixteenXButton.Pressed += () => SetSpeed(SimulationSpeed.SixteenX);
        _slotBoard.FlightSelected += SelectFlight;
        _slotBoard.DragStarted += BeginDrag;
        _slotBoard.DragMoved += UpdateDragPreview;
        _slotBoard.DragReleased += CommitDragIfPossible;

        if (string.Equals(System.Environment.GetEnvironmentVariable("AIRPORTTYCOON_START_PAUSED"), "1", StringComparison.OrdinalIgnoreCase))
        {
            _session.TogglePause();
        }

        _metricsLabel.Text = "OTP --   만족 --   평판 --";
        _captureBoardPath = System.Environment.GetEnvironmentVariable("AIRPORTTYCOON_CAPTURE_BOARD");

        DrainEvents();
        RefreshBoardAndDetails();
        RefreshHud();

        if (!string.IsNullOrWhiteSpace(_captureBoardPath))
        {
            CaptureBoardSoon();
        }
    }

    public override void _Process(double delta)
    {
        if (_session is null)
        {
            return;
        }

        _session.AdvanceFrame(delta);
        DrainEvents();
        RefreshBoardAndDetails();
        RefreshHud();
    }

    public override void _UnhandledInput(InputEvent @event)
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
        }
    }

    public override void _ExitTree()
    {
        _session?.Dispose();
        _session = null;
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

    private void SelectFlight(string flightNumber)
    {
        _selectedFlightNumber = flightNumber;
        RefreshBoardAndDetails();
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
        _slotPreviews = _session.BuildSlotPreviewMap(flightNumber);
        _selectedFlightNumber = flightNumber;
        RefreshBoardAndDetails();
    }

    private void UpdateDragPreview(TimeSpan? slotTime, Vector2 _)
    {
        _dragSlotTime = slotTime;
        _dragRejectionReason = null;

        if (_dragSlotTime.HasValue)
        {
            var preview = _slotPreviews.FirstOrDefault(item => item.SlotTime == _dragSlotTime.Value);
            _dragRejectionReason = preview?.RejectionReason;
        }

        RefreshBoardAndDetails();
    }

    private void CommitDragIfPossible(TimeSpan? slotTime)
    {
        if (_session is null || string.IsNullOrWhiteSpace(_dragFlightNumber) || !slotTime.HasValue)
        {
            ClearDragState();
            RefreshBoardAndDetails();
            return;
        }

        var preview = _slotPreviews.FirstOrDefault(item => item.SlotTime == slotTime.Value);
        if (preview is null || !preview.CanApply)
        {
            ShowDragTooltip(preview?.RejectionReason ?? "이 슬롯에는 배치할 수 없습니다.");
            ClearDragState(clearTooltip: false);
            RefreshBoardAndDetails();
            return;
        }

        var result = _session.ApplyReassign(_dragFlightNumber, slotTime.Value);
        if (result.Applied)
        {
            PushUiToast($"재배정 완료: {_dragFlightNumber} → {slotTime.Value:hh\\:mm}", isError: false);
        }
        else
        {
            ShowDragTooltip(result.RejectionReason ?? "재배정이 거부되었습니다.");
            PushUiToast(result.RejectionReason ?? "재배정이 거부되었습니다.", isError: true);
        }

        _selectedFlightNumber = _dragFlightNumber;
        ClearDragState(clearTooltip: result.Applied);
        RefreshBoardAndDetails();
    }

    private void RefreshBoardAndDetails()
    {
        if (_session is null)
        {
            return;
        }

        _boardSnapshot = _session.GetBoardSnapshot();
        if (string.IsNullOrWhiteSpace(_selectedFlightNumber) ||
            !_boardSnapshot.Flights.Any(flight => string.Equals(flight.FlightNumber, _selectedFlightNumber, StringComparison.OrdinalIgnoreCase)))
        {
            _selectedFlightNumber = _boardSnapshot.Flights
                .OrderBy(flight => flight.SlotTime)
                .FirstOrDefault()
                ?.FlightNumber;
        }

        _slotBoard.SetBoardState(_boardSnapshot, _selectedFlightNumber, _dragFlightNumber, _dragSlotTime, _dragRejectionReason, _slotPreviews);
        RefreshDetailPanel();
    }

    private void RefreshDetailPanel()
    {
        var selectedFlight = _boardSnapshot?.Flights.FirstOrDefault(flight =>
            string.Equals(flight.FlightNumber, _selectedFlightNumber, StringComparison.OrdinalIgnoreCase));

        if (selectedFlight is null)
        {
            _selectionTitleLabel.Text = "편 선택 대기";
            _detailHintLabel.Text = "블록을 클릭하면 상세 정보가 표시됩니다.";
            _statusValueLabel.Text = "-";
            _aircraftValueLabel.Text = "-";
            _slotValueLabel.Text = "-";
            _linkValueLabel.Text = "-";
            _waitingValueLabel.Text = "-";
            _previewValueLabel.Text = "드래그를 시작하면 영향 편 델타가 여기에 표시됩니다.";
            return;
        }

        var icon = selectedFlight.OperationType == RunwayOperationType.Arrival ? "▼" : "▲";
        _selectionTitleLabel.Text = $"{icon}{selectedFlight.FlightNumber}";
        _detailHintLabel.Text = $"{selectedFlight.RunwayId} · {selectedFlight.RotationId}";
        _statusValueLabel.Text = selectedFlight.StatusText;
        _aircraftValueLabel.Text = selectedFlight.AircraftId;
        _slotValueLabel.Text = $"{selectedFlight.SlotTime:hh\\:mm} ({selectedFlight.RunwayId})";
        _linkValueLabel.Text = $"{selectedFlight.LinkedFlightNumber} / 기체 {selectedFlight.AircraftId}";
        _waitingValueLabel.Text = selectedFlight.WaitingReason is null
            ? "-"
            : selectedFlight.ExpectedWaitMinutes.HasValue
                ? $"{selectedFlight.WaitingReason}, 예상 {selectedFlight.ExpectedWaitMinutes.Value}분"
                : $"{selectedFlight.WaitingReason}, 예상치 없음";
        _previewValueLabel.Text = BuildPreviewSummary(selectedFlight.FlightNumber);
    }

    private string BuildPreviewSummary(string selectedFlightNumber)
    {
        if (!_dragSlotTime.HasValue)
        {
            return "드래그를 시작하면 영향 편 델타가 여기에 표시됩니다.";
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

        var affected = preview.AffectedFlights
            .Where(flight => flight.DelayDeltaMinutes != 0 || string.Equals(flight.FlightNumber, selectedFlightNumber, StringComparison.OrdinalIgnoreCase))
            .Select(flight => $"{flight.FlightNumber} {(flight.DelayDeltaMinutes > 0 ? "+" : string.Empty)}{flight.DelayDeltaMinutes}m / 예상 {flight.PredictedDelayMinutes}m")
            .ToArray();

        return affected.Length == 0
            ? $"배치 가능: {_dragSlotTime.Value:hh\\:mm} (영향 편 없음)"
            : $"배치 가능: {_dragSlotTime.Value:hh\\:mm}\n{string.Join("\n", affected)}";
    }

    private void DrainEvents()
    {
        if (_session is null)
        {
            return;
        }

        foreach (var record in _session.DrainNewRecords())
        {
            var level = GetField(record, "level");
            if (!string.Equals(level, "WARN", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(level, "ERROR", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            PushUiToast(BuildToastMessage(record, level!), string.Equals(level, "ERROR", StringComparison.OrdinalIgnoreCase));
        }
    }

    private void PushUiToast(string message, bool isError)
    {
        var toast = new Label
        {
            Text = message,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            CustomMinimumSize = new Vector2(260, 0),
        };
        toast.AddThemeFontSizeOverride("font_size", 16);
        toast.Modulate = isError
            ? new Color(0.96f, 0.44f, 0.37f)
            : new Color(0.98f, 0.79f, 0.33f);
        _toastContainer.AddChild(toast);

        while (_toastContainer.GetChildCount() > 3)
        {
            _toastContainer.GetChild(0).QueueFree();
        }
    }

    private void RefreshHud()
    {
        if (_session is null)
        {
            return;
        }

        _clockLabel.Text = _session.CurrentTime.ToString(@"hh\:mm");
        _clockLabel.Modulate = _session.IsPaused ? new Color(0.65f, 0.73f, 0.79f) : Colors.White;
        _curfewLabel.Text = $"커퓨 - {FormatRemaining(_session.EndTime - _session.CurrentTime)}";
        _pauseButton.SetPressedNoSignal(_session.IsPaused);
        _oneXButton.SetPressedNoSignal(!_session.IsPaused && _session.CurrentSpeed == SimulationSpeed.OneX);
        _fourXButton.SetPressedNoSignal(!_session.IsPaused && _session.CurrentSpeed == SimulationSpeed.FourX);
        _sixteenXButton.SetPressedNoSignal(!_session.IsPaused && _session.CurrentSpeed == SimulationSpeed.SixteenX);
    }

    private void ClearDragState(bool clearTooltip = true)
    {
        _dragFlightNumber = null;
        _dragSlotTime = null;
        _dragRejectionReason = null;
        _slotPreviews = Array.Empty<BoardSlotPreview>();
        if (clearTooltip)
        {
            _dragTooltipPanel.Visible = false;
            _dragTooltipLabel.Text = string.Empty;
        }
    }

    private void ShowDragTooltip(string message)
    {
        _dragTooltipLabel.Text = message;
        _dragTooltipPanel.Visible = !string.IsNullOrWhiteSpace(message);
    }

    private async void CaptureBoardSoon()
    {
        try
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

            if (string.IsNullOrWhiteSpace(_captureBoardPath))
            {
                return;
            }

            var directory = Path.GetDirectoryName(_captureBoardPath);
            if (!string.IsNullOrWhiteSpace(directory))
            {
                Directory.CreateDirectory(directory);
            }

            RefreshBoardAndDetails();

            var image = GetViewport().GetTexture().GetImage();
            var saveError = image.SavePng(_captureBoardPath);
            GD.Print($"Board capture save result: {saveError} path={_captureBoardPath}");

            if (!string.Equals(System.Environment.GetEnvironmentVariable("AIRPORTTYCOON_CAPTURE_EXIT"), "0", StringComparison.OrdinalIgnoreCase))
            {
                GetTree().Quit();
            }
        }
        catch (Exception exception)
        {
            GD.PushError($"Board capture failed: {exception}");
        }
    }

    private static string BuildToastMessage(SimEventRecord record, string level)
    {
        var icon = string.Equals(level, "ERROR", StringComparison.OrdinalIgnoreCase) ? "⛔" : "⚠";
        var flight = GetField(record, "flight") ?? GetField(record, "departureFlight") ?? GetField(record, "arrivalFlight") ?? "미상";
        var reason = GetField(record, "reason");
        return reason is null
            ? $"{icon} {flight} · {record.Type}"
            : $"{icon} {flight} · {reason}";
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
}
