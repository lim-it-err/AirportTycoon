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
    private VBoxContainer _offerList = null!;
    private Button _startButton = null!;
    private Button _backButton = null!;

    public event Action? StartDayRequested;
    public event Action? BackRequested;
    public event Action<string, int>? OfferAccepted;
    public event Action<string>? OfferRejected;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Stop;
        _titleLabel = GetNode<Label>("Root/Panel/Margin/Content/TitleLabel");
        _reputationLabel = GetNode<Label>("Root/Panel/Margin/Content/ReputationLabel");
        _trafficLabel = GetNode<Label>("Root/Panel/Margin/Content/SummaryGrid/TrafficValue");
        _peakLabel = GetNode<Label>("Root/Panel/Margin/Content/SummaryGrid/PeakValue");
        _forecastLabel = GetNode<Label>("Root/Panel/Margin/Content/ForecastLabel");
        _offerList = new VBoxContainer
        {
            Name = "OfferList",
            Visible = false,
        };
        _offerList.AddThemeConstantOverride("separation", 8);
        var content = GetNode<VBoxContainer>("Root/Panel/Margin/Content");
        content.AddChild(_offerList);
        content.MoveChild(_offerList, content.GetNode<Node>("Actions").GetIndex());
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

    public void SetOffers(IReadOnlyList<CampaignOffer> offers)
    {
        foreach (var child in _offerList.GetChildren())
        {
            child.QueueFree();
        }

        _offerList.Visible = offers.Count > 0;
        if (offers.Count == 0)
        {
            return;
        }

        var title = new Label
        {
            Text = "항공사 유치 오퍼",
            HorizontalAlignment = HorizontalAlignment.Center,
            Modulate = new Color("#F3D27A"),
        };
        title.AddThemeFontSizeOverride("font_size", 16);
        _offerList.AddChild(title);

        foreach (var offer in offers)
        {
            _offerList.AddChild(CreateOfferCard(offer));
        }
    }

    private Control CreateOfferCard(CampaignOffer offer)
    {
        var panel = new PanelContainer();
        var margin = new MarginContainer();
        margin.AddThemeConstantOverride("margin_left", 12);
        margin.AddThemeConstantOverride("margin_top", 8);
        margin.AddThemeConstantOverride("margin_right", 12);
        margin.AddThemeConstantOverride("margin_bottom", 8);
        panel.AddChild(margin);

        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 6);
        margin.AddChild(box);

        var body = new Label
        {
            Text = offer.BuildCardText(),
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
        };
        body.AddThemeFontSizeOverride("font_size", 14);
        box.AddChild(body);

        var actions = new HBoxContainer
        {
            Alignment = BoxContainer.AlignmentMode.Center,
        };
        actions.AddThemeConstantOverride("separation", 8);
        box.AddChild(actions);

        AddAcceptButton(actions, offer, -30, "-30분");
        AddAcceptButton(actions, offer, 0, "정시");
        AddAcceptButton(actions, offer, 30, "+30분");
        var reject = new Button
        {
            Text = "거절",
            FocusMode = FocusModeEnum.None,
        };
        reject.Pressed += () =>
        {
            OfferRejected?.Invoke(offer.OfferId);
            panel.Visible = false;
        };
        actions.AddChild(reject);

        return panel;
    }

    private void AddAcceptButton(HBoxContainer actions, CampaignOffer offer, int offsetMinutes, string label)
    {
        var button = new Button
        {
            Text = label,
            FocusMode = FocusModeEnum.None,
        };
        button.Pressed += () => OfferAccepted?.Invoke(offer.OfferId, offsetMinutes);
        actions.AddChild(button);
    }
}
