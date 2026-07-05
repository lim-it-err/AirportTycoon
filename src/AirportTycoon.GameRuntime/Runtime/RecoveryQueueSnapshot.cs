namespace AirportTycoon.Game.Runtime;

public sealed class RecoveryQueueSnapshot
{
    public RecoveryQueueSnapshot(bool isActive, int availableSlotsNextThirtyMinutes, IEnumerable<RecoveryQueueItem> items)
    {
        IsActive = isActive;
        AvailableSlotsNextThirtyMinutes = availableSlotsNextThirtyMinutes;
        Items = (items ?? throw new ArgumentNullException(nameof(items))).ToArray();
    }

    public bool IsActive { get; }

    public int AvailableSlotsNextThirtyMinutes { get; }

    public IReadOnlyList<RecoveryQueueItem> Items { get; }
}
