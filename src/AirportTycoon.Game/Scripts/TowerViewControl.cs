using AirportTycoon.Core.Simulation;
using AirportTycoon.Game.Runtime;
using Godot;
using NumericsVector2 = System.Numerics.Vector2;

namespace AirportTycoon.Game.Scripts;

public partial class TowerViewControl : Control
{
    private readonly float[] _zoomLevels = { 0.82f, 1.28f };
    private readonly List<AircraftHit> _aircraftHits = new();
    private readonly List<StandHit> _standHits = new();
    private AirportLayout? _layout;
    private TowerViewState? _state;
    private string? _selectedFlightNumber;
    private int _zoomIndex;
    private Vector2 _panOffset = Vector2.Zero;
    private bool _isPanning;
    private Vector2 _panAnchor;
    private Vector2 _panStartOffset;

    public event Action<string>? FlightSelected;

    public void SetTowerState(AirportLayout? layout, TowerViewState? state, string? selectedFlightNumber)
    {
        _layout = layout;
        _state = state;
        _selectedFlightNumber = selectedFlightNumber;
        QueueRedraw();
    }

    public void FocusFlight(string flightNumber)
    {
        if (_layout is null || _state is null)
        {
            return;
        }

        var aircraft = _state.Aircraft.FirstOrDefault(item =>
            string.Equals(item.DisplayFlightNumber, flightNumber, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(item.ArrivalFlightNumber, flightNumber, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(item.DepartureFlightNumber, flightNumber, StringComparison.OrdinalIgnoreCase));
        if (aircraft is null)
        {
            return;
        }

        var scale = GetScaleFactor();
        var worldCenter = ToGodot(_layout.ViewportSize) * 0.5f;
        _panOffset = Size * 0.5f - (ToGodot(aircraft.Position) - worldCenter) * scale;
        QueueRedraw();
    }

    public override void _GuiInput(InputEvent @event)
    {
        switch (@event)
        {
            case InputEventMouseButton mouseButton when mouseButton.ButtonIndex == MouseButton.Right && mouseButton.Pressed:
                _isPanning = true;
                _panAnchor = mouseButton.Position;
                _panStartOffset = _panOffset;
                break;
            case InputEventMouseButton mouseButton when mouseButton.ButtonIndex == MouseButton.Right && !mouseButton.Pressed:
                _isPanning = false;
                break;
            case InputEventMouseMotion motion when _isPanning:
                _panOffset = _panStartOffset + (motion.Position - _panAnchor);
                QueueRedraw();
                break;
            case InputEventMouseButton mouseButton when mouseButton.ButtonIndex == MouseButton.WheelUp && mouseButton.Pressed:
                _zoomIndex = Math.Min(_zoomLevels.Length - 1, _zoomIndex + 1);
                QueueRedraw();
                break;
            case InputEventMouseButton mouseButton when mouseButton.ButtonIndex == MouseButton.WheelDown && mouseButton.Pressed:
                _zoomIndex = Math.Max(0, _zoomIndex - 1);
                QueueRedraw();
                break;
            case InputEventMouseButton mouseButton when mouseButton.ButtonIndex == MouseButton.Left && mouseButton.Pressed:
                HandleSelection(mouseButton.Position);
                break;
        }
    }

    public override void _Draw()
    {
        DrawRect(new Rect2(Vector2.Zero, Size), new Color("#0B1018"));
        DrawRect(new Rect2(Vector2.Zero, Size), new Color("#24314A"), false, 1.0f);

        if (_layout is null || _state is null)
        {
            DrawCenteredText("관제탑 뷰 로딩 중...");
            return;
        }

        _aircraftHits.Clear();
        _standHits.Clear();

        DrawTaxiways();
        DrawCongestions();
        DrawRunways();
        DrawTerminalSilhouette();
        DrawStands();
        DrawAircraft();
        DrawViewHud();
    }

    private void HandleSelection(Vector2 position)
    {
        var aircraft = _aircraftHits.LastOrDefault(hit => hit.Rect.HasPoint(position));
        if (aircraft is not null)
        {
            FlightSelected?.Invoke(aircraft.FlightNumber);
            return;
        }

        var stand = _standHits.LastOrDefault(hit => hit.Rect.HasPoint(position));
        if (stand is not null && !string.IsNullOrWhiteSpace(stand.FlightNumber))
        {
            FlightSelected?.Invoke(stand.FlightNumber);
        }
    }

    private void DrawTaxiways()
    {
        if (_layout is null)
        {
            return;
        }

        foreach (var edge in _layout.Edges.Where(edge => edge.Kind == AirportLayoutEdgeKind.Taxiway))
        {
            var from = Transform(_layout.GetNode(edge.FromNodeId).Position);
            var to = Transform(_layout.GetNode(edge.ToNodeId).Position);
            DrawLine(from, to, new Color("#294157"), 10.0f);
        }
    }

    private void DrawCongestions()
    {
        if (_state is null)
        {
            return;
        }

        foreach (var congestion in _state.Congestions)
        {
            var from = Transform(congestion.From);
            var to = Transform(congestion.To);
            var color = congestion.Severity == TowerCongestionSeverity.Red
                ? new Color("#C65858")
                : new Color("#D7A43A");
            DrawLine(from, to, color, congestion.Severity == TowerCongestionSeverity.Red ? 16.0f : 13.0f);
        }
    }

    private void DrawRunways()
    {
        if (_layout is null)
        {
            return;
        }

        foreach (var runway in _layout.Runways)
        {
            var threshold = Transform(_layout.GetNode(runway.ThresholdNodeId).Position);
            var exit = Transform(_layout.GetNode(runway.ExitNodeId).Position);
            var bodyColor = runway.Active ? new Color("#D6DEE9") : new Color(0.48f, 0.56f, 0.66f, 0.24f);
            DrawLine(threshold, exit, bodyColor, 28.0f);
            DrawLine(threshold, exit, new Color(0.09f, 0.12f, 0.17f, runway.Active ? 1.0f : 0.3f), 2.0f);

            var label = runway.Active ? runway.RunwayId : $"{runway.RunwayId} 비활성";
            DrawString(ThemeDB.FallbackFont, threshold + new Vector2(0.0f, -18.0f), label, HorizontalAlignment.Left, -1, 12, runway.Active ? new Color("#DCE6F5") : new Color("#6B7C94"));
        }
    }

    private void DrawTerminalSilhouette()
    {
        if (_state is null)
        {
            return;
        }

        var contactStands = _state.Stands
            .Where(stand => stand.StandType != StandType.Remote)
            .Select(stand => Transform(stand.Position))
            .ToArray();
        if (contactStands.Length == 0)
        {
            return;
        }

        var minX = contactStands.Min(point => point.X) - 74.0f;
        var maxX = contactStands.Max(point => point.X) + 74.0f;
        var topY = contactStands.Min(point => point.Y) - 88.0f;
        var bottomY = contactStands.Min(point => point.Y) - 18.0f;
        DrawRect(new Rect2(minX, topY, maxX - minX, bottomY - topY), new Color("#1B2637"));
        DrawString(ThemeDB.FallbackFont, new Vector2(minX + 18.0f, topY + 28.0f), "GMP TERMINAL", HorizontalAlignment.Left, -1, 12, new Color("#7D8EA8"));
    }

    private void DrawStands()
    {
        if (_state is null)
        {
            return;
        }

        foreach (var stand in _state.Stands)
        {
            var center = Transform(stand.Position);
            var rect = new Rect2(center.X - 36.0f, center.Y - 18.0f, 72.0f, 36.0f);
            var fill = string.IsNullOrWhiteSpace(stand.OccupiedFlightNumber)
                ? new Color("#101824")
                : new Color("#132739");
            DrawRect(rect, fill);

            var borderColor = stand.PenaltyMinutes > 0
                ? new Color("#D7A43A")
                : new Color("#46688F");
            DrawRect(rect, borderColor, false, stand.PenaltyMinutes > 0 ? 2.5f : 1.5f);

            var label = stand.StandType switch
            {
                StandType.ContactDouble => $"{stand.StandId} ⊫",
                StandType.Remote => $"{stand.StandId} 🚌",
                _ => stand.StandId,
            };
            DrawString(ThemeDB.FallbackFont, new Vector2(rect.Position.X + 6.0f, rect.Position.Y + 13.0f), label, HorizontalAlignment.Left, rect.Size.X - 12.0f, 11, new Color("#9FB2CE"));

            if (!string.IsNullOrWhiteSpace(stand.OccupiedFlightNumber))
            {
                DrawString(ThemeDB.FallbackFont, new Vector2(rect.Position.X + 6.0f, rect.Position.Y + 28.0f), stand.OccupiedFlightNumber, HorizontalAlignment.Left, rect.Size.X - 12.0f, 10, new Color("#DCE6F5"));
            }

            if (stand.PenaltyMinutes > 0)
            {
                DrawPenaltyBadge(new Rect2(rect.End.X - 34.0f, rect.Position.Y - 10.0f, 32.0f, 16.0f), $"+{stand.PenaltyMinutes}m");
            }

            _standHits.Add(new StandHit(rect, stand.OccupiedFlightNumber));
        }
    }

    private void DrawAircraft()
    {
        if (_state is null)
        {
            return;
        }

        foreach (var aircraft in _state.Aircraft)
        {
            var center = Transform(aircraft.Position);
            var size = aircraft.SizeClass == AircraftSizeClass.Wide ? new Vector2(16.0f, 12.0f) : new Vector2(12.0f, 9.0f);
            var bodyColor = GetStatusColor(aircraft.VisualStatus);
            bodyColor.A *= aircraft.Opacity;
            DrawAircraftGlyph(center, size, bodyColor, aircraft.Opacity);

            var selected = IsSelected(aircraft);
            if (selected)
            {
                DrawArc(center, size.X + 5.0f, 0.0f, Mathf.Tau, 32, new Color("#DCE6F5"), 2.0f);
            }

            if (aircraft.IsLocked)
            {
                DrawString(ThemeDB.FallbackFont, center + new Vector2(-6.0f, -16.0f), "🔒", HorizontalAlignment.Left, -1, 12, new Color("#DCE6F5"));
            }

            var labelRect = new Rect2(center.X - 54.0f, center.Y + 14.0f, 108.0f, aircraft.IsHolding ? 34.0f : 18.0f);
            DrawRect(labelRect, new Color(0.04f, 0.06f, 0.10f, 0.82f));
            DrawRect(labelRect, selected ? new Color("#DCE6F5") : new Color("#24314A"), false, selected ? 1.8f : 1.0f);
            DrawString(ThemeDB.FallbackFont, new Vector2(labelRect.Position.X + 6.0f, labelRect.Position.Y + 13.0f), aircraft.DisplayFlightNumber, HorizontalAlignment.Left, labelRect.Size.X - 12.0f, 11, GetStatusTextColor(aircraft.VisualStatus));

            if (aircraft.IsHolding && !string.IsNullOrWhiteSpace(aircraft.WaitingReason))
            {
                DrawString(ThemeDB.FallbackFont, new Vector2(labelRect.Position.X + 6.0f, labelRect.Position.Y + 28.0f), $"⏸ {aircraft.WaitingReason}", HorizontalAlignment.Left, labelRect.Size.X - 12.0f, 10, new Color("#E5A93D"));
            }

            if (aircraft.PenaltyMinutes > 0 && !aircraft.IsHolding)
            {
                DrawPenaltyBadge(new Rect2(labelRect.End.X - 38.0f, labelRect.Position.Y - 10.0f, 36.0f, 16.0f), $"+{aircraft.PenaltyMinutes}m");
            }

            _aircraftHits.Add(new AircraftHit(labelRect.Grow(6.0f), aircraft.DisplayFlightNumber));
        }
    }

    private void DrawViewHud()
    {
        var zoomText = $"줌 {_zoomIndex + 1}/{_zoomLevels.Length}";
        DrawString(ThemeDB.FallbackFont, new Vector2(18.0f, Size.Y - 18.0f), "우클릭 팬 · 휠 줌 · Tab 뷰 전환", HorizontalAlignment.Left, -1, 12, new Color("#7D8EA8"));
        DrawString(ThemeDB.FallbackFont, new Vector2(Size.X - 110.0f, Size.Y - 18.0f), zoomText, HorizontalAlignment.Left, -1, 12, new Color("#7D8EA8"));
    }

    private void DrawPenaltyBadge(Rect2 rect, string text)
    {
        DrawRect(rect, new Color("#4A3616"));
        DrawRect(rect, new Color("#D7A43A"), false, 1.2f);
        DrawString(ThemeDB.FallbackFont, new Vector2(rect.Position.X + 4.0f, rect.Position.Y + 12.0f), text, HorizontalAlignment.Left, rect.Size.X - 8.0f, 10, new Color("#F7D693"));
    }

    private void DrawAircraftGlyph(Vector2 center, Vector2 size, Color bodyColor, float opacity)
    {
        var outline = new Color(0.03f, 0.05f, 0.08f, opacity);
        var fuselage = new[]
        {
            center + new Vector2(0.0f, -size.Y * 1.2f),
            center + new Vector2(size.X * 0.24f, -size.Y * 0.35f),
            center + new Vector2(size.X * 0.22f, size.Y * 1.1f),
            center + new Vector2(0.0f, size.Y * 1.35f),
            center + new Vector2(-size.X * 0.22f, size.Y * 1.1f),
            center + new Vector2(-size.X * 0.24f, -size.Y * 0.35f),
        };
        var wings = new[]
        {
            center + new Vector2(-size.X * 1.3f, -size.Y * 0.05f),
            center + new Vector2(-size.X * 0.18f, size.Y * 0.2f),
            center + new Vector2(size.X * 0.18f, size.Y * 0.2f),
            center + new Vector2(size.X * 1.3f, -size.Y * 0.05f),
            center + new Vector2(size.X * 1.05f, -size.Y * 0.42f),
            center + new Vector2(-size.X * 1.05f, -size.Y * 0.42f),
        };
        var tail = new[]
        {
            center + new Vector2(-size.X * 0.62f, size.Y * 0.88f),
            center + new Vector2(-size.X * 0.12f, size.Y * 0.58f),
            center + new Vector2(size.X * 0.12f, size.Y * 0.58f),
            center + new Vector2(size.X * 0.62f, size.Y * 0.88f),
            center + new Vector2(size.X * 0.52f, size.Y * 1.18f),
            center + new Vector2(-size.X * 0.52f, size.Y * 1.18f),
        };

        DrawColoredPolygon(wings, bodyColor);
        DrawPolyline(wings.Append(wings[0]).ToArray(), outline, 1.1f);
        DrawColoredPolygon(tail, bodyColor);
        DrawPolyline(tail.Append(tail[0]).ToArray(), outline, 1.0f);
        DrawColoredPolygon(fuselage, bodyColor);
        DrawPolyline(fuselage.Append(fuselage[0]).ToArray(), outline, 1.3f);
    }

    private void DrawCenteredText(string text)
    {
        var font = ThemeDB.FallbackFont;
        var fontSize = 14;
        var textSize = font.GetStringSize(text, HorizontalAlignment.Left, -1, fontSize);
        var position = (Size - textSize) * 0.5f + new Vector2(0.0f, textSize.Y);
        DrawString(font, position, text, HorizontalAlignment.Left, -1, fontSize, new Color("#C9D4E5"));
    }

    private Vector2 Transform(NumericsVector2 worldPosition)
    {
        if (_layout is null)
        {
            return Vector2.Zero;
        }

        var world = ToGodot(worldPosition);
        var worldCenter = ToGodot(_layout.ViewportSize) * 0.5f;
        var scaled = (world - worldCenter) * GetScaleFactor();
        return scaled + Size * 0.5f + _panOffset;
    }

    private float GetScaleFactor()
    {
        if (_layout is null || _layout.ViewportSize.X <= 0 || _layout.ViewportSize.Y <= 0)
        {
            return 1.0f;
        }

        var fitScale = Math.Min(Size.X / _layout.ViewportSize.X, Size.Y / _layout.ViewportSize.Y);
        return fitScale * _zoomLevels[_zoomIndex];
    }

    private bool IsSelected(TowerAircraftVisual aircraft)
    {
        return string.Equals(_selectedFlightNumber, aircraft.DisplayFlightNumber, StringComparison.OrdinalIgnoreCase) ||
               string.Equals(_selectedFlightNumber, aircraft.ArrivalFlightNumber, StringComparison.OrdinalIgnoreCase) ||
               string.Equals(_selectedFlightNumber, aircraft.DepartureFlightNumber, StringComparison.OrdinalIgnoreCase);
    }

    private static Color GetStatusColor(BoardFlightVisualStatus status)
    {
        return status switch
        {
            BoardFlightVisualStatus.OnTime => new Color("#2A3A54"),
            BoardFlightVisualStatus.Active => new Color("#10424B"),
            BoardFlightVisualStatus.Delay => new Color("#4A3616"),
            BoardFlightVisualStatus.Danger => new Color("#4A1F1F"),
            BoardFlightVisualStatus.Waiting => new Color("#3A2E14"),
            BoardFlightVisualStatus.Done => new Color("#1A2233"),
            _ => new Color("#2A3A54"),
        };
    }

    private static Color GetStatusTextColor(BoardFlightVisualStatus status)
    {
        return status switch
        {
            BoardFlightVisualStatus.OnTime => new Color("#9FB2CE"),
            BoardFlightVisualStatus.Active => new Color("#35C4D7"),
            BoardFlightVisualStatus.Delay => new Color("#E5A93D"),
            BoardFlightVisualStatus.Danger => new Color("#F09090"),
            BoardFlightVisualStatus.Waiting => new Color("#E5A93D"),
            BoardFlightVisualStatus.Done => new Color("#6A7890"),
            _ => new Color("#C9D4E5"),
        };
    }

    private static Vector2 ToGodot(NumericsVector2 value)
    {
        return new Vector2(value.X, value.Y);
    }

    private sealed record AircraftHit(Rect2 Rect, string FlightNumber);

    private sealed record StandHit(Rect2 Rect, string? FlightNumber);
}
