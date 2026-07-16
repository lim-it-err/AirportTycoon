using AirportTycoon.Core.Simulation;
using AirportTycoon.Game.Runtime;
using Godot;

namespace AirportTycoon.Game.Scripts;

public partial class SlotBoardControl : Control
{
    private const float LeftLabelWidth = 148.0f;
    private const float BaseBlockHeight = 22.0f;
    private const float BaseLanePadding = 8.0f;
    private const float DragThreshold = 5.0f;
    private const float SlotMinutes = 5.0f;
    private const float FullLabelBlockWidth = 96.0f;
    private const float AbbreviatedLabelBlockWidth = 60.0f;
    private const float IconOnlyBlockWidth = 24.0f;
    private const float MinimumHitHeight = 28.0f;
    private const float MinimumViewportWidth = 320.0f;
    private static readonly float[] MinuteWidths = { 8.7f, 4.35f, 2.175f };

    private BoardSnapshot? _snapshot;
    private string? _selectedFlightNumber;
    private string? _dragFlightNumber;
    private TimeSpan? _dragSlotTime;
    private string? _dragStandId;
    private string? _dragRejectionReason;
    private IReadOnlyDictionary<TimeSpan, BoardSlotPreview> _slotPreviews = new Dictionary<TimeSpan, BoardSlotPreview>();
    private IReadOnlyDictionary<string, StandReassignPreview> _standPreviews = new Dictionary<string, StandReassignPreview>(StringComparer.OrdinalIgnoreCase);
    private readonly List<BlockHit> _blockHits = new();
    private bool _showAllChains;
    private string? _pressedFlightNumber;
    private DragKind _pressedDragKind = DragKind.None;
    private bool _pressedFlightLocked;
    private bool _canSwitchStandDragMode;
    private Vector2 _pressPosition;
    private bool _isDragging;
    private bool _isBoardPanning;
    private Vector2 _lastPanPosition;
    private float _horizontalViewportOffset;
    private BoardZoomLevel _zoom = BoardZoomLevel.ThreeHours;
    private BoardLayout? _drawLayout;
    private BoardLayout? _dragLayout;
    private bool _showAirlineTagLayer;
    private readonly HashSet<string> _contractRotationIds = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _collapsedStandGroupIds = new(StringComparer.OrdinalIgnoreCase);
    private IReadOnlyList<StandGroupDefinition> _configuredStandGroups = Array.Empty<StandGroupDefinition>();

    private float HeaderHeight => GetActiveLayout().HeaderHeight;

    private float RunwayRowHeight => GetActiveLayout().RunwayRowHeight;

    private float RunwayRowsHeight => GetActiveLayout().RunwayRowsHeight;

    private float WaitingTrayHeight => GetActiveLayout().WaitingTrayHeight;

    private float StandRowHeight => GetActiveLayout().StandRowHeight;

    private float BlockHeight => Math.Max(18.0f, Math.Min(30.0f, StandRowHeight * 0.52f));

    private float LanePadding => Math.Max(5.0f, BaseLanePadding * GetActiveLayout().RowScale);

    public event Action<string>? FlightSelected;
    public event Action<string>? DragStarted;
    public event Action<TimeSpan?, Vector2>? DragMoved;
    public event Action<TimeSpan?>? DragReleased;
    public event Action<string>? StandDragStarted;
    public event Action<string?, Vector2>? StandDragMoved;
    public event Action<string?, Vector2>? StandDragReleased;
    public event Action<string>? RotationShiftDragStarted;
    public event Action<TimeSpan?, Vector2>? RotationShiftDragMoved;
    public event Action<TimeSpan?>? RotationShiftDragReleased;
    public event Action<string>? LockedBlockDragAttempted;
    public event Action<float>? HorizontalPanRequested;
    public event Action<string>? DiagnosticEvent;

    public double LastDrawDurationMilliseconds { get; private set; }

    public int GetRecommendedScrollX(TimeSpan time, float viewportWidth)
    {
        if (_snapshot is null)
        {
            return 0;
        }

        var target = GetContentSlotX(time) - LeftLabelWidth - ((viewportWidth - LeftLabelWidth) * 0.35f);
        return ClampScrollX(target, viewportWidth);
    }

    public int GetScrollXForCenterTime(TimeSpan time, float viewportWidth)
    {
        if (_snapshot is null)
        {
            return 0;
        }

        var target = GetContentSlotX(time) - LeftLabelWidth - ((viewportWidth - LeftLabelWidth) * 0.5f);
        return ClampScrollX(target, viewportWidth);
    }

    public TimeSpan GetViewportCenterTime(int scrollX, float viewportWidth)
    {
        if (_snapshot is null)
        {
            return TimeSpan.Zero;
        }

        var visibleMinutes = (scrollX + Math.Max(0.0f, (viewportWidth - LeftLabelWidth) * 0.5f)) / GetMinuteWidth();
        var center = _snapshot.StartTime + TimeSpan.FromMinutes(visibleMinutes);
        return center < _snapshot.StartTime
            ? _snapshot.StartTime
            : center > _snapshot.EndTime
                ? _snapshot.EndTime
                : center;
    }

    public float GetMaxHorizontalViewportOffset(float viewportWidth)
    {
        return Math.Max(0.0f, GetScrollableContentWidth() - Math.Max(LeftLabelWidth, viewportWidth));
    }

    public BoardZoomLevel Zoom => _zoom;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Pass;
        CustomMinimumSize = new Vector2(MinimumViewportWidth, 240.0f);
        // 세로는 ScrollContainer 뷰포트를 항상 가득 채운다 — 컨트롤 rect가 렌더 내용보다
        // 작아지면 rect 밖 행(G5 이하)이 _GuiInput을 못 받는다 (TKT-052 실기기 로그로 확정).
        SizeFlagsHorizontal = SizeFlags.ExpandFill;
        SizeFlagsVertical = SizeFlags.ExpandFill;
    }

    public void SetZoom(BoardZoomLevel zoom)
    {
        if (_zoom == zoom)
        {
            return;
        }

        _zoom = zoom;
        RefreshMinimumSize();
        QueueRedraw();
    }

    public void SetHorizontalViewportOffset(float horizontalViewportOffset)
    {
        var clamped = Math.Min(GetMaxHorizontalViewportOffset(Size.X), Math.Max(0.0f, horizontalViewportOffset));
        if (Math.Abs(_horizontalViewportOffset - clamped) < 0.01f)
        {
            return;
        }

        _horizontalViewportOffset = clamped;
        QueueRedraw();
    }

    public void SetChainLayerVisible(bool showAllChains)
    {
        if (_showAllChains == showAllChains)
        {
            return;
        }

        _showAllChains = showAllChains;
        QueueRedraw();
    }

    public void SetAirlineTagLayerVisible(bool showAirlineTagLayer)
    {
        if (_showAirlineTagLayer == showAirlineTagLayer)
        {
            return;
        }

        _showAirlineTagLayer = showAirlineTagLayer;
        QueueRedraw();
    }

    public void SetContractRotationIds(IEnumerable<string>? contractRotationIds)
    {
        _contractRotationIds.Clear();
        foreach (var rotationId in contractRotationIds ?? Array.Empty<string>())
        {
            if (!string.IsNullOrWhiteSpace(rotationId))
            {
                _contractRotationIds.Add(rotationId);
            }
        }

        QueueRedraw();
    }

    public void SetStandGroups(IReadOnlyList<StandGroupDefinition>? standGroups)
    {
        _configuredStandGroups = standGroups ?? Array.Empty<StandGroupDefinition>();
        var knownGroupIds = _configuredStandGroups
            .Select(group => group.GroupId)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        _collapsedStandGroupIds.RemoveWhere(groupId => !knownGroupIds.Contains(groupId));
        RefreshMinimumSize();
        QueueRedraw();
    }

    public void SetCollapsedStandGroups(IEnumerable<string>? groupIds)
    {
        _collapsedStandGroupIds.Clear();
        var knownGroupIds = _configuredStandGroups
            .Select(group => group.GroupId)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var groupId in groupIds ?? Array.Empty<string>())
        {
            if (!string.IsNullOrWhiteSpace(groupId) && knownGroupIds.Contains(groupId))
            {
                _collapsedStandGroupIds.Add(groupId.Trim());
            }
        }

        RefreshMinimumSize();
        QueueRedraw();
    }

    public void SetBoardState(
        BoardSnapshot? snapshot,
        string? selectedFlightNumber,
        string? dragFlightNumber,
        TimeSpan? dragSlotTime,
        string? dragStandId,
        string? dragRejectionReason,
        IReadOnlyList<BoardSlotPreview>? slotPreviews,
        IReadOnlyList<StandReassignPreview>? standPreviews)
    {
        _snapshot = snapshot;
        _selectedFlightNumber = selectedFlightNumber;
        _dragFlightNumber = dragFlightNumber;
        _dragSlotTime = dragSlotTime;
        _dragStandId = dragStandId;
        _dragRejectionReason = dragRejectionReason;
        _slotPreviews = (slotPreviews ?? Array.Empty<BoardSlotPreview>()).ToDictionary(preview => preview.SlotTime);
        _standPreviews = (standPreviews ?? Array.Empty<StandReassignPreview>()).ToDictionary(preview => preview.StandId, StringComparer.OrdinalIgnoreCase);

        RefreshMinimumSize();
        QueueRedraw();
    }

    public override void _GuiInput(InputEvent @event)
    {
        if (_snapshot is null)
        {
            return;
        }

        switch (@event)
        {
            case InputEventMouseButton mouseButton when IsWheelEvent(mouseButton):
                ReleasePointerState();
                return;
            case InputEventMouseButton mouseButton when mouseButton.ButtonIndex == MouseButton.Left && mouseButton.Pressed:
                DiagnosticEvent?.Invoke($"input gui left down local={FormatPosition(mouseButton.Position)}");
                UpdateBlockTooltip(mouseButton.Position);
                if (HandleMousePressed(mouseButton.Position))
                {
                    AcceptEvent();
                }

                break;
            case InputEventMouseMotion mouseMotion:
                UpdateBlockTooltip(mouseMotion.Position);
                if (HandleMouseMotion(mouseMotion.Position))
                {
                    AcceptEvent();
                }

                break;
            case InputEventMouseButton mouseButton when mouseButton.ButtonIndex == MouseButton.Left && !mouseButton.Pressed:
                DiagnosticEvent?.Invoke($"input gui left up local={FormatPosition(mouseButton.Position)}");
                UpdateBlockTooltip(mouseButton.Position);
                if (HandleMouseReleased(mouseButton.Position))
                {
                    AcceptEvent();
                }

                break;
        }
    }

    public override void _Input(InputEvent @event)
    {
        if (@event is InputEventMouseButton { ButtonIndex: MouseButton.Left } mouseButton)
        {
            DiagnosticEvent?.Invoke($"input raw left {(mouseButton.Pressed ? "down" : "up")} win={FormatPosition(mouseButton.Position)} local={FormatPosition(ToLocalDiagnosticPosition(mouseButton.Position))}");
        }

        if (@event is InputEventMouseMotion motion &&
            HasPointerState &&
            (motion.ButtonMask & MouseButtonMask.Left) == 0)
        {
            ReleasePointerState();
        }
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: false })
        {
            ReleasePointerState();
        }
    }

    public override void _Notification(int what)
    {
        if (what == NotificationResized)
        {
            RefreshMinimumSize();
            QueueRedraw();
            return;
        }

        if (what == NotificationMouseExit ||
            what == NotificationFocusExit ||
            what == NotificationExitTree)
        {
            ReleasePointerState();
        }
    }

    public override void _Draw()
    {
            var startedAt = Time.GetTicksUsec();
        try
        {
            RefreshMinimumSize();
            _drawLayout = _snapshot is null ? null : CaptureLayout();
            DrawPanel();

            if (_snapshot is null)
            {
                DrawCenteredText(new Rect2(Vector2.Zero, Size), "보드 로딩 중...");
                return;
            }

            _blockHits.Clear();
            DrawTimeAxis();
            DrawRunwayRow();
            DrawWaitingTray();
            DrawStandRows();
            DrawCurfewWall();
            DrawSlotPreviewSlots();
            DrawStandPreviewRows();
            DrawPastDim();
            DrawCurrentTimeLine();
            DrawSelectedTimeGuides();
            DrawConnectors();
            DrawChainLayer();
            DrawRunwayBlocks();
            DrawStandBlocks();
            DrawPreviewDeltas();
            DrawStickyLabelsOverlay();
        }
        finally
        {
            LastDrawDurationMilliseconds = (Time.GetTicksUsec() - startedAt) / 1000.0;
        }
    }

    private Vector2 ToLocalDiagnosticPosition(Vector2 viewportPosition)
    {
        return GetGlobalTransformWithCanvas().AffineInverse() * viewportPosition;
    }

    private bool HandleMousePressed(Vector2 position)
    {
        if (TryToggleStandGroupAt(position))
        {
            DiagnosticEvent?.Invoke($"stand group toggle {FormatPosition(position)}");
            ReleasePointerState();
            return true;
        }

        var hit = FindBlock(position);
        DiagnosticEvent?.Invoke($"click y={position.Y:F1} | {FormatStandRows()} | 판정={GetStandAtPosition(position) ?? "null"} | hit={(hit is null ? "null" : $"{hit.FlightNumber}:{hit.Kind}")} | Size.Y={Size.Y:F1}");
        if (hit is null)
        {
            DiagnosticEvent?.Invoke($"hit null {FormatPosition(position)}");
            ReleasePointerState();
            _isBoardPanning = true;
            _pressPosition = position;
            _lastPanPosition = position;
            return true;
        }

        _pressedFlightNumber = hit.FlightNumber;
        _pressedFlightLocked = hit.IsLocked;
        _pressedDragKind = hit.Kind;
        _canSwitchStandDragMode = hit.Kind == DragKind.Stand;
        _pressPosition = position;
        _dragLayout = CaptureLayout();
        DiagnosticEvent?.Invoke($"hit {hit.FlightNumber} {hit.Kind} {FormatPosition(position)} {FormatRowLayout()}");
        FlightSelected?.Invoke(hit.FlightNumber);
        return true;
    }

    private bool HandleMouseMotion(Vector2 position)
    {
        if (_isBoardPanning)
        {
            var deltaX = position.X - _lastPanPosition.X;
            _lastPanPosition = position;
            if (Math.Abs(deltaX) > 0.01f)
            {
                HorizontalPanRequested?.Invoke(-deltaX);
            }

            return true;
        }

        if (string.IsNullOrWhiteSpace(_pressedFlightNumber))
        {
            return false;
        }

        if (_pressedFlightLocked && _pressedDragKind == DragKind.Stand)
        {
            if (position.DistanceTo(_pressPosition) >= DragThreshold)
            {
                LockedBlockDragAttempted?.Invoke(_pressedFlightNumber);
                ReleasePointerState();
            }

            return true;
        }

        if (!_isDragging)
        {
            if (position.DistanceTo(_pressPosition) < DragThreshold)
            {
                return true;
            }

            _isDragging = true;
            if (_pressedDragKind == DragKind.Slot)
            {
                DiagnosticEvent?.Invoke($"drag start slot {_pressedFlightNumber}");
                DragStarted?.Invoke(_pressedFlightNumber);
            }
            else if (_pressedDragKind == DragKind.Stand)
            {
                SwitchStandDragMode(ResolveStandOriginDragKind(position), "start");
            }
            else if (_pressedDragKind == DragKind.WaitingTray)
            {
                DiagnosticEvent?.Invoke($"drag start waiting {_pressedFlightNumber}");
                StandDragStarted?.Invoke(_pressedFlightNumber);
            }
        }
        else if (_canSwitchStandDragMode)
        {
            SwitchStandDragMode(ResolveStandOriginDragKind(position), "mode");
        }

        if (_pressedDragKind == DragKind.Slot)
        {
            DragMoved?.Invoke(GetSlotAtPosition(position), position);
        }
        else if (_pressedDragKind == DragKind.RotationShift)
        {
            RotationShiftDragMoved?.Invoke(GetSlotAtPosition(position), position);
        }
        else if (_pressedDragKind is DragKind.Stand or DragKind.WaitingTray)
        {
            StandDragMoved?.Invoke(GetStandAtPosition(position), position);
        }

        return true;
    }

    private DragKind ResolveStandOriginDragKind(Vector2 position)
    {
        var delta = position - _pressPosition;
        return BoardDragModeResolver.ResolveStandOriginDrag(delta.X, delta.Y, StandRowHeight) == BoardDragMode.StandChange
            ? DragKind.Stand
            : DragKind.RotationShift;
    }

    private void SwitchStandDragMode(DragKind nextKind, string phase)
    {
        if (string.IsNullOrWhiteSpace(_pressedFlightNumber) ||
            nextKind is not (DragKind.Stand or DragKind.RotationShift))
        {
            return;
        }

        if (nextKind == _pressedDragKind && !string.Equals(phase, "start", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        _pressedDragKind = nextKind;
        if (nextKind == DragKind.Stand)
        {
            DiagnosticEvent?.Invoke($"drag {phase} stand {_pressedFlightNumber} {FormatRowLayout()}");
            StandDragStarted?.Invoke(_pressedFlightNumber);
        }
        else
        {
            DiagnosticEvent?.Invoke($"drag {phase} rotation {_pressedFlightNumber} {FormatRowLayout()}");
            RotationShiftDragStarted?.Invoke(_pressedFlightNumber);
        }
    }

    private bool HandleMouseReleased(Vector2 position)
    {
        var handled = HasPointerState;
        if (_isDragging)
        {
            if (_pressedDragKind == DragKind.Slot)
            {
                DragReleased?.Invoke(GetSlotAtPosition(position));
            }
            else if (_pressedDragKind == DragKind.RotationShift)
            {
                RotationShiftDragReleased?.Invoke(GetSlotAtPosition(position));
            }
            else if (_pressedDragKind is DragKind.Stand or DragKind.WaitingTray)
            {
                StandDragReleased?.Invoke(GetStandAtPosition(position), position);
            }
        }

        ReleasePointerState();
        return handled;
    }

    private bool HasPointerState =>
        _isBoardPanning ||
        _isDragging ||
        !string.IsNullOrWhiteSpace(_pressedFlightNumber) ||
        _pressedDragKind != DragKind.None;

    private void ReleasePointerState()
    {
        _pressedFlightNumber = null;
        _pressedFlightLocked = false;
        _pressedDragKind = DragKind.None;
        _canSwitchStandDragMode = false;
        _dragLayout = null;
        _isDragging = false;
        _isBoardPanning = false;
    }

    private void DrawPanel()
    {
        DrawRect(new Rect2(Vector2.Zero, Size), new Color("#141C2C"));
        DrawRect(new Rect2(Vector2.Zero, Size), new Color("#24314A"), false, 1.0f);
    }

    private void DrawTimeAxis()
    {
        if (_snapshot is null)
        {
            return;
        }

        var font = ThemeDB.FallbackFont;
        var fontSize = 12;
        var minuteWidth = GetMinuteWidth();
        for (var slot = _snapshot.StartTime; slot <= _snapshot.EndTime; slot += TimeSpan.FromMinutes(30))
        {
            var x = GetSlotX(slot);
            DrawLine(new Vector2(x, HeaderHeight - 10.0f), new Vector2(x, Size.Y - 16.0f), new Color("#24314A"), 1.5f);
            DrawString(font, new Vector2(x + 4.0f, 18.0f), slot.ToString(@"hh\:mm"), HorizontalAlignment.Left, -1, fontSize, new Color("#7D8EA8"));
        }

        if (_zoom != BoardZoomLevel.SixHours)
        {
            for (var slot = _snapshot.StartTime; slot <= _snapshot.EndTime; slot += TimeSpan.FromMinutes(5))
            {
                var x = GetSlotX(slot);
                DrawLine(new Vector2(x, HeaderHeight), new Vector2(x, Size.Y - 16.0f), new Color("#1A2438"), minuteWidth >= 6.0f ? 1.1f : 0.9f);
            }
        }

        DrawLine(new Vector2(LeftLabelWidth, HeaderHeight), new Vector2(Size.X - 12.0f, HeaderHeight), new Color("#24314A"), 1.0f);
    }

    private void DrawCurfewWall()
    {
        if (_snapshot?.CurfewTime is not { } curfewTime ||
            curfewTime < _snapshot.StartTime ||
            curfewTime > _snapshot.EndTime)
        {
            return;
        }

        var x = GetSlotX(curfewTime);
        var contentRight = Size.X - 12.0f;
        if (x < contentRight)
        {
            var shadeLeft = Math.Max(LeftLabelWidth, x);
            DrawRect(
                new Rect2(shadeLeft, HeaderHeight, Math.Max(0.0f, contentRight - shadeLeft), Size.Y - HeaderHeight - 16.0f),
                new Color(0.5f, 0.09f, 0.09f, 0.20f));
        }

        if (x >= LeftLabelWidth && x <= contentRight)
        {
            DrawLine(new Vector2(x, HeaderHeight - 18.0f), new Vector2(x, Size.Y - 16.0f), new Color("#F09090"), 2.4f);
            DrawString(ThemeDB.FallbackFont, new Vector2(x + 6.0f, HeaderHeight - 15.0f), "커퓨", HorizontalAlignment.Left, 64.0f, 11, new Color("#F09090"));
        }
    }

    private void DrawRunwayRow()
    {
        if (_snapshot is null)
        {
            return;
        }

        foreach (var runwayId in GetRunwayIds())
        {
            var top = GetRunwayRowTop(runwayId);
            var index = GetRunwayIndex(runwayId);
            DrawRect(new Rect2(0, top, LeftLabelWidth, RunwayRowHeight), new Color("#10192A"));
            DrawRect(new Rect2(LeftLabelWidth, top, Size.X - LeftLabelWidth, RunwayRowHeight), new Color(index % 2 == 0 ? "#0E1420" : "#111A29"));
            DrawString(ThemeDB.FallbackFont, new Vector2(12.0f, top + (RunwayRowHeight * 0.36f)), runwayId, HorizontalAlignment.Left, LeftLabelWidth - 24.0f, 13, new Color("#C9D4E5"));
            DrawString(ThemeDB.FallbackFont, new Vector2(12.0f, top + (RunwayRowHeight * 0.66f)), "▼ 도착 / ▲ 출발", HorizontalAlignment.Left, LeftLabelWidth - 24.0f, 10, new Color("#7D8EA8"));
        }
    }

    private void DrawWaitingTray()
    {
        if (_snapshot is null)
        {
            return;
        }

        var top = HeaderHeight + RunwayRowsHeight;
        DrawRect(new Rect2(0, top, LeftLabelWidth, WaitingTrayHeight), new Color("#10192A"));
        DrawRect(new Rect2(LeftLabelWidth, top, Size.X - LeftLabelWidth, WaitingTrayHeight), new Color("#0F1826"));
        DrawString(ThemeDB.FallbackFont, new Vector2(12.0f, top + Math.Min(22.0f, WaitingTrayHeight * 0.48f)), "게이트 대기", HorizontalAlignment.Left, LeftLabelWidth - 24.0f, 12, new Color("#C9D4E5"));

        if (_snapshot.WaitingFlights.Count == 0)
        {
            DrawString(ThemeDB.FallbackFont, new Vector2(12.0f, top + Math.Min(38.0f, WaitingTrayHeight * 0.82f)), "없음", HorizontalAlignment.Left, LeftLabelWidth - 24.0f, 10, new Color("#6A7890"));
            return;
        }

        var trayX = 8.0f;
        var waitIndex = 0;
        foreach (var waitingFlight in _snapshot.WaitingFlights.Take(2))
        {
            var rect = new Rect2(trayX, top + 8.0f + (waitIndex * 24.0f), LeftLabelWidth - 16.0f, 22.0f);
            DrawRect(rect, new Color("#3A2E14"));
            DrawRect(rect, IsSelected(waitingFlight.ArrivalFlightNumber, waitingFlight.DepartureFlightNumber) ? new Color("#D6E4F8") : new Color("#E5A93D"), false, 1.5f);
            DrawString(ThemeDB.FallbackFont, new Vector2(rect.Position.X + 6.0f, rect.Position.Y + 11.0f), $"⏸ {waitingFlight.WaitingReason} {FormatElapsed(waitingFlight.OnboardWaitMinutes)}", HorizontalAlignment.Left, rect.Size.X - 12.0f, 10, new Color("#F7D693"));
            DrawString(ThemeDB.FallbackFont, new Vector2(rect.Position.X + 6.0f, rect.Position.Y + 20.0f), $"{waitingFlight.ArrivalFlightNumber} · 👥 {waitingFlight.PassengerCount}", HorizontalAlignment.Left, rect.Size.X - 12.0f, 9, new Color("#F7D693"));
            _blockHits.Add(new BlockHit(waitingFlight.ArrivalFlightNumber, rect, false, DragKind.WaitingTray, BuildWaitingTooltip(waitingFlight)));
            waitIndex++;
        }
    }

    private void DrawStandRows()
    {
        if (_snapshot is null)
        {
            return;
        }

        var rows = BuildVisibleStandRows();
        for (var rowIndex = 0; rowIndex < rows.Count; rowIndex++)
        {
            var row = rows[rowIndex];
            var top = GetStandRowTopByVisibleRow(rowIndex);
            if (row.Kind == StandBoardRowKind.Group && row.Group is not null)
            {
                DrawStandGroupRow(row.Group, top, rowIndex);
                continue;
            }

            if (!row.StandIndex.HasValue)
            {
                continue;
            }

            DrawStandRow(_snapshot.Stands[row.StandIndex.Value], top, rowIndex);
        }
    }

    private void DrawStandRow(BoardStandSnapshot stand, float top, int rowIndex)
    {
        DrawRect(new Rect2(0, top, LeftLabelWidth, StandRowHeight), new Color("#10192A"));
        DrawRect(new Rect2(LeftLabelWidth, top, Size.X - LeftLabelWidth, StandRowHeight), new Color(rowIndex % 2 == 0 ? "#0E1420" : "#111A29"));

        var label = stand.StandType switch
        {
            StandType.ContactDouble => $"GATE {stand.StandId} ⊫ 대형기",
            StandType.Remote => $"RMT {stand.StandId} 🚌 버스",
            _ => $"GATE {stand.StandId} 일반",
        };
        DrawString(ThemeDB.FallbackFont, new Vector2(12.0f, top + 22.0f), label, HorizontalAlignment.Left, LeftLabelWidth - 24.0f, 12, new Color("#C9D4E5"));
    }

    private void DrawStandGroupRow(StandGroupDefinition group, float top, int rowIndex)
    {
        if (_snapshot is null)
        {
            return;
        }

        var summary = BuildStandGroupSummary(group);
        var collapsed = _collapsedStandGroupIds.Contains(group.GroupId);
        var fill = rowIndex % 2 == 0 ? new Color("#142033") : new Color("#16243A");
        DrawRect(new Rect2(0, top, LeftLabelWidth, StandRowHeight), new Color("#111C2E"));
        DrawRect(new Rect2(LeftLabelWidth, top, Size.X - LeftLabelWidth, StandRowHeight), fill);
        if (summary.WarningCount > 0)
        {
            DrawRect(new Rect2(0, top + 3.0f, 4.0f, StandRowHeight - 6.0f), new Color("#E5A93D"));
        }

        var icon = collapsed ? "▸" : "▾";
        DrawString(ThemeDB.FallbackFont, new Vector2(12.0f, top + 22.0f), $"{icon} {group.Title}", HorizontalAlignment.Left, LeftLabelWidth - 24.0f, 12, new Color("#D6E4F8"));
        DrawString(ThemeDB.FallbackFont, new Vector2(12.0f, top + 39.0f), $"{summary.OccupiedCount}/{summary.TotalCount} 점유", HorizontalAlignment.Left, LeftLabelWidth - 24.0f, 10, new Color("#8FA1BA"));

        var barRect = new Rect2(LeftLabelWidth + 12.0f, top + (StandRowHeight * 0.5f) - 4.0f, 116.0f, 8.0f);
        DrawRect(barRect, new Color("#0A101B"));
        DrawRect(new Rect2(barRect.Position, new Vector2(barRect.Size.X * summary.OccupancyRatio, barRect.Size.Y)), summary.WarningCount > 0 ? new Color("#E5A93D") : new Color("#35C4D7"));
        DrawRect(barRect, new Color("#40506B"), false, 1.0f);

        if (summary.WarningCount > 0)
        {
            var text = $"⚠ {summary.WarningCount}";
            var badgeRect = new Rect2(barRect.End.X + 10.0f, top + (StandRowHeight * 0.5f) - 10.0f, 42.0f, 20.0f);
            DrawRect(badgeRect, new Color("#4A3616"));
            DrawRect(badgeRect, new Color("#E5A93D"), false, 1.2f);
            DrawString(ThemeDB.FallbackFont, new Vector2(badgeRect.Position.X + 7.0f, GetTextBaselineY(badgeRect, 10)), text, HorizontalAlignment.Left, badgeRect.Size.X - 10.0f, 10, new Color("#F7D693"));
        }
    }

    private void DrawSlotPreviewSlots()
    {
        if (_snapshot is null || string.IsNullOrWhiteSpace(_dragFlightNumber) || _slotPreviews.Count == 0 || _dragStandId is not null)
        {
            return;
        }

        foreach (var preview in _slotPreviews.Values)
        {
            var rect = GetRunwaySlotPreviewRect(preview.SlotTime, 1.0f);
            var color = preview.CanApply
                ? new Color(0.21f, 0.77f, 0.84f, 0.14f)
                : new Color(0.88f, 0.32f, 0.32f, 0.12f);
            DrawRect(rect, color);
        }

        if (_dragSlotTime.HasValue)
        {
            var frameColor = string.IsNullOrWhiteSpace(_dragRejectionReason) ? new Color("#35C4D7") : new Color("#E05252");
            DrawRect(GetRunwaySlotPreviewRect(_dragSlotTime.Value, 3.0f), frameColor, false, 2.0f);
        }
    }

    private Rect2 GetRunwaySlotPreviewRect(TimeSpan slotTime, float insetY)
    {
        var width = Math.Max(10.0f, SlotMinutes * GetMinuteWidth());
        var x = GetSlotX(slotTime) - (width * 0.5f);
        return new Rect2(x + 1.0f, GetRunwayRowTop(GetDragRunwayId()) + insetY, width - 2.0f, RunwayRowHeight - (insetY * 2.0f));
    }

    private void DrawStandPreviewRows()
    {
        if (_snapshot is null || string.IsNullOrWhiteSpace(_dragFlightNumber) || _standPreviews.Count == 0)
        {
            return;
        }

        for (var index = 0; index < _snapshot.Stands.Count; index++)
        {
            var stand = _snapshot.Stands[index];
            if (!_standPreviews.TryGetValue(stand.StandId, out var preview))
            {
                continue;
            }

            if (!TryGetStandRowTop(index, out var top))
            {
                continue;
            }

            var rect = new Rect2(LeftLabelWidth + 1.0f, top + 3.0f, Size.X - LeftLabelWidth - 14.0f, StandRowHeight - 6.0f);
            var color = preview.CanApply
                ? preview.PenaltyMinutes > 0
                    ? new Color(0.90f, 0.66f, 0.24f, 0.12f)
                    : new Color(0.21f, 0.77f, 0.84f, 0.12f)
                : new Color(0.88f, 0.32f, 0.32f, 0.10f);
            DrawRect(rect, color);

            if (string.Equals(_dragStandId, stand.StandId, StringComparison.OrdinalIgnoreCase))
            {
                var frameColor = preview.CanApply
                    ? preview.PenaltyMinutes > 0 ? new Color("#E5A93D") : new Color("#35C4D7")
                    : new Color("#E05252");
                DrawRect(rect, frameColor, false, 2.0f);
            }

            var previewText = !preview.CanApply
                ? "점유 중"
                : preview.PenaltyMinutes > 0
                    ? FormatPreviewPenalty(preview)
                    : "정상";
            DrawString(ThemeDB.FallbackFont, new Vector2(rect.End.X - 58.0f, rect.Position.Y + 16.0f), previewText, HorizontalAlignment.Left, 56.0f, 10, preview.CanApply ? new Color("#C9D4E5") : new Color("#F09090"));
        }
    }

    private static string FormatPreviewPenalty(StandReassignPreview preview)
    {
        return !string.IsNullOrWhiteSpace(preview.PenaltyReason) &&
               preview.PenaltyReason.Contains("버스", StringComparison.OrdinalIgnoreCase)
            ? $"버스 +{preview.PenaltyMinutes}m"
            : $"+{preview.PenaltyMinutes}m";
    }

    private void DrawPastDim()
    {
        if (_snapshot is null)
        {
            return;
        }

        var pastWidth = Math.Max(0.0f, GetSlotX(_snapshot.CurrentTime) - LeftLabelWidth);
        if (pastWidth <= 0)
        {
            return;
        }

        DrawRect(new Rect2(LeftLabelWidth, HeaderHeight, pastWidth, Size.Y - HeaderHeight - 16.0f), new Color(0.04f, 0.06f, 0.10f, 0.42f));
    }

    private void DrawCurrentTimeLine()
    {
        if (_snapshot is null)
        {
            return;
        }

        var x = GetSlotX(_snapshot.CurrentTime);
        DrawLine(new Vector2(x, HeaderHeight), new Vector2(x, Size.Y - 16.0f), new Color("#35C4D7"), 2.0f);
        DrawString(ThemeDB.FallbackFont, new Vector2(x + 6.0f, HeaderHeight + 14.0f), _snapshot.CurrentTime.ToString(@"hh\:mm"), HorizontalAlignment.Left, -1, 11, new Color("#35C4D7"));
    }

    private void DrawSelectedTimeGuides()
    {
        if (_snapshot is null || string.IsNullOrWhiteSpace(_selectedFlightNumber))
        {
            return;
        }

        foreach (var flight in _snapshot.Flights.Where(flight => IsSelected(flight.FlightNumber, flight.LinkedFlightNumber)))
        {
            var x = GetSlotX(flight.SlotTime);
            DrawLine(new Vector2(x, HeaderHeight), new Vector2(x, Size.Y - 16.0f), new Color(0.95f, 0.82f, 0.45f, 0.34f), 1.3f);
        }
    }

    private void DrawConnectors()
    {
        if (_snapshot is null)
        {
            return;
        }

        var hasSelection = !string.IsNullOrWhiteSpace(_selectedFlightNumber);
        foreach (var allocation in _snapshot.StandAllocations)
        {
            var standIndex = _snapshot.Stands
                .Select((stand, index) => new { stand, index })
                .FirstOrDefault(item => string.Equals(item.stand.StandId, allocation.StandId, StringComparison.OrdinalIgnoreCase))
                ?.index;
            if (!standIndex.HasValue)
            {
                continue;
            }

            var arrival = _snapshot.Flights.FirstOrDefault(flight => string.Equals(flight.FlightNumber, allocation.ArrivalFlightNumber, StringComparison.OrdinalIgnoreCase));
            var departure = _snapshot.Flights.FirstOrDefault(flight => string.Equals(flight.FlightNumber, allocation.DepartureFlightNumber, StringComparison.OrdinalIgnoreCase));
            if (!TryGetStandRowTop(standIndex.Value, out _))
            {
                continue;
            }

            var standRect = GetStandBlockRect(standIndex.Value, allocation);
            var highlight = IsSelected(allocation.ArrivalFlightNumber, allocation.DepartureFlightNumber);
            var alpha = highlight ? 0.94f : hasSelection ? 0.10f : 0.25f;
            var width = highlight ? 2.8f : 1.2f;
            var color = highlight ? new Color(0.48f, 0.87f, 0.95f, alpha) : new Color(0.72f, 0.80f, 0.92f, alpha);

            if (arrival is not null)
            {
                var marker = GetRunwayBlockRect(arrival);
                DrawRightAngleConnector(
                    new Vector2(marker.Position.X, marker.End.Y),
                    standRect.Position,
                    color,
                    width);
            }

            if (departure is not null)
            {
                var marker = GetRunwayBlockRect(departure);
                DrawRightAngleConnector(
                    new Vector2(standRect.End.X, standRect.Position.Y),
                    new Vector2(marker.End.X, marker.End.Y),
                    color,
                    width);
            }
        }
    }

    private void DrawRightAngleConnector(Vector2 start, Vector2 end, Color color, float width)
    {
        var bendY = start.Y < end.Y
            ? Math.Min(end.Y - 4.0f, start.Y + Math.Max(8.0f, (end.Y - start.Y) * 0.58f))
            : Math.Max(end.Y + 4.0f, start.Y - Math.Max(8.0f, (start.Y - end.Y) * 0.58f));
        DrawLine(start, new Vector2(start.X, bendY), color, width);
        DrawLine(new Vector2(start.X, bendY), new Vector2(end.X, bendY), color, width);
        DrawLine(new Vector2(end.X, bendY), end, color, width);
    }

    private void DrawChainLayer()
    {
        if (_snapshot is null)
        {
            return;
        }

        for (var index = 0; index < _snapshot.Stands.Count; index++)
        {
            var stand = _snapshot.Stands[index];
            if (!TryGetStandRowTop(index, out _))
            {
                continue;
            }

            foreach (var allocation in _snapshot.StandAllocations.Where(allocation => string.Equals(allocation.StandId, stand.StandId, StringComparison.OrdinalIgnoreCase)))
            {
                var next = FindNextRotationFlight(allocation);
                if (next is null)
                {
                    continue;
                }

                var selected = IsSelected(allocation.ArrivalFlightNumber, allocation.DepartureFlightNumber) ||
                               IsSelected(next.FlightNumber, next.LinkedFlightNumber);
                if (!_showAllChains && !selected)
                {
                    continue;
                }

                DrawNextRotationTag(GetStandBlockRect(index, allocation), next.FlightNumber, selected);
            }
        }
    }

    private BoardFlightSnapshot? FindNextRotationFlight(BoardStandAllocationSnapshot allocation)
    {
        var departure = _snapshot?.Flights.FirstOrDefault(flight => string.Equals(flight.FlightNumber, allocation.DepartureFlightNumber, StringComparison.OrdinalIgnoreCase));
        if (_snapshot is null || departure is null)
        {
            return null;
        }

        return _snapshot.Flights
            .Where(flight =>
                string.Equals(flight.AircraftId, allocation.AircraftId, StringComparison.OrdinalIgnoreCase) &&
                flight.SlotTime > departure.SlotTime &&
                !string.Equals(flight.FlightNumber, allocation.ArrivalFlightNumber, StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(flight.FlightNumber, allocation.DepartureFlightNumber, StringComparison.OrdinalIgnoreCase))
            .OrderBy(flight => flight.SlotTime)
            .FirstOrDefault();
    }

    private void DrawNextRotationTag(Rect2 standRect, string nextFlightNumber, bool selected)
    {
        var text = $"▶ 다음 {nextFlightNumber}";
        var fontSize = 9;
        var rect = GetNextRotationTagRect(standRect, nextFlightNumber);
        DrawRect(rect, selected ? new Color("#193C49") : new Color(0.08f, 0.12f, 0.18f, 0.80f));
        DrawRect(rect, selected ? new Color("#35C4D7") : new Color("#46688F"), false, selected ? 1.5f : 1.0f);
        DrawString(ThemeDB.FallbackFont, new Vector2(rect.Position.X + 4.0f, GetTextBaselineY(rect, fontSize)), text, HorizontalAlignment.Left, rect.Size.X - 8.0f, fontSize, selected ? new Color("#DFF9FF") : new Color("#9FB2CE"));
        _blockHits.Add(new BlockHit(nextFlightNumber, rect, false, DragKind.Slot, $"다음 로테이션: {nextFlightNumber}"));
    }

    private Rect2 GetNextRotationTagRect(Rect2 standRect, string nextFlightNumber)
    {
        var text = $"▶ 다음 {nextFlightNumber}";
        var textSize = ThemeDB.FallbackFont.GetStringSize(text, HorizontalAlignment.Left, -1, 9);
        return new Rect2(standRect.End.X + 5.0f, standRect.GetCenter().Y - 8.0f, textSize.X + 8.0f, 16.0f);
    }

    private void DrawDashedLine(Vector2 start, Vector2 end, Color color, float width)
    {
        var delta = end - start;
        var length = delta.Length();
        if (length <= 0.01f)
        {
            return;
        }

        var direction = delta / length;
        const float dash = 8.0f;
        const float gap = 6.0f;
        for (var offset = 0.0f; offset < length; offset += dash + gap)
        {
            var segmentStart = start + direction * offset;
            var segmentEnd = start + direction * Math.Min(offset + dash, length);
            DrawLine(segmentStart, segmentEnd, color, width);
        }
    }

    private void DrawRunwayBlocks()
    {
        if (_snapshot is null)
        {
            return;
        }

        foreach (var flight in _snapshot.Flights.OrderBy(flight => flight.OperationType))
        {
            var rect = GetRunwayBlockRect(flight);
            var plannedRect = GetRunwayPlannedBlockRect(flight);
            var hitRect = GetRunwayBlockHitRect(flight);
            _blockHits.Add(new BlockHit(flight.FlightNumber, hitRect, flight.IsLocked, DragKind.Slot, BuildFlightTooltip(flight)));
            DrawDelayGhostMarker(flight, plannedRect, rect);

            DrawRect(rect, GetFlightColor(flight.VisualStatus));
            DrawAirlineTag(rect, flight.FlightNumber, flight.RotationId);
            if (flight.VisualStatus == BoardFlightVisualStatus.Waiting)
            {
                DrawWaitingPattern(rect);
            }

            DrawRect(rect, flight.OperationType == RunwayOperationType.Departure ? new Color("#F7D693") : new Color("#7DC8F5"), false, IsSelected(flight.FlightNumber, flight.LinkedFlightNumber) ? 2.0f : 1.2f);
            DrawRect(rect, IsSelected(flight.FlightNumber, flight.LinkedFlightNumber) ? new Color("#D6E4F8") : new Color(0, 0, 0, 0), false, IsSelected(flight.FlightNumber, flight.LinkedFlightNumber) ? 2.0f : 0.0f);

            var presentation = GetBlockPresentation(rect.Size.X);
            var badgeText = presentation != BlockPresentation.ColorBarOnly && flight.DelayMinutes > 0 ? $"+{flight.DelayMinutes}m" : null;
            var badgeRect = badgeText is null ? (Rect2?)null : BuildBadgeRect(rect, badgeText);

            var labelWidth = rect.Size.X - 12.0f;
            if (badgeRect.HasValue)
            {
                labelWidth = Math.Max(0.0f, badgeRect.Value.Position.X - rect.Position.X - 10.0f);
            }

            if (presentation != BlockPresentation.ColorBarOnly)
            {
                var icon = flight.OperationType == RunwayOperationType.Arrival ? "▼" : "▲";
                var label = presentation switch
                {
                    BlockPresentation.FullLabel => $"{icon}{flight.FlightNumber}",
                    BlockPresentation.AbbreviatedLabel => $"{icon}{AbbreviateFlightNumber(flight.FlightNumber)}",
                    _ => icon,
                };
                DrawString(ThemeDB.FallbackFont, new Vector2(rect.Position.X + 6.0f, GetTextBaselineY(rect, 11)), label, HorizontalAlignment.Left, labelWidth, 11, GetFlightTextColor(flight.VisualStatus));
            }

            if (flight.OperationType == RunwayOperationType.Arrival &&
                !string.IsNullOrWhiteSpace(flight.InboundStatusText) &&
                presentation != BlockPresentation.ColorBarOnly)
            {
                DrawInboundStatusBadge(rect, flight);
            }

            if (presentation == BlockPresentation.FullLabel &&
                string.Equals(flight.WaitingReason, "BusQueue", StringComparison.OrdinalIgnoreCase))
            {
                DrawString(ThemeDB.FallbackFont, new Vector2(rect.Position.X + 6.0f, rect.End.Y + 10.0f), "⏸ 버스 대기", HorizontalAlignment.Left, rect.Size.X - 12.0f, 9, new Color("#F7D693"));
            }

            if (badgeRect.HasValue && presentation != BlockPresentation.IconOnly)
            {
                DrawRect(badgeRect.Value, new Color(0.0f, 0.0f, 0.0f, 0.28f));
                DrawString(ThemeDB.FallbackFont, new Vector2(badgeRect.Value.Position.X + 3.0f, GetTextBaselineY(badgeRect.Value, 10)), badgeText!, HorizontalAlignment.Left, badgeRect.Value.Size.X, 10, GetFlightTextColor(flight.VisualStatus));
            }
        }
    }

    private void DrawDelayGhostMarker(BoardFlightSnapshot flight, Rect2 plannedRect, Rect2 actualRect)
    {
        if (flight.DelayMinutes <= 0)
        {
            return;
        }

        var stroke = flight.OperationType == RunwayOperationType.Departure
            ? new Color(0.97f, 0.84f, 0.58f, 0.42f)
            : new Color(0.49f, 0.78f, 0.96f, 0.42f);
        var line = new Color(stroke.R, stroke.G, stroke.B, 0.30f);
        DrawRect(plannedRect, stroke, filled: false, width: 1.4f);
        DrawLine(
            new Vector2(plannedRect.GetCenter().X, plannedRect.GetCenter().Y),
            new Vector2(actualRect.GetCenter().X, actualRect.GetCenter().Y),
            line,
            1.2f);

        var badgeText = $"+{flight.DelayMinutes}m";
        var badgeSize = ThemeDB.FallbackFont.GetStringSize(badgeText, HorizontalAlignment.Left, -1, 9);
        var badgeX = Math.Min(plannedRect.GetCenter().X, actualRect.GetCenter().X) + Math.Abs(actualRect.GetCenter().X - plannedRect.GetCenter().X) * 0.5f;
        var badgeRect = new Rect2(badgeX - ((badgeSize.X + 8.0f) * 0.5f), plannedRect.Position.Y - 17.0f, badgeSize.X + 8.0f, 14.0f);
        DrawRect(badgeRect, new Color(0.04f, 0.06f, 0.10f, 0.72f));
        DrawRect(badgeRect, stroke, filled: false, width: 1.0f);
        DrawString(ThemeDB.FallbackFont, new Vector2(badgeRect.Position.X + 4.0f, GetTextBaselineY(badgeRect, 9)), badgeText, HorizontalAlignment.Left, badgeRect.Size.X - 8.0f, 9, stroke);
    }

    private void DrawStandBlocks()
    {
        if (_snapshot is null)
        {
            return;
        }

        for (var index = 0; index < _snapshot.Stands.Count; index++)
        {
            var stand = _snapshot.Stands[index];
            if (!TryGetStandRowTop(index, out _))
            {
                continue;
            }

            var allocations = _snapshot.StandAllocations
                .Where(allocation => string.Equals(allocation.StandId, stand.StandId, StringComparison.OrdinalIgnoreCase))
                .OrderBy(allocation => allocation.OccupiedFromTime)
                .ToArray();
            if (allocations.Length == 0)
            {
                continue;
            }

            foreach (var allocation in allocations)
            {
                var rect = GetStandBlockRect(index, allocation);
                var hitRect = GetStandBlockHitRect(index, allocation);
                var visualStatus = allocation.IsLocked
                    ? allocation.PenaltyMinutes > 0 ? BoardFlightVisualStatus.Delay : BoardFlightVisualStatus.Active
                    : BoardFlightVisualStatus.OnTime;
                DrawRect(rect, GetFlightColor(visualStatus));
                DrawAirlineTag(rect, allocation.DepartureFlightNumber, allocation.RotationId);
                if (allocation.HasOverlapForecast)
                {
                    DrawOverlapStripe(rect);
                }

                DrawRect(rect, IsSelected(allocation.ArrivalFlightNumber, allocation.DepartureFlightNumber) ? new Color("#D6E4F8") : new Color(0, 0, 0, 0), false, IsSelected(allocation.ArrivalFlightNumber, allocation.DepartureFlightNumber) ? 2.0f : 0.0f);
                DrawRect(rect, allocation.IsLocked ? new Color("#35C4D7") : new Color("#9FB2CE"), false, allocation.IsLocked ? 1.4f : 1.0f);

                var presentation = GetBlockPresentation(rect.Size.X);
                if (allocation.IsLocked)
                {
                    var progressWidth = Math.Max(6.0f, rect.Size.X * allocation.OccupancyProgress);
                    DrawRect(new Rect2(rect.Position.X + 3.0f, rect.End.Y - 6.0f, progressWidth - 6.0f, 3.0f), new Color("#35C4D7"));
                }

                if (presentation != BlockPresentation.ColorBarOnly)
                {
                    var label = presentation switch
                    {
                        BlockPresentation.FullLabel => $"{allocation.ArrivalFlightNumber}→{allocation.DepartureFlightNumber} ▶",
                        BlockPresentation.AbbreviatedLabel => $"{allocation.ArrivalFlightNumber} ▶",
                        _ => "▶",
                    };
                    DrawString(ThemeDB.FallbackFont, new Vector2(rect.Position.X + 6.0f, GetTextBaselineY(rect, 10)), label, HorizontalAlignment.Left, rect.Size.X - 12.0f, 10, GetFlightTextColor(visualStatus));
                }

                if (allocation.IsLocked)
                {
                    DrawString(ThemeDB.FallbackFont, new Vector2(rect.Position.X + 6.0f, rect.Position.Y + 12.0f), "🔒", HorizontalAlignment.Left, 16.0f, 10, new Color("#DCE6F5"));
                }

                if (allocation.PenaltyMinutes > 0 && presentation != BlockPresentation.ColorBarOnly)
                {
                    var badgeText = $"+{allocation.PenaltyMinutes}m";
                    var badgeRect = BuildBadgeRect(rect, badgeText);
                    DrawRect(badgeRect, new Color("#4A3616"));
                    DrawString(ThemeDB.FallbackFont, new Vector2(badgeRect.Position.X + 3.0f, GetTextBaselineY(badgeRect, 10)), badgeText, HorizontalAlignment.Left, badgeRect.Size.X, 10, new Color("#F7D693"));
                    DrawRect(rect, new Color("#E5A93D"), false, 2.0f);
                }

                if (allocation.HasBusQueue && presentation == BlockPresentation.FullLabel)
                {
                    DrawString(ThemeDB.FallbackFont, new Vector2(rect.Position.X + 4.0f, rect.Position.Y - 6.0f), "⏸ 버스 대기", HorizontalAlignment.Left, rect.Size.X - 8.0f, 9, new Color("#F7D693"));
                }

                if (allocation.HasOverlapForecast && presentation == BlockPresentation.FullLabel)
                {
                    DrawString(ThemeDB.FallbackFont, new Vector2(rect.Position.X + 4.0f, rect.Position.Y + 23.0f), "겹침 경고", HorizontalAlignment.Left, rect.Size.X - 8.0f, 9, new Color("#F09090"));
                }

                _blockHits.Add(new BlockHit(allocation.DepartureFlightNumber, hitRect, allocation.IsLocked, DragKind.Stand, BuildStandTooltip(allocation, visualStatus)));
            }
        }
    }

    private void DrawPreviewDeltas()
    {
        if (!_dragSlotTime.HasValue || !_slotPreviews.TryGetValue(_dragSlotTime.Value, out var preview))
        {
            return;
        }

        DrawCascadeSummaryBadge(preview);

        foreach (var affected in preview.AffectedFlights.Where(flight => flight.DelayDeltaMinutes != 0))
        {
            var flight = _snapshot?.Flights.FirstOrDefault(item => string.Equals(item.FlightNumber, affected.FlightNumber, StringComparison.OrdinalIgnoreCase));
            if (flight is null)
            {
                continue;
            }

            var rect = GetRunwayBlockRect(flight);
            var text = $"{(affected.DelayDeltaMinutes > 0 ? "+" : string.Empty)}{affected.DelayDeltaMinutes}m";
            DrawString(ThemeDB.FallbackFont, new Vector2(rect.Position.X, rect.Position.Y - 6.0f), text, HorizontalAlignment.Left, rect.Size.X, 10, affected.IsCurfewThreat ? new Color("#F09090") : new Color("#E5A93D"));
        }
    }

    private void DrawCascadeSummaryBadge(BoardSlotPreview preview)
    {
        if (!_dragSlotTime.HasValue)
        {
            return;
        }

        DrawFuelPreviewBadge(preview);

        var downstream = preview.AffectedFlights
            .Where(flight =>
                flight.CascadeDepth > 0 &&
                flight.DelayDeltaMinutes != 0 &&
                !string.Equals(flight.FlightNumber, _dragFlightNumber, StringComparison.OrdinalIgnoreCase))
            .ToArray();
        if (downstream.Length == 0)
        {
            return;
        }

        var totalDelay = downstream.Where(flight => flight.DelayDeltaMinutes > 0).Sum(flight => flight.DelayDeltaMinutes);
        var hasCurfewThreat = downstream.Any(flight => flight.IsCurfewThreat);
        var text = $"후속 {downstream.Length}편 · 총 +{totalDelay}m";
        var fontSize = 12;
        var textSize = ThemeDB.FallbackFont.GetStringSize(text, HorizontalAlignment.Left, -1, fontSize);
        var x = GetSlotX(_dragSlotTime.Value) + 14.0f;
        var rect = new Rect2(x, HeaderHeight + RunwayRowsHeight + 8.0f, textSize.X + 16.0f, 22.0f);
        DrawRect(rect, hasCurfewThreat ? new Color("#4A1F1F") : new Color("#24314A"));
        DrawRect(rect, hasCurfewThreat ? new Color("#F09090") : new Color("#E5A93D"), false, 1.5f);
        DrawString(ThemeDB.FallbackFont, new Vector2(rect.Position.X + 8.0f, rect.Position.Y + 15.0f), text, HorizontalAlignment.Left, rect.Size.X - 12.0f, fontSize, hasCurfewThreat ? new Color("#F09090") : new Color("#F7D693"));
    }

    private void DrawFuelPreviewBadge(BoardSlotPreview preview)
    {
        var fuelFlight = preview.AffectedFlights
            .Where(flight => flight.HoldingBudgetMinutes > 0)
            .OrderBy(flight => flight.HoldingRemainingMinutes)
            .FirstOrDefault();
        if (fuelFlight is null || !_dragSlotTime.HasValue)
        {
            return;
        }

        var text = $"공중 대기 +{fuelFlight.HoldingDelayMinutes}m / 여유 {fuelFlight.HoldingRemainingMinutes}m";
        var fontSize = 11;
        var textSize = ThemeDB.FallbackFont.GetStringSize(text, HorizontalAlignment.Left, -1, fontSize);
        var x = GetSlotX(_dragSlotTime.Value) + 14.0f;
        var rect = new Rect2(x, HeaderHeight + RunwayRowsHeight + 34.0f, textSize.X + 16.0f, 21.0f);
        var isExceeded = fuelFlight.IsFuelExceeded;
        var isLow = fuelFlight.IsFuelLow;
        var fill = isExceeded ? new Color("#4A1F1F") : isLow ? new Color("#4A3616") : new Color("#173529");
        var stroke = isExceeded ? new Color("#F09090") : isLow ? new Color("#E5A93D") : new Color("#6FE1A1");
        DrawRect(rect, fill);
        DrawRect(rect, stroke, false, 1.5f);
        DrawString(ThemeDB.FallbackFont, new Vector2(rect.Position.X + 8.0f, rect.Position.Y + 14.0f), text, HorizontalAlignment.Left, rect.Size.X - 12.0f, fontSize, stroke);
    }

    private void DrawOverlapStripe(Rect2 rect)
    {
        var color = new Color(0.94f, 0.20f, 0.20f, 0.62f);
        for (var x = rect.Position.X - rect.Size.Y; x < rect.End.X; x += 10.0f)
        {
            DrawLine(new Vector2(x, rect.End.Y), new Vector2(x + rect.Size.Y, rect.Position.Y), color, 2.0f);
        }

        DrawRect(rect, new Color("#E05252"), false, 2.0f);
    }

    private Rect2 GetRunwayBlockRect(BoardFlightSnapshot flight)
    {
        return GetRunwayMarkerRect(flight, GetActualRunwayMarkerTime(flight));
    }

    private Rect2 GetRunwayPlannedBlockRect(BoardFlightSnapshot flight)
    {
        return GetRunwayMarkerRect(flight, flight.SlotTime);
    }

    private Rect2 GetRunwayMarkerRect(BoardFlightSnapshot flight, TimeSpan markerTime)
    {
        var width = Math.Max(10.0f, SlotMinutes * GetMinuteWidth());
        var x = GetSlotX(markerTime) - (width * 0.5f);
        var markerHeight = Math.Max(28.0f, RunwayRowHeight * 0.60f);
        var rowTop = GetRunwayRowTop(flight.RunwayId);
        var centerY = flight.OperationType == RunwayOperationType.Arrival
            ? rowTop + (RunwayRowHeight * 0.32f)
            : rowTop + (RunwayRowHeight * 0.68f);
        return new Rect2(x, centerY - (markerHeight * 0.5f), width, markerHeight);
    }

    private static TimeSpan GetActualRunwayMarkerTime(BoardFlightSnapshot flight)
    {
        return flight.DelayMinutes <= 0
            ? flight.SlotTime
            : flight.SlotTime + TimeSpan.FromMinutes(flight.DelayMinutes);
    }

    private Rect2 GetRunwayBlockHitRect(BoardFlightSnapshot flight)
    {
        var rect = GetRunwayPlannedBlockRect(flight);
        var hitHeight = Math.Max(MinimumHitHeight, rect.Size.Y);
        return new Rect2(rect.Position.X - 2.0f, rect.GetCenter().Y - (hitHeight * 0.5f), rect.Size.X + 4.0f, hitHeight);
    }

    private Rect2 GetStandBlockRect(int standIndex, BoardStandAllocationSnapshot stand)
    {
        var startTime = stand.OccupiedFromTime;
        var endTime = stand.OccupiedUntilTime;
        var x = GetSlotX(startTime);
        var width = Math.Max(1.0f, (float)(endTime - startTime).TotalMinutes * GetMinuteWidth());
        var lane = GetStandLane(stand);
        if (lane.laneCount <= 1)
        {
            var y = GetStandRowTop(standIndex) + (StandRowHeight - BlockHeight) * 0.5f;
            return new Rect2(x, y, width, BlockHeight);
        }

        var rowTop = GetStandRowTop(standIndex);
        var laneHeight = Math.Max(15.0f, (StandRowHeight - 8.0f) / 2.0f);
        var y2 = rowTop + 4.0f + (lane.laneIndex * laneHeight);
        return new Rect2(x, y2, width, Math.Max(14.0f, laneHeight - 3.0f));
    }

    private Rect2 GetStandBlockHitRect(int standIndex, BoardStandAllocationSnapshot stand)
    {
        var rect = GetStandBlockRect(standIndex, stand);
        var hitHeight = Math.Max(MinimumHitHeight, rect.Size.Y);
        return new Rect2(rect.Position.X, rect.GetCenter().Y - (hitHeight * 0.5f), rect.Size.X, hitHeight);
    }

    private (int laneIndex, int laneCount) GetStandLane(BoardStandAllocationSnapshot allocation)
    {
        if (_snapshot is null)
        {
            return (0, 1);
        }

        var allocations = _snapshot.StandAllocations
            .Where(item => string.Equals(item.StandId, allocation.StandId, StringComparison.OrdinalIgnoreCase))
            .OrderBy(item => item.OccupiedFromTime)
            .ThenBy(item => item.DepartureFlightNumber, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        var hasOverlap = allocations.Any(item =>
            !ReferenceEquals(item, allocation) &&
            item.OccupiedFromTime < allocation.OccupiedUntilTime &&
            allocation.OccupiedFromTime < item.OccupiedUntilTime);
        if (!hasOverlap)
        {
            return (0, 1);
        }

        var laneEnds = new[] { TimeSpan.MinValue, TimeSpan.MinValue };
        foreach (var item in allocations)
        {
            var laneIndex = item.OccupiedFromTime >= laneEnds[0]
                ? 0
                : item.OccupiedFromTime >= laneEnds[1]
                    ? 1
                    : laneEnds[0] <= laneEnds[1] ? 0 : 1;
            laneEnds[laneIndex] = item.OccupiedUntilTime;
            if (ReferenceEquals(item, allocation) || string.Equals(item.DepartureFlightNumber, allocation.DepartureFlightNumber, StringComparison.OrdinalIgnoreCase))
            {
                return (laneIndex, 2);
            }
        }

        return (0, 2);
    }

    private static Rect2 BuildBadgeRect(Rect2 blockRect, string badgeText)
    {
        var badgeSize = ThemeDB.FallbackFont.GetStringSize(badgeText, HorizontalAlignment.Left, -1, 10);
        return new Rect2(blockRect.End.X - badgeSize.X - 10.0f, blockRect.GetCenter().Y - 6.0f, badgeSize.X + 6.0f, 12.0f);
    }

    private void DrawAirlineTag(Rect2 blockRect, string flightNumber, string rotationId)
    {
        var isContract = IsContractRotation(rotationId);
        if (!_showAirlineTagLayer && !isContract)
        {
            return;
        }

        var tagRect = new Rect2(blockRect.Position.X, blockRect.Position.Y, 4.0f, blockRect.Size.Y);
        DrawRect(tagRect, new Color(AirlineTagPalette.ResolveHex(flightNumber)));
        if (isContract)
        {
            DrawRect(tagRect.Grow(1.0f), new Color("#F3D27A"), filled: false, width: 1.0f);
        }
    }

    private bool IsContractRotation(string rotationId)
    {
        return _contractRotationIds.Contains(rotationId);
    }

    private void DrawInboundStatusBadge(Rect2 markerRect, BoardFlightSnapshot flight)
    {
        var text = flight.InboundStatusText!;
        var fontSize = 9;
        var textSize = ThemeDB.FallbackFont.GetStringSize(text, HorizontalAlignment.Left, -1, fontSize);
        var rect = new Rect2(markerRect.Position.X, markerRect.End.Y + 3.0f, textSize.X + 8.0f, 14.0f);
        var fill = flight.InboundStatus switch
        {
            InboundFlightStatus.EnRoute => new Color("#123A4A"),
            InboundFlightStatus.Scheduled => new Color("#1A2233"),
            InboundFlightStatus.Cancelled => new Color("#3C171B"),
            _ when flight.DelayMinutes > 0 => new Color("#4A3616"),
            _ => new Color("#1A2233"),
        };
        var border = flight.InboundStatus switch
        {
            InboundFlightStatus.EnRoute => new Color("#35C4D7"),
            InboundFlightStatus.Cancelled => new Color("#E05252"),
            _ when flight.DelayMinutes > 0 => new Color("#E5A93D"),
            _ => new Color("#46688F"),
        };
        DrawRect(rect, fill);
        DrawRect(rect, border, false, 1.0f);
        DrawString(ThemeDB.FallbackFont, new Vector2(rect.Position.X + 4.0f, GetTextBaselineY(rect, fontSize)), text, HorizontalAlignment.Left, rect.Size.X - 8.0f, fontSize, border);
    }

    private Vector2 GetRunwayBlockCenter(BoardFlightSnapshot flight)
    {
        return GetRunwayBlockRect(flight).GetCenter();
    }

    private float GetSlotX(TimeSpan slotTime)
    {
        return GetContentSlotX(slotTime) - _horizontalViewportOffset;
    }

    private float GetContentSlotX(TimeSpan slotTime)
    {
        var minutes = (float)(slotTime - _snapshot!.StartTime).TotalMinutes;
        return LeftLabelWidth + minutes * GetMinuteWidth();
    }

    private TimeSpan? GetSlotAtPosition(Vector2 position)
    {
        if (_snapshot is null || position.Y < HeaderHeight || position.Y > HeaderHeight + RunwayRowsHeight)
        {
            return null;
        }

        if (position.X <= GetStickyLabelRight())
        {
            return null;
        }

        var minutes = Math.Max(0.0, (position.X + _horizontalViewportOffset - LeftLabelWidth) / GetMinuteWidth());
        var snapped = Math.Round(minutes / 5.0) * 5.0;
        var slot = _snapshot.StartTime + TimeSpan.FromMinutes(snapped);
        if (slot < _snapshot.StartTime || slot > _snapshot.EndTime)
        {
            return null;
        }

        return slot;
    }

    private string? GetStandAtPosition(Vector2 position)
    {
        if (_snapshot is null)
        {
            return null;
        }

        foreach (var (row, rowIndex) in BuildVisibleStandRows().Select((row, index) => (row, index)))
        {
            if (row.Kind != StandBoardRowKind.Stand || !row.StandIndex.HasValue)
            {
                continue;
            }

            var top = GetStandRowTopByVisibleRow(rowIndex);
            if (position.Y >= top && position.Y <= top + StandRowHeight)
            {
                return _snapshot.Stands[row.StandIndex.Value].StandId;
            }
        }

        return null;
    }

    private float GetStandRowTop(int index)
    {
        return TryGetStandRowTop(index, out var top) ? top : -1.0f;
    }

    private bool TryGetStandRowTop(int standIndex, out float top)
    {
        var rows = BuildVisibleStandRows();
        for (var rowIndex = 0; rowIndex < rows.Count; rowIndex++)
        {
            var row = rows[rowIndex];
            if (row.Kind == StandBoardRowKind.Stand && row.StandIndex == standIndex)
            {
                top = GetStandRowTopByVisibleRow(rowIndex);
                return true;
            }
        }

        top = 0.0f;
        return false;
    }

    private float GetStandRowTopByVisibleRow(int rowIndex)
    {
        return GetActiveLayout().GetStandRowTop(rowIndex);
    }

    private int GetVisibleStandRowCount()
    {
        return BuildVisibleStandRows().Count;
    }

    private IReadOnlyList<StandBoardRow> BuildVisibleStandRows()
    {
        if (_snapshot is null)
        {
            return Array.Empty<StandBoardRow>();
        }

        var standIndexById = _snapshot.Stands
            .Select((stand, index) => new { stand.StandId, index })
            .ToDictionary(item => item.StandId, item => item.index, StringComparer.OrdinalIgnoreCase);
        return StandGroupBoardPlanner.BuildRows(_snapshot.Stands.Select(stand => stand.StandId), _configuredStandGroups, _collapsedStandGroupIds)
            .Select(row => row.Kind == StandGroupBoardRowKind.Group && row.Group is not null
                ? StandBoardRow.ForGroup(row.Group)
                : StandBoardRow.ForStand(standIndexById[row.StandId!]))
            .ToArray();
    }

    private IReadOnlyList<StandGroupDefinition> GetEffectiveStandGroups()
    {
        if (_snapshot is null || _snapshot.Stands.Count == 0)
        {
            return Array.Empty<StandGroupDefinition>();
        }

        return StandGroupBoardPlanner.NormalizeGroups(_snapshot.Stands.Select(stand => stand.StandId), _configuredStandGroups);
    }

    private bool TryToggleStandGroupAt(Vector2 position)
    {
        if (_snapshot is null || position.X > GetStickyLabelRight())
        {
            return false;
        }

        var rows = BuildVisibleStandRows();
        for (var rowIndex = 0; rowIndex < rows.Count; rowIndex++)
        {
            var row = rows[rowIndex];
            if (row.Kind != StandBoardRowKind.Group || row.Group is null)
            {
                continue;
            }

            var top = GetStandRowTopByVisibleRow(rowIndex);
            if (position.Y < top || position.Y > top + StandRowHeight)
            {
                continue;
            }

            if (!_collapsedStandGroupIds.Add(row.Group.GroupId))
            {
                _collapsedStandGroupIds.Remove(row.Group.GroupId);
            }

            RefreshMinimumSize();
            QueueRedraw();
            return true;
        }

        return false;
    }

    private StandGroupSummary BuildStandGroupSummary(StandGroupDefinition group)
    {
        if (_snapshot is null || group.StandIds.Count == 0)
        {
            return new StandGroupSummary(0, 0, 0);
        }

        var groupStandIds = group.StandIds.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var occupiedStandIds = _snapshot.StandAllocations
            .Where(allocation => groupStandIds.Contains(allocation.StandId))
            .Select(allocation => allocation.StandId)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Count();
        var warningCount = _snapshot.StandAllocations.Count(allocation =>
            groupStandIds.Contains(allocation.StandId) &&
            (allocation.HasOverlapForecast || allocation.PenaltyMinutes > 0));

        return new StandGroupSummary(group.StandIds.Count, occupiedStandIds, warningCount);
    }

    private IReadOnlyList<string> GetRunwayIds()
    {
        if (_snapshot is null)
        {
            return Array.Empty<string>();
        }

        return _snapshot.RunwayIds.Count == 0 ? new[] { _snapshot.RunwayId } : _snapshot.RunwayIds;
    }

    private string GetDragRunwayId()
    {
        if (_snapshot is null || string.IsNullOrWhiteSpace(_dragFlightNumber))
        {
            return _snapshot?.RunwayId ?? string.Empty;
        }

        return _snapshot.Flights.FirstOrDefault(flight => string.Equals(flight.FlightNumber, _dragFlightNumber, StringComparison.OrdinalIgnoreCase))?.RunwayId
            ?? _snapshot.RunwayId;
    }

    private int GetRunwayIndex(string? runwayId)
    {
        var runways = GetRunwayIds();
        if (runways.Count == 0)
        {
            return 0;
        }

        var safeRunwayId = string.IsNullOrWhiteSpace(runwayId) ? runways[0] : runwayId;
        for (var index = 0; index < runways.Count; index++)
        {
            if (string.Equals(runways[index], safeRunwayId, StringComparison.OrdinalIgnoreCase))
            {
                return index;
            }
        }

        return 0;
    }

    private float GetRunwayRowTop(string? runwayId)
    {
        return HeaderHeight + (GetRunwayIndex(runwayId) * RunwayRowHeight);
    }

    private BlockHit? FindBlock(Vector2 position)
    {
        if (_snapshot is null || position.X <= GetStickyLabelRight())
        {
            return null;
        }

        var drawnHit = _blockHits.LastOrDefault(block => block.Rect.HasPoint(position));
        return drawnHit ?? EnumerateCurrentBlockHits().LastOrDefault(block => block.Rect.HasPoint(position));
    }

    private IEnumerable<BlockHit> EnumerateCurrentBlockHits()
    {
        if (_snapshot is null)
        {
            yield break;
        }

        var top = HeaderHeight + RunwayRowsHeight;
        var trayX = 8.0f;
        var waitIndex = 0;
        foreach (var waitingFlight in _snapshot.WaitingFlights.Take(2))
        {
            var rect = new Rect2(trayX, top + 8.0f + (waitIndex * 24.0f), LeftLabelWidth - 16.0f, 22.0f);
            yield return new BlockHit(waitingFlight.ArrivalFlightNumber, rect, false, DragKind.WaitingTray, BuildWaitingTooltip(waitingFlight));
            waitIndex++;
        }

        foreach (var flight in _snapshot.Flights.OrderBy(flight => flight.OperationType))
        {
            yield return new BlockHit(flight.FlightNumber, GetRunwayBlockHitRect(flight), flight.IsLocked, DragKind.Slot, BuildFlightTooltip(flight));
        }

        for (var index = 0; index < _snapshot.Stands.Count; index++)
        {
            var stand = _snapshot.Stands[index];
            if (!TryGetStandRowTop(index, out _))
            {
                continue;
            }

            var allocations = _snapshot.StandAllocations
                .Where(allocation => string.Equals(allocation.StandId, stand.StandId, StringComparison.OrdinalIgnoreCase))
                .OrderBy(allocation => allocation.OccupiedFromTime);
            foreach (var allocation in allocations)
            {
                var visualStatus = allocation.IsLocked
                    ? allocation.PenaltyMinutes > 0 ? BoardFlightVisualStatus.Delay : BoardFlightVisualStatus.Active
                    : BoardFlightVisualStatus.OnTime;
                yield return new BlockHit(
                    allocation.DepartureFlightNumber,
                    GetStandBlockHitRect(index, allocation),
                    allocation.IsLocked,
                    DragKind.Stand,
                    BuildStandTooltip(allocation, visualStatus));

                var next = FindNextRotationFlight(allocation);
                var selected = next is not null &&
                               (IsSelected(allocation.ArrivalFlightNumber, allocation.DepartureFlightNumber) ||
                                IsSelected(next.FlightNumber, next.LinkedFlightNumber));
                if (next is not null && (_showAllChains || selected))
                {
                    yield return new BlockHit(
                        next.FlightNumber,
                        GetNextRotationTagRect(GetStandBlockRect(index, allocation), next.FlightNumber),
                        false,
                        DragKind.Slot,
                        $"다음 로테이션: {next.FlightNumber}");
                }
            }
        }
    }

    private void UpdateBlockTooltip(Vector2 position)
    {
        TooltipText = FindBlock(position)?.Tooltip ?? string.Empty;
    }

    private static BlockPresentation GetBlockPresentation(float width)
    {
        if (width >= FullLabelBlockWidth)
        {
            return BlockPresentation.FullLabel;
        }

        if (width >= AbbreviatedLabelBlockWidth)
        {
            return BlockPresentation.AbbreviatedLabel;
        }

        return width >= IconOnlyBlockWidth
            ? BlockPresentation.IconOnly
            : BlockPresentation.ColorBarOnly;
    }

    private static string AbbreviateFlightNumber(string flightNumber)
    {
        return flightNumber.Length <= 4 ? flightNumber : flightNumber[..4];
    }

    private static string FormatPosition(Vector2 position)
    {
        return $"x={position.X:F0},y={position.Y:F0}";
    }

    private string FormatRowLayout()
    {
        var layout = GetActiveLayout();
        return $"sizeY={Size.Y:F1},rowH={layout.StandRowHeight:F1},runwayH={layout.RunwayRowHeight:F1},runways={layout.RunwayCount},trayH={layout.WaitingTrayHeight:F1}";
    }

    private string FormatStandRows()
    {
        if (_snapshot is null)
        {
            return "rowTop=[]";
        }

        var rows = Enumerable
            .Range(0, _snapshot.Stands.Count)
            .Select(index => TryGetStandRowTop(index, out var top)
                ? $"{_snapshot.Stands[index].StandId}:{top:F1}"
                : $"{_snapshot.Stands[index].StandId}:hidden");
        return $"rowTop=[{string.Join(",", rows)}]";
    }

    private static float GetTextBaselineY(Rect2 rect, int fontSize)
    {
        return rect.Position.Y + ((rect.Size.Y + fontSize) * 0.5f);
    }

    private static string BuildFlightTooltip(BoardFlightSnapshot flight)
    {
        return $"{flight.FlightNumber} · {flight.StatusText} · {FormatRunwayTiming(flight)}";
    }

    private static string FormatRunwayTiming(BoardFlightSnapshot flight)
    {
        var actualTime = GetActualRunwayMarkerTime(flight);
        var action = flight.OperationType == RunwayOperationType.Arrival ? "예상 도착" : "예상 이륙";
        var delayText = flight.DelayMinutes > 0 ? $" (+{flight.DelayMinutes}분)" : string.Empty;
        return $"슬롯 {flight.SlotTime:hh\\:mm} · {action} {actualTime:hh\\:mm}{delayText}";
    }

    private static bool IsWheelEvent(InputEventMouseButton mouseButton)
    {
        return mouseButton.ButtonIndex is MouseButton.WheelUp or MouseButton.WheelDown or MouseButton.WheelLeft or MouseButton.WheelRight;
    }

    private static string BuildStandTooltip(BoardStandAllocationSnapshot allocation, BoardFlightVisualStatus visualStatus)
    {
        var delta = FormatDelayDelta(allocation.PenaltyMinutes);
        return $"{allocation.ArrivalFlightNumber}→{allocation.DepartureFlightNumber} · {visualStatus} · {delta}";
    }

    private static string BuildWaitingTooltip(BoardWaitingFlightSnapshot waitingFlight)
    {
        return $"{waitingFlight.ArrivalFlightNumber} · {waitingFlight.WaitingReason} {FormatElapsed(waitingFlight.OnboardWaitMinutes)} · 기내 대기";
    }

    private static string FormatElapsed(int minutes)
    {
        var safeMinutes = Math.Max(0, minutes);
        return $"{safeMinutes / 60}:{safeMinutes % 60:00}";
    }

    private static string FormatDelayDelta(int delayMinutes)
    {
        return delayMinutes > 0 ? $"+{delayMinutes}m" : "+0m";
    }

    private bool IsSelected(string? primaryFlightNumber, string? secondaryFlightNumber)
    {
        return !string.IsNullOrWhiteSpace(_selectedFlightNumber) &&
               (string.Equals(_selectedFlightNumber, primaryFlightNumber, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(_selectedFlightNumber, secondaryFlightNumber, StringComparison.OrdinalIgnoreCase));
    }

    private void DrawWaitingPattern(Rect2 rect)
    {
        for (var x = rect.Position.X; x < rect.End.X; x += 8.0f)
        {
            var start = new Vector2(x, rect.Position.Y);
            var end = new Vector2(Math.Min(x + 8.0f, rect.End.X), rect.End.Y);
            DrawLine(start, end, new Color(0.92f, 0.74f, 0.24f, 0.30f), 1.0f);
        }
    }

    private void DrawCenteredText(Rect2 rect, string text)
    {
        var font = ThemeDB.FallbackFont;
        var fontSize = 14;
        var textSize = font.GetStringSize(text, HorizontalAlignment.Left, -1, fontSize);
        var position = rect.Position + (rect.Size - textSize) * 0.5f + new Vector2(0.0f, textSize.Y);
        DrawString(font, position, text, HorizontalAlignment.Left, -1, fontSize, new Color("#C9D4E5"));
    }

    private static Color GetFlightColor(BoardFlightVisualStatus visualStatus)
    {
        return visualStatus switch
        {
            BoardFlightVisualStatus.OnTime => new Color("#2A3A54"),
            BoardFlightVisualStatus.Active => new Color("#10424B"),
            BoardFlightVisualStatus.Delay => new Color("#4A3616"),
            BoardFlightVisualStatus.Danger => new Color("#4A1F1F"),
            BoardFlightVisualStatus.Waiting => new Color("#3A2E14"),
            BoardFlightVisualStatus.Done => new Color("#1A2233"),
            BoardFlightVisualStatus.Cancelled => new Color("#1A2233"),
            _ => new Color("#2A3A54"),
        };
    }

    private static Color GetFlightTextColor(BoardFlightVisualStatus visualStatus)
    {
        return visualStatus switch
        {
            BoardFlightVisualStatus.OnTime => new Color("#9FB2CE"),
            BoardFlightVisualStatus.Active => new Color("#35C4D7"),
            BoardFlightVisualStatus.Delay => new Color("#E5A93D"),
            BoardFlightVisualStatus.Danger => new Color("#F09090"),
            BoardFlightVisualStatus.Waiting => new Color("#E5A93D"),
            BoardFlightVisualStatus.Done => new Color("#6A7890"),
            BoardFlightVisualStatus.Cancelled => new Color("#6A7890"),
            _ => new Color("#C9D4E5"),
        };
    }

    private void DrawStickyLabelsOverlay()
    {
        if (_snapshot is null)
        {
            return;
        }

        var stickyLeft = GetStickyLabelLeft();
        var stickyRight = GetStickyLabelRight();

        DrawRect(new Rect2(stickyLeft, 0, LeftLabelWidth, HeaderHeight), new Color("#10192A"));
        DrawRect(new Rect2(stickyLeft, 0, LeftLabelWidth, Size.Y - 16.0f), new Color(0.05f, 0.10f, 0.16f, 0.96f));
        DrawLine(new Vector2(stickyRight, HeaderHeight), new Vector2(stickyRight, Size.Y - 16.0f), new Color("#24314A"), 1.8f);

        DrawStickyRunwayLabel(stickyLeft);
        DrawStickyWaitingTray(stickyLeft);
        DrawStickyStandLabels(stickyLeft);
    }

    private void DrawStickyRunwayLabel(float stickyLeft)
    {
        if (_snapshot is null)
        {
            return;
        }

        foreach (var runwayId in GetRunwayIds())
        {
            var top = GetRunwayRowTop(runwayId);
            DrawRect(new Rect2(stickyLeft, top, LeftLabelWidth, RunwayRowHeight), new Color("#10192A"));
            DrawString(ThemeDB.FallbackFont, new Vector2(stickyLeft + 12.0f, top + (RunwayRowHeight * 0.36f)), runwayId, HorizontalAlignment.Left, LeftLabelWidth - 24.0f, 13, new Color("#C9D4E5"));
            DrawString(ThemeDB.FallbackFont, new Vector2(stickyLeft + 12.0f, top + (RunwayRowHeight * 0.66f)), "▼ 도착 / ▲ 출발", HorizontalAlignment.Left, LeftLabelWidth - 24.0f, 10, new Color("#7D8EA8"));
        }
    }

    private void DrawStickyWaitingTray(float stickyLeft)
    {
        if (_snapshot is null)
        {
            return;
        }

        var top = HeaderHeight + RunwayRowsHeight;
        DrawRect(new Rect2(stickyLeft, top, LeftLabelWidth, WaitingTrayHeight), new Color("#10192A"));
        DrawString(ThemeDB.FallbackFont, new Vector2(stickyLeft + 12.0f, top + Math.Min(22.0f, WaitingTrayHeight * 0.48f)), "게이트 대기", HorizontalAlignment.Left, LeftLabelWidth - 24.0f, 12, new Color("#C9D4E5"));

        if (_snapshot.WaitingFlights.Count == 0)
        {
            DrawString(ThemeDB.FallbackFont, new Vector2(stickyLeft + 12.0f, top + Math.Min(38.0f, WaitingTrayHeight * 0.82f)), "없음", HorizontalAlignment.Left, LeftLabelWidth - 24.0f, 10, new Color("#6A7890"));
            return;
        }

        var maxWait = _snapshot.WaitingFlights.Max(flight => flight.OnboardWaitMinutes);
        var extraText = _snapshot.WaitingFlights.Count > 1
            ? $" · +{_snapshot.WaitingFlights.Count - 1}"
            : string.Empty;
        DrawString(ThemeDB.FallbackFont, new Vector2(stickyLeft + 12.0f, top + Math.Min(39.0f, WaitingTrayHeight * 0.82f)), $"대기 {_snapshot.WaitingFlights.Count}편 · 최장 {FormatElapsed(maxWait)}{extraText}", HorizontalAlignment.Left, LeftLabelWidth - 24.0f, 10, new Color("#F7D693"));
    }

    private void DrawStickyStandLabels(float stickyLeft)
    {
        if (_snapshot is null)
        {
            return;
        }

        var rows = BuildVisibleStandRows();
        for (var rowIndex = 0; rowIndex < rows.Count; rowIndex++)
        {
            var row = rows[rowIndex];
            var top = GetStandRowTopByVisibleRow(rowIndex);
            DrawRect(new Rect2(stickyLeft, top, LeftLabelWidth, StandRowHeight), row.Kind == StandBoardRowKind.Group ? new Color("#111C2E") : new Color("#10192A"));
            if (row.Kind == StandBoardRowKind.Group && row.Group is not null)
            {
                var summary = BuildStandGroupSummary(row.Group);
                if (summary.WarningCount > 0)
                {
                    DrawRect(new Rect2(stickyLeft, top + 3.0f, 4.0f, StandRowHeight - 6.0f), new Color("#E5A93D"));
                }

                var icon = _collapsedStandGroupIds.Contains(row.Group.GroupId) ? "▸" : "▾";
                DrawString(ThemeDB.FallbackFont, new Vector2(stickyLeft + 12.0f, top + 22.0f), $"{icon} {row.Group.Title}", HorizontalAlignment.Left, LeftLabelWidth - 24.0f, 12, new Color("#D6E4F8"));
                DrawString(ThemeDB.FallbackFont, new Vector2(stickyLeft + 12.0f, top + 39.0f), $"{summary.OccupiedCount}/{summary.TotalCount} 점유", HorizontalAlignment.Left, LeftLabelWidth - 24.0f, 10, new Color("#8FA1BA"));
                continue;
            }

            if (!row.StandIndex.HasValue)
            {
                continue;
            }

            var stand = _snapshot.Stands[row.StandIndex.Value];
            var label = stand.StandType switch
            {
                StandType.ContactDouble => $"GATE {stand.StandId} ⊫ 대형기",
                StandType.Remote => $"RMT {stand.StandId} 🚌 버스",
                _ => $"GATE {stand.StandId} 일반",
            };
            DrawString(ThemeDB.FallbackFont, new Vector2(stickyLeft + 12.0f, top + 22.0f), label, HorizontalAlignment.Left, LeftLabelWidth - 24.0f, 12, new Color("#C9D4E5"));
        }
    }

    private void RefreshMinimumSize()
    {
        if (_snapshot is null)
        {
            CustomMinimumSize = new Vector2(MinimumViewportWidth, 240);
            return;
        }

        var minimumLayout = BoardLayout.CreateMinimum(GetVisibleStandRowCount(), runwayCount: GetRunwayIds().Count);
        CustomMinimumSize = new Vector2(
            MinimumViewportWidth,
            minimumLayout.ContentHeight);
    }

    private BoardLayout GetActiveLayout()
    {
        return _dragLayout ?? _drawLayout ?? CaptureLayout();
    }

    private BoardLayout CaptureLayout()
    {
        if (_snapshot is null)
        {
            return BoardLayout.CreateMinimum(0);
        }

        var runwayCount = GetRunwayIds().Count;
        var visibleStandRows = GetVisibleStandRowCount();
        var minimumHeight = BoardLayout.CreateMinimum(visibleStandRows, runwayCount: runwayCount).ContentHeight;
        return BoardLayout.Create(Math.Max(Size.Y, minimumHeight), visibleStandRows, runwayCount: runwayCount);
    }

    private float GetMinuteWidth()
    {
        return MinuteWidths[(int)_zoom];
    }

    private float GetStickyLabelLeft()
    {
        return 0.0f;
    }

    private float GetStickyLabelRight()
    {
        return LeftLabelWidth;
    }

    private float GetScrollableContentWidth()
    {
        if (_snapshot is null)
        {
            return MinimumViewportWidth;
        }

        var totalMinutes = (float)(_snapshot.EndTime - _snapshot.StartTime).TotalMinutes;
        return LeftLabelWidth + totalMinutes * GetMinuteWidth() + 48.0f;
    }

    private int ClampScrollX(float target, float viewportWidth)
    {
        return (int)Math.Clamp(target, 0.0f, GetMaxHorizontalViewportOffset(viewportWidth));
    }

    private sealed record ChainPoint(TimeSpan Time, Vector2 Position);

    private sealed record BlockHit(string FlightNumber, Rect2 Rect, bool IsLocked, DragKind Kind, string Tooltip);

    private sealed record StandBoardRow(StandBoardRowKind Kind, StandGroupDefinition? Group, int? StandIndex)
    {
        public static StandBoardRow ForGroup(StandGroupDefinition group) => new(StandBoardRowKind.Group, group, null);

        public static StandBoardRow ForStand(int standIndex) => new(StandBoardRowKind.Stand, null, standIndex);
    }

    private sealed record StandGroupSummary(int TotalCount, int OccupiedCount, int WarningCount)
    {
        public float OccupancyRatio => TotalCount <= 0 ? 0.0f : Math.Clamp((float)OccupiedCount / TotalCount, 0.0f, 1.0f);
    }

    private enum StandBoardRowKind
    {
        Group,
        Stand,
    }

    private enum BlockPresentation
    {
        FullLabel,
        AbbreviatedLabel,
        IconOnly,
        ColorBarOnly,
    }

    private enum DragKind
    {
        None,
        Slot,
        Stand,
        WaitingTray,
        RotationShift,
    }
}

public enum BoardZoomLevel
{
    OnePointFiveHours = 0,
    ThreeHours = 1,
    SixHours = 2,
}
