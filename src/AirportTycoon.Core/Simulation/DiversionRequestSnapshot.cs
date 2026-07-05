namespace AirportTycoon.Core.Simulation;

public sealed class DiversionRequestSnapshot
{
    public DiversionRequestSnapshot(DiversionRequestDefinition definition, DiversionRequestStatus status, bool isVisible, TimeSpan? assignedSlot)
    {
        Definition = definition ?? throw new ArgumentNullException(nameof(definition));
        Status = status;
        IsVisible = isVisible;
        AssignedSlot = assignedSlot;
    }

    public DiversionRequestDefinition Definition { get; }

    public DiversionRequestStatus Status { get; }

    public bool IsVisible { get; }

    public TimeSpan? AssignedSlot { get; }
}
