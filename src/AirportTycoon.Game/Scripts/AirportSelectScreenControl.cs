using AirportTycoon.Game.Runtime;
using Godot;

namespace AirportTycoon.Game.Scripts;

public partial class AirportSelectScreenControl : Control
{
    private readonly AirportCardNodes[] _cards = new AirportCardNodes[3];
    private Button _backButton = null!;

    public event Action<string>? AirportSelected;
    public event Action? BackRequested;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Stop;
        _backButton = GetNode<Button>("Root/Header/BackButton");
        _backButton.Pressed += () => BackRequested?.Invoke();

        for (var index = 0; index < _cards.Length; index++)
        {
            var prefix = $"Root/CardRow/Card{index + 1}/Margin/Content";
            var button = GetNode<Button>($"{prefix}/SelectButton");
            var id = string.Empty;
            button.Pressed += () =>
            {
                if (!string.IsNullOrWhiteSpace(id))
                {
                    AirportSelected?.Invoke(id);
                }
            };

            _cards[index] = new AirportCardNodes(
                GetNode<Control>($"Root/CardRow/Card{index + 1}"),
                GetNode<Label>($"{prefix}/TitleLabel"),
                GetNode<Label>($"{prefix}/DifficultyLabel"),
                GetNode<Label>($"{prefix}/FlightCountLabel"),
                GetNode<Label>($"{prefix}/ConstraintLabel"),
                GetNode<Label>($"{prefix}/ReputationLabel"),
                GetNode<Label>($"{prefix}/BestRecordLabel"),
                GetNode<Label>($"{prefix}/UnlockLabel"),
                button,
                value => id = value);
        }
    }

    public void SetCards(IReadOnlyList<CampaignAirportCard> cards)
    {
        for (var index = 0; index < _cards.Length; index++)
        {
            if (index >= cards.Count)
            {
                _cards[index].SetVisible(false);
                continue;
            }

            _cards[index].SetVisible(true);
            _cards[index].SetCard(cards[index]);
        }
    }

    private sealed record AirportCardNodes(
        Control Root,
        Label Title,
        Label Difficulty,
        Label FlightCount,
        Label Constraint,
        Label Reputation,
        Label BestRecord,
        Label Unlock,
        Button SelectButton,
        Action<string> SetAirportId)
    {
        public void SetVisible(bool visible)
        {
            Root.Visible = visible;
        }

        public void SetCard(CampaignAirportCard card)
        {
            SetAirportId(card.AirportId);
            Title.Text = card.Name;
            Difficulty.Text = card.DifficultyLabel;
            FlightCount.Text = card.FlightCountLabel;
            Constraint.Text = card.ConstraintSummary;
            Reputation.Text = card.ReputationSummary;
            BestRecord.Text = card.BestRecordSummary;
            Unlock.Text = card.IsLocked ? card.UnlockCondition : "바로 시작 가능";
            SelectButton.Text = card.IsLocked ? "잠김" : "선택";
            SelectButton.Disabled = card.IsLocked;
        }
    }
}
