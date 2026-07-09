using Godot;

namespace AirportTycoon.Game.Scripts;

public partial class TitleScreenControl : Control
{
    private Button _continueButton = null!;
    private Button _newCampaignButton = null!;
    private Button _freeDayButton = null!;
    private Button _quitButton = null!;
    private Label _continueSummaryLabel = null!;
    private Label _versionLabel = null!;

    public event Action? ContinueRequested;
    public event Action? NewCampaignRequested;
    public event Action? FreeDayRequested;
    public event Action? QuitRequested;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Stop;
        _continueButton = GetNode<Button>("Root/Panel/Margin/Content/Actions/ContinueButton");
        _newCampaignButton = GetNode<Button>("Root/Panel/Margin/Content/Actions/NewCampaignButton");
        _freeDayButton = GetNode<Button>("Root/Panel/Margin/Content/Actions/FreeDayButton");
        _quitButton = GetNode<Button>("Root/Panel/Margin/Content/Actions/QuitButton");
        _continueSummaryLabel = GetNode<Label>("Root/Panel/Margin/Content/ContinueSummaryLabel");
        _versionLabel = GetNode<Label>("VersionLabel");

        _continueButton.Pressed += () => ContinueRequested?.Invoke();
        _newCampaignButton.Pressed += () => NewCampaignRequested?.Invoke();
        _freeDayButton.Pressed += () => FreeDayRequested?.Invoke();
        _quitButton.Pressed += () => QuitRequested?.Invoke();
    }

    public void SetState(bool hasSave, string? saveSummary, string runtimeVersion, bool showFreeDay = true)
    {
        _continueButton.Visible = hasSave;
        _freeDayButton.Visible = showFreeDay;
        _continueSummaryLabel.Visible = hasSave || !string.IsNullOrWhiteSpace(saveSummary);
        _continueSummaryLabel.Text = string.IsNullOrWhiteSpace(saveSummary)
            ? "저장된 캠페인 없음"
            : saveSummary;
        _versionLabel.Text = $"v{runtimeVersion}";
    }
}
