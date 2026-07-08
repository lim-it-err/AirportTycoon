using AirportTycoon.Game.Runtime;
using Godot;

namespace AirportTycoon.Game.Scripts;

public partial class DayBriefingScreenControl : Control
{
    private Label _titleLabel = null!;
    private Label _reputationLabel = null!;
    private Label _trafficLabel = null!;
    private Label _peakLabel = null!;
    private Label _forecastLabel = null!;
    private Button _startButton = null!;
    private Button _backButton = null!;

    public event Action? StartDayRequested;
    public event Action? BackRequested;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Stop;
        _titleLabel = GetNode<Label>("Root/Panel/Margin/Content/TitleLabel");
        _reputationLabel = GetNode<Label>("Root/Panel/Margin/Content/ReputationLabel");
        _trafficLabel = GetNode<Label>("Root/Panel/Margin/Content/SummaryGrid/TrafficValue");
        _peakLabel = GetNode<Label>("Root/Panel/Margin/Content/SummaryGrid/PeakValue");
        _forecastLabel = GetNode<Label>("Root/Panel/Margin/Content/ForecastLabel");
        _startButton = GetNode<Button>("Root/Panel/Margin/Content/Actions/StartButton");
        _backButton = GetNode<Button>("Root/Panel/Margin/Content/Actions/BackButton");

        _startButton.Pressed += () => StartDayRequested?.Invoke();
        _backButton.Pressed += () => BackRequested?.Invoke();
    }

    public void SetBriefing(CampaignDayBriefing briefing)
    {
        _titleLabel.Text = $"{briefing.AirportName}  D+{briefing.DayNumber}";
        _reputationLabel.Text = $"캠페인 평판: {briefing.ReputationSummary}";
        _trafficLabel.Text = $"도착 {briefing.ArrivalCount}편 · 출발 {briefing.DepartureCount}편";
        _peakLabel.Text = briefing.PeakSummary;
        _forecastLabel.Text = string.IsNullOrWhiteSpace(briefing.SpecialForecast)
            ? "특보 없음 — 정상 운영을 기대할 수 있습니다."
            : $"특보: {briefing.SpecialForecast}";
    }
}
