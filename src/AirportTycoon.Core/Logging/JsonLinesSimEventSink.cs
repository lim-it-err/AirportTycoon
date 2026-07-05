using System.Text;

namespace AirportTycoon.Core.Logging;

public sealed class JsonLinesSimEventSink : SequencedSimEventSink, IDisposable
{
    private readonly StreamWriter _writer;

    public JsonLinesSimEventSink(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath))
        {
            throw new ArgumentException("파일 경로는 비어 있을 수 없습니다.", nameof(filePath));
        }

        var directory = Path.GetDirectoryName(filePath);
        if (string.IsNullOrWhiteSpace(directory))
        {
            throw new ArgumentException("상위 디렉터리가 없는 경로입니다.", nameof(filePath));
        }

        Directory.CreateDirectory(directory);
        FilePath = filePath;
        _writer = new StreamWriter(filePath, append: false, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }

    public string FilePath { get; }

    protected override void WriteRecord(SimEventRecord record)
    {
        _writer.WriteLine(record.ToJsonLine());
        _writer.Flush();
    }

    public void Dispose()
    {
        _writer.Dispose();
    }
}
