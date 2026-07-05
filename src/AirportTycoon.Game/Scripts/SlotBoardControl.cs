using AirportTycoon.Core.Simulation;
using AirportTycoon.Game.Runtime;
using Godot;

namespace AirportTycoon.Game.Scripts;

public partial class SlotBoardControl : Control
{
    private const float LeftLabelWidth = 96.0f;
    private const float HeaderHeight = 36.0f;
    private const float RowHeight = 92.0f;
    private const float MinuteWidth = 4.35f;
    private const float BlockHeight = 24.0f;
    private const float LanePadding = 10.0f;
    private const float DragThreshold = 5.0f;
    private const float SlotMinutes = 5.0f;
    private const float MinimumBlockWidth = 96.0f;
    private const float CompactBlockWidth = 38.0f;

    private BoardSnapshot? _snapshot;
    private string? _selectedFlightNumber;
    private string? _dragFlightNumber;
    private TimeSpan? _dragSlotTime;
    private string? _dragRejectionReason;
    private IReadOnlyDictionary<TimeSpan, BoardSlotPreview> _slotPreviews = new Dictionary<TimeSpan, BoardSlotPreview>();
    private readonly List<BlockHit> _blockHits = new();
    private string? _pressedFlightNumber;
    private bool _pressedFlightLocked;
    private Vector2 _pressPosition;
    private bool _isDragging;

    public event Action<string>? FlightSelected;
    public event Action<string>? DragStarted;
    public event Action<TimeSpan?, Vector2>? DragMoved;
    public event Action<TimeSpan?>? DragReleased;

    public void SetBoardState(
        BoardSnapshot? snapshot,
        string? selectedFlightNumber,
        string? dragFlightNumber,
        TimeSpan? dragSlotTime,
        string? dragRejectionReason,
        IReadOnlyList<BoardSlotPreview>? slotPreviews)
    {
        _snapshot = snapshot;
        _selectedFlightNumber = selectedFlightNumber;
        _dragFlightNumber = dragFlightNumber;
        _dragSlotTime = dragSlotTime;
        _dragRejectionReason = dragRejectionReason;
        _slotPreviews = (slotPreviews ?? Array.Empty<BoardSlotPreview>()).ToDictionary(preview => preview.SlotTime);

        if (_snapshot is null)
        {
            CustomMinimumSize = new Vector2(640, 180);
        }
        else
        {
            var totalMinutes = (float)(_snapshot.EndTime - _snapshot.StartTime).TotalMinutes;
            CustomMinimumSize = new Vector2(LeftLabelWidth + totalMinutes * MinuteWidth + 48.0f, HeaderHeight + RowHeight + 24.0f);
        }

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
            case InputEventMouseButton mouseButton when mouseButton.ButtonIndex == MouseButton.Left && mouseButton.Pressed:
                HandleMousePressed(mouseButton.Position);
                break;
            case InputEventMouseMotion mouseMotion:
                HandleMouseMotion(mouseMotion.Position);
                break;
            case InputEventMouseButton mouseButton when mouseButton.ButtonIndex == MouseButton.Left && !mouseButton.Pressed:
                HandleMouseReleased(mouseButton.Position);
                break;
        }
    }

    public override void _Draw()
    {
        DrawPanel();

        if (_snapshot is null)
        {
            DrawCenteredText(new Rect2(Vector2.Zero, Size), "보드 로딩 중...");
            return;
        }

        _blockHits.Clear();
        DrawTimeAxis();
        DrawRunwayLabel();
        DrawPreviewSlots();
        DrawPastDim();
        DrawCurrentTimeLine();
        DrawConnectors();
        DrawBlocks();
        DrawPreviewDeltas();
    }

    private void HandleMousePressed(Vector2 position)
    {
        var hit = FindBlock(position);
        if (hit is null)
        {
            _pressedFlightNumber = null;
            return;
        }

        _pressedFlightNumber = hit.FlightNumber;
        _pressedFlightLocked = hit.IsLocked;
        _pressPosition = position;
        FlightSelected?.Invoke(hit.FlightNumber);
    }

    private void HandleMouseMotion(Vector2 position)
    {
        if (string.IsNullOrWhiteSpace(_pressedFlightNumber) || _pressedFlightLocked)
        {
            return;
        }

        if (!_isDragging)
        {
            if (position.DistanceTo(_pressPosition) < DragThreshold)
            {
                return;
            }

            _isDragging = true;
            DragStarted?.Invoke(_pressedFlightNumber);
        }

        DragMoved?.Invoke(GetSlotAtPosition(position), position);
    }

    private void HandleMouseReleased(Vector2 position)
    {
        if (_isDragging)
        {
            DragReleased?.Invoke(GetSlotAtPosition(position));
        }

        _pressedFlightNumber = null;
        _pressedFlightLocked = false;
        _isDragging = false;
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
        for (var slot = _snapshot.StartTime; slot <= _snapshot.EndTime; slot += TimeSpan.FromMinutes(30))
        {
            var x = GetSlotX(slot);
            DrawLine(new Vector2(x, HeaderHeight - 10.0f), new Vector2(x, HeaderHeight + RowHeight), new Color("#24314A"), 1.5f);
            DrawString(font, new Vector2(x + 4.0f, 18.0f), slot.ToString(@"hh\:mm"), HorizontalAlignment.Left, -1, fontSize, new Color("#7D8EA8"));
        }

        for (var slot = _snapshot.StartTime; slot <= _snapshot.EndTime; slot += TimeSpan.FromMinutes(5))
        {
            var x = GetSlotX(slot);
            DrawLine(new Vector2(x, HeaderHeight), new Vector2(x, HeaderHeight + RowHeight), new Color("#1A2438"), 1.0f);
        }

        DrawLine(new Vector2(LeftLabelWidth, HeaderHeight), new Vector2(Size.X - 12.0f, HeaderHeight), new Color("#24314A"), 1.0f);
    }

    private void DrawRunwayLabel()
    {
        if (_snapshot is null)
        {
            return;
        }

        DrawRect(new Rect2(0, HeaderHeight, LeftLabelWidth, RowHeight), new Color("#10192A"));
        DrawRect(new Rect2(LeftLabelWidth, HeaderHeight, Size.X - LeftLabelWidth, RowHeight), new Color("#0E1420"));
        DrawString(ThemeDB.FallbackFont, new Vector2(12.0f, HeaderHeight + 28.0f), _snapshot.RunwayId, HorizontalAlignment.Left, LeftLabelWidth - 24.0f, 14, new Color("#C9D4E5"));
        DrawString(ThemeDB.FallbackFont, new Vector2(12.0f, HeaderHeight + 56.0f), "▼ 도착 / ▲ 출발", HorizontalAlignment.Left, LeftLabelWidth - 24.0f, 11, new Color("#7D8EA8"));
    }

    private void DrawPreviewSlots()
    {
        if (_snapshot is null || string.IsNullOrWhiteSpace(_dragFlightNumber) || _slotPreviews.Count == 0)
        {
            return;
        }

        foreach (var preview in _slotPreviews.Values)
        {
            var x = GetSlotX(preview.SlotTime);
            var color = preview.CanApply
                ? new Color(0.21f, 0.77f, 0.84f, 0.14f)
                : new Color(0.88f, 0.32f, 0.32f, 0.12f);
            DrawRect(new Rect2(x + 1.0f, HeaderHeight + 1.0f, SlotMinutes * MinuteWidth - 2.0f, RowHeight - 2.0f), color);
        }

        if (_dragSlotTime.HasValue)
        {
            var x = GetSlotX(_dragSlotTime.Value);
            var frameColor = string.IsNullOrWhiteSpace(_dragRejectionReason) ? new Color("#35C4D7") : new Color("#E05252");
            DrawRect(new Rect2(x + 1.0f, HeaderHeight + 3.0f, 10.0f, RowHeight - 6.0f), frameColor, false, 2.0f);
        }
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

        DrawRect(new Rect2(LeftLabelWidth, HeaderHeight, pastWidth, RowHeight), new Color(0.04f, 0.06f, 0.10f, 0.42f));
    }

    private void DrawCurrentTimeLine()
    {
        if (_snapshot is null)
        {
            return;
        }

        var x = GetSlotX(_snapshot.CurrentTime);
        DrawLine(new Vector2(x, HeaderHeight), new Vector2(x, HeaderHeight + RowHeight), new Color("#35C4D7"), 2.0f);
        DrawString(ThemeDB.FallbackFont, new Vector2(x + 6.0f, HeaderHeight + 14.0f), _snapshot.CurrentTime.ToString(@"hh\:mm"), HorizontalAlignment.Left, -1, 11, new Color("#35C4D7"));
    }

    private void DrawConnectors()
    {
        if (_snapshot is null)
        {
            return;
        }

        var rotations = _snapshot.Flights.GroupBy(flight => flight.RotationId);
        foreach (var rotation in rotations)
        {
            var arrival = rotation.FirstOrDefault(flight => flight.OperationType == RunwayOperationType.Arrival);
            var departure = rotation.FirstOrDefault(flight => flight.OperationType == RunwayOperationType.Departure);
            if (arrival is null || departure is null)
            {
                continue;
            }

            var start = GetBlockCenter(arrival);
            var end = GetBlockCenter(departure);
            var highlight = string.Equals(_selectedFlightNumber, arrival.FlightNumber, StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(_selectedFlightNumber, departure.FlightNumber, StringComparison.OrdinalIgnoreCase);
            var connectorColor = highlight ? new Color("#6BA9D7") : new Color("#46688F");
            DrawPolyline(new[]
            {
                start,
                new Vector2((start.X + end.X) * 0.5f, start.Y),
                new Vector2((start.X + end.X) * 0.5f, end.Y),
                end,
            }, connectorColor, 1.6f);
        }
    }

    private void DrawBlocks()
    {
        if (_snapshot is null)
        {
            return;
        }

        foreach (var flight in _snapshot.Flights.OrderBy(flight => flight.OperationType))
        {
            var rect = GetBlockRect(flight);
            _blockHits.Add(new BlockHit(flight.FlightNumber, rect, flight.IsLocked));

            DrawRect(rect, GetFlightColor(flight));
            if (flight.VisualStatus == BoardFlightVisualStatus.Waiting)
            {
                for (var x = rect.Position.X; x < rect.End.X; x += 8.0f)
                {
                    DrawLine(new Vector2(x, rect.Position.Y), new Vector2(x + 8.0f, rect.End.Y), new Color(0.92f, 0.74f, 0.24f, 0.30f), 1.0f);
                }
            }

            var selected = string.Equals(_selectedFlightNumber, flight.FlightNumber, StringComparison.OrdinalIgnoreCase) ||
                           string.Equals(_selectedFlightNumber, flight.LinkedFlightNumber, StringComparison.OrdinalIgnoreCase);
            DrawRect(rect, selected ? new Color("#D6E4F8") : new Color(0, 0, 0, 0), false, selected ? 2.0f : 0.0f);

            var drawLabel = rect.Size.X >= MinimumBlockWidth;
            var drawCompactLabel = !drawLabel && rect.Size.X >= CompactBlockWidth;
            var badgeText = flight.DelayMinutes > 0 ? $"+{flight.DelayMinutes}m" : null;
            var badgeRect = badgeText is null ? (Rect2?)null : BuildBadgeRect(rect, badgeText);

            var labelWidth = rect.Size.X - 12.0f;
            if (badgeRect.HasValue)
            {
                labelWidth = Math.Max(0.0f, badgeRect.Value.Position.X - rect.Position.X - 10.0f);
            }

            if (drawLabel || drawCompactLabel)
            {
                var icon = flight.OperationType == RunwayOperationType.Arrival ? "▼" : "▲";
                var label = drawLabel ? $"{icon}{flight.FlightNumber}" : icon;
                DrawString(
                    ThemeDB.FallbackFont,
                    new Vector2(rect.Position.X + 6.0f, rect.Position.Y + 16.0f),
                    label,
                    HorizontalAlignment.Left,
                    labelWidth,
                    11,
                    GetFlightTextColor(flight));
            }

            if (badgeRect.HasValue && !drawCompactLabel)
            {
                DrawRect(badgeRect.Value, new Color(0.0f, 0.0f, 0.0f, 0.28f));
                DrawString(
                    ThemeDB.FallbackFont,
                    new Vector2(badgeRect.Value.Position.X + 3.0f, badgeRect.Value.Position.Y + 10.0f),
                    badgeText!,
                    HorizontalAlignment.Left,
                    badgeRect.Value.Size.X,
                    10,
                    GetFlightTextColor(flight));
            }
        }
    }

    private void DrawPreviewDeltas()
    {
        if (!_dragSlotTime.HasValue || !_slotPreviews.TryGetValue(_dragSlotTime.Value, out var preview))
        {
            return;
        }

        foreach (var affected in preview.AffectedFlights.Where(flight => flight.DelayDeltaMinutes != 0))
        {
            var flight = _snapshot?.Flights.FirstOrDefault(item => string.Equals(item.FlightNumber, affected.FlightNumber, StringComparison.OrdinalIgnoreCase));
            if (flight is null)
            {
                continue;
            }

            var rect = GetBlockRect(flight);
            var text = $"{(affected.DelayDeltaMinutes > 0 ? "+" : string.Empty)}{affected.DelayDeltaMinutes}m";
            DrawString(ThemeDB.FallbackFont, new Vector2(rect.Position.X, rect.Position.Y - 6.0f), text, HorizontalAlignment.Left, rect.Size.X, 10, new Color("#E5A93D"));
        }
    }

    private Rect2 GetBlockRect(BoardFlightSnapshot flight)
    {
        var x = GetSlotX(flight.SlotTime) + 2.0f;
        var width = Math.Max(MinimumBlockWidth, SlotMinutes * MinuteWidth + 10.0f);
        var y = flight.OperationType == RunwayOperationType.Arrival
            ? HeaderHeight + LanePadding
            : HeaderHeight + RowHeight - LanePadding - BlockHeight;
        return new Rect2(x, y, width, BlockHeight);
    }

    private static Rect2 BuildBadgeRect(Rect2 blockRect, string badgeText)
    {
        var badgeSize = ThemeDB.FallbackFont.GetStringSize(badgeText, HorizontalAlignment.Left, -1, 10);
        return new Rect2(blockRect.End.X - badgeSize.X - 10.0f, blockRect.Position.Y + 5.0f, badgeSize.X + 6.0f, 12.0f);
    }

    private Vector2 GetBlockCenter(BoardFlightSnapshot flight)
    {
        var rect = GetBlockRect(flight);
        return rect.GetCenter();
    }

    private float GetSlotX(TimeSpan slotTime)
    {
        var minutes = (float)(slotTime - _snapshot!.StartTime).TotalMinutes;
        return LeftLabelWidth + minutes * MinuteWidth;
    }

    private TimeSpan? GetSlotAtPosition(Vector2 position)
    {
        if (_snapshot is null || position.Y < HeaderHeight || position.Y > HeaderHeight + RowHeight)
        {
            return null;
        }

        var minutes = Math.Max(0.0, (position.X - LeftLabelWidth) / MinuteWidth);
        var snapped = Math.Round(minutes / 5.0) * 5.0;
        var slot = _snapshot.StartTime + TimeSpan.FromMinutes(snapped);
        if (slot < _snapshot.StartTime || slot > _snapshot.EndTime)
        {
            return null;
        }

        return slot;
    }

    private BlockHit? FindBlock(Vector2 position)
    {
        return _blockHits.LastOrDefault(block => block.Rect.HasPoint(position));
    }

    private void DrawCenteredText(Rect2 rect, string text)
    {
        var font = ThemeDB.FallbackFont;
        var fontSize = 14;
        var textSize = font.GetStringSize(text, HorizontalAlignment.Left, -1, fontSize);
        var position = rect.Position + (rect.Size - textSize) * 0.5f + new Vector2(0.0f, textSize.Y);
        DrawString(font, position, text, HorizontalAlignment.Left, -1, fontSize, new Color("#C9D4E5"));
    }

    private static Color GetFlightColor(BoardFlightSnapshot flight)
    {
        return flight.VisualStatus switch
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

    private static Color GetFlightTextColor(BoardFlightSnapshot flight)
    {
        return flight.VisualStatus switch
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

    private sealed record BlockHit(string FlightNumber, Rect2 Rect, bool IsLocked);
}
