namespace AirportTycoon.Game.Runtime;

public static class ToastExpiryPolicy
{
    public static TimeSpan? GetLifetime(string severity)
    {
        return severity.Trim().ToLowerInvariant() switch
        {
            "info" => TimeSpan.FromSeconds(5),
            "warning" => TimeSpan.FromSeconds(10),
            "error" => null,
            _ => TimeSpan.FromSeconds(10),
        };
    }
}
