using System.Text;
using AirportTycoon.Core.Logging;

namespace AirportTycoon.Game.Runtime;

public static class CrashReportWriter
{
    public static string Write(string sessionDirectory, string context, Exception exception, IEnumerable<SimEventRecord>? recentRecords)
    {
        if (string.IsNullOrWhiteSpace(sessionDirectory))
        {
            throw new ArgumentException("세션 디렉터리는 비어 있을 수 없습니다.", nameof(sessionDirectory));
        }

        ArgumentNullException.ThrowIfNull(exception);

        Directory.CreateDirectory(sessionDirectory);
        var crashPath = Path.Combine(sessionDirectory, "crash.txt");
        using var writer = new StreamWriter(crashPath, append: false, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        writer.WriteLine($"context: {context}");
        writer.WriteLine($"utc: {DateTime.UtcNow:O}");
        writer.WriteLine();
        writer.WriteLine(exception);
        writer.WriteLine();
        writer.WriteLine("last_sim_events:");

        var records = (recentRecords ?? Array.Empty<SimEventRecord>()).ToArray();
        if (records.Length == 0)
        {
            writer.WriteLine("(none)");
        }
        else
        {
            foreach (var record in records)
            {
                writer.WriteLine(record.ToJsonLine());
            }
        }

        return crashPath;
    }
}
