using AirportTycoon.Game.Runtime;
using Godot;

namespace AirportTycoon.Game.Scripts;

public partial class RecoveryQueuePanelControl : Control
{
    private const float HeaderHeight = 44.0f;
    private const float RowHeight = 46.0f;
    private const float FooterHeight = 46.0f;
    private const float Padding = 10.0f;
    private readonly List<RecoveryQueueItem> _items = new();
    private readonly List<string> _order = new();
    private bool _isActive;
    private int _availableSlots;
    private int? _dragIndex;
    private int? _hoverIndex;

    public event Action<IReadOnlyList<string>>? ConfirmRequested;

    public event Action<string>? FlightSelected;

    public override void _Ready()
    {
        CustomMinimumSize = new Vector2(292.0f, 336.0f);
        MouseFilter = MouseFilterEnum.Pass;
        Visible = false;
    }

    public void SetQueue(RecoveryQueueSnapshot? snapshot)
    {
        _isActive = snapshot?.IsActive == true;
        _availableSlots = snapshot?.AvailableSlotsNextThirtyMinutes ?? 0;
        _items.Clear();
        _order.Clear();

        if (snapshot is not null)
        {
            _items.AddRange(snapshot.Items);
            _order.AddRange(snapshot.Items.Select(item => item.FlightNumber));
        }

        Visible = _isActive && _items.Count > 0;
        QueueRedraw();
    }

    public void ShowDragPreviewForCapture(int fromIndex, int hoverIndex)
    {
        if (_order.Count == 0)
        {
            return;
        }

        fromIndex = Math.Clamp(fromIndex, 0, _order.Count - 1);
        hoverIndex = Math.Clamp(hoverIndex, 0, _order.Count - 1);
        var flight = _order[fromIndex];
        _order.RemoveAt(fromIndex);
        _order.Insert(hoverIndex, flight);
        _dragIndex = hoverIndex;
        _hoverIndex = hoverIndex;
        QueueRedraw();
    }

    public override void _GuiInput(InputEvent @event)
    {
        switch (@event)
        {
            case InputEventMouseButton mouseButton when mouseButton.ButtonIndex == MouseButton.Left && mouseButton.Pressed:
                HandlePress(mouseButton.Position);
                AcceptEvent();
                break;
            case InputEventMouseMotion mouseMotion:
                HandleMotion(mouseMotion.Position);
                if (_dragIndex.HasValue)
                {
                    AcceptEvent();
                }

                break;
            case InputEventMouseButton mouseButton when mouseButton.ButtonIndex == MouseButton.Left && !mouseButton.Pressed:
                _dragIndex = null;
                _hoverIndex = null;
                QueueRedraw();
                AcceptEvent();
                break;
        }
    }

    public override void _Draw()
    {
        var rect = new Rect2(Vector2.Zero, Size);
        DrawRect(rect, new Color(0.05f, 0.08f, 0.12f, 0.92f));
        DrawRect(rect, _isActive ? new Color("#E5A93D") : new Color("#24314A"), false, 1.5f);

        DrawString(ThemeDB.FallbackFont, new Vector2(Padding, 22.0f), _isActive ? "복구 큐 활성" : "복구 큐 대기", HorizontalAlignment.Left, Size.X - Padding * 2, 15, new Color("#F4F7FB"));
        DrawString(ThemeDB.FallbackFont, new Vector2(Padding, 39.0f), $"30분 슬롯 {_availableSlots}개 · 행을 드래그해 순서 조정", HorizontalAlignment.Left, Size.X - Padding * 2, 10, new Color("#8EA0BA"));

        if (_items.Count == 0)
        {
            DrawString(ThemeDB.FallbackFont, new Vector2(Padding, HeaderHeight + 28.0f), "적체 출발편 없음", HorizontalAlignment.Left, Size.X - Padding * 2, 13, new Color("#7D8EA8"));
            return;
        }

        for (var index = 0; index < _order.Count; index++)
        {
            var item = FindItem(_order[index]);
            if (item is null)
            {
                continue;
            }

            DrawRow(item, index);
        }

        DrawInsertionLine();

        var confirmRect = GetConfirmRect();
        DrawRect(confirmRect, _isActive ? new Color("#1F4B41") : new Color("#172131"));
        DrawRect(confirmRect, _isActive ? new Color("#5CD6A3") : new Color("#46688F"), false, 1.2f);
        DrawString(ThemeDB.FallbackFont, new Vector2(confirmRect.Position.X + 12.0f, confirmRect.Position.Y + 25.0f), "순서 확정 → 빈 슬롯 자동 배정", HorizontalAlignment.Left, confirmRect.Size.X - 24.0f, 12, _isActive ? new Color("#E8FFF2") : new Color("#8EA0BA"));
    }

    private void DrawRow(RecoveryQueueItem item, int index)
    {
        var rowRect = GetRowRect(index);
        var isDragging = _dragIndex == index;
        var isHover = _hoverIndex == index;
        DrawRect(rowRect, isDragging ? new Color("#3A2E14") : isHover ? new Color("#142335") : new Color("#0D1420"));
        DrawRect(rowRect, isDragging ? new Color("#E5A93D") : new Color("#24314A"), false, isDragging ? 1.8f : 1.0f);

        DrawString(ThemeDB.FallbackFont, new Vector2(rowRect.Position.X + 8.0f, rowRect.Position.Y + 18.0f), $"{index + 1}. {item.FlightNumber}", HorizontalAlignment.Left, rowRect.Size.X - 18.0f, 13, new Color("#F4F7FB"));
        var riskColor = item.CurfewRemainingMinutes <= 60 ? new Color("#F09090") : new Color("#C9D4E5");
        DrawString(ThemeDB.FallbackFont, new Vector2(rowRect.Position.X + 8.0f, rowRect.Position.Y + 36.0f), $"커퓨 -{FormatMinutes(item.CurfewRemainingMinutes)} · 후속 {item.DownstreamFlightCount}편 · 지연 +{item.DelayMinutes}m", HorizontalAlignment.Left, rowRect.Size.X - 18.0f, 10, riskColor);
    }

    private void DrawInsertionLine()
    {
        if (!_dragIndex.HasValue || !_hoverIndex.HasValue)
        {
            return;
        }

        var row = GetRowRect(_hoverIndex.Value);
        var y = row.Position.Y;
        DrawLine(
            new Vector2(row.Position.X, y),
            new Vector2(row.End.X, y),
            new Color("#5CD6A3"),
            2.4f);
    }

    private void HandlePress(Vector2 position)
    {
        if (GetConfirmRect().HasPoint(position) && _isActive && _order.Count > 0)
        {
            ConfirmRequested?.Invoke(_order.ToArray());
            return;
        }

        var index = HitRow(position);
        if (!index.HasValue)
        {
            return;
        }

        var item = FindItem(_order[index.Value]);
        if (item is null)
        {
            return;
        }

        FlightSelected?.Invoke(item.FlightNumber);
        _dragIndex = index.Value;
        _hoverIndex = index.Value;
        QueueRedraw();
    }

    private void HandleMotion(Vector2 position)
    {
        _hoverIndex = HitRow(position);
        if (_dragIndex.HasValue && _hoverIndex.HasValue && _dragIndex.Value != _hoverIndex.Value)
        {
            var flight = _order[_dragIndex.Value];
            _order.RemoveAt(_dragIndex.Value);
            _order.Insert(_hoverIndex.Value, flight);
            _dragIndex = _hoverIndex.Value;
        }

        QueueRedraw();
    }

    private int? HitRow(Vector2 position)
    {
        for (var index = 0; index < _order.Count; index++)
        {
            if (GetRowRect(index).HasPoint(position))
            {
                return index;
            }
        }

        return null;
    }

    private RecoveryQueueItem? FindItem(string flightNumber)
    {
        return _items.FirstOrDefault(item => string.Equals(item.FlightNumber, flightNumber, StringComparison.OrdinalIgnoreCase));
    }

    private Rect2 GetRowRect(int index)
    {
        return new Rect2(Padding, HeaderHeight + index * RowHeight, Size.X - Padding * 2, RowHeight - 6.0f);
    }

    private Rect2 GetConfirmRect()
    {
        return new Rect2(Padding, Size.Y - FooterHeight + 8.0f, Size.X - Padding * 2, FooterHeight - 16.0f);
    }

    private static string FormatMinutes(int minutes)
    {
        var hours = minutes / 60;
        var remainder = minutes % 60;
        return hours > 0 ? $"{hours}:{remainder:00}" : $"{remainder}m";
    }
}
