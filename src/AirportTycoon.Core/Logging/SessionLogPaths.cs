namespace AirportTycoon.Core.Logging;

public static class SessionLogPaths
{
    public static string CreateSessionDirectory(string rootDirectory, string sessionId)
    {
        if (string.IsNullOrWhiteSpace(rootDirectory))
        {
            throw new ArgumentException("로그 루트 경로는 비어 있을 수 없습니다.", nameof(rootDirectory));
        }

        if (string.IsNullOrWhiteSpace(sessionId))
        {
            throw new ArgumentException("세션 ID는 비어 있을 수 없습니다.", nameof(sessionId));
        }

        var sessionDirectory = Path.Combine(rootDirectory, $"session-{sessionId}");
        Directory.CreateDirectory(sessionDirectory);
        return sessionDirectory;
    }

    public static string GetSimLogPath(string rootDirectory, string sessionId)
    {
        return Path.Combine(CreateSessionDirectory(rootDirectory, sessionId), "sim.jsonl");
    }
}
