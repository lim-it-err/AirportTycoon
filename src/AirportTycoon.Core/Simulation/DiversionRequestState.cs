namespace AirportTycoon.Core.Simulation;

internal sealed class DiversionRequestState
{
    public DiversionRequestState(DiversionRequestDefinition definition)
    {
        Definition = definition ?? throw new ArgumentNullException(nameof(definition));
    }

    public DiversionRequestDefinition Definition { get; }

    public DiversionRequestStatus Status { get; set; } = DiversionRequestStatus.Pending;

    public bool RequestEmitted { get; set; }

    public TimeSpan? AssignedSlot { get; set; }
}
