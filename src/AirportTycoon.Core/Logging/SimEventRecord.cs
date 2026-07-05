using System.Text;

namespace AirportTycoon.Core.Logging;

public sealed class SimEventRecord
{
    public SimEventRecord(TimeSpan time, int sequence, string type, IEnumerable<SimEventField>? fields = null)
    {
        if (sequence <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(sequence), "시퀀스는 1 이상이어야 합니다.");
        }

        if (string.IsNullOrWhiteSpace(type))
        {
            throw new ArgumentException("이벤트 타입은 비어 있을 수 없습니다.", nameof(type));
        }

        Time = time;
        Sequence = sequence;
        Type = type;
        Fields = (fields ?? Array.Empty<SimEventField>()).ToArray();
    }

    public TimeSpan Time { get; }

    public int Sequence { get; }

    public string Type { get; }

    public IReadOnlyList<SimEventField> Fields { get; }

    public string ToJsonLine()
    {
        var builder = new StringBuilder();
        builder.Append('{');
        AppendJsonProperty(builder, "t", FormatTime(Time), isFirst: true);
        AppendJsonNumberProperty(builder, "seq", Sequence);
        AppendJsonProperty(builder, "type", Type);

        foreach (var field in Fields)
        {
            AppendField(builder, field);
        }

        builder.Append('}');
        return builder.ToString();
    }

    private static string FormatTime(TimeSpan time)
    {
        var totalHours = (int)Math.Floor(time.TotalHours);
        return $"{totalHours:00}:{time.Minutes:00}:{time.Seconds:00}";
    }

    private static void AppendJsonProperty(StringBuilder builder, string name, string value, bool isFirst = false)
    {
        if (!isFirst)
        {
            builder.Append(',');
        }

        builder.Append('"');
        builder.Append(Escape(name));
        builder.Append("\":\"");
        builder.Append(Escape(value));
        builder.Append('"');
    }

    private static void AppendJsonNumberProperty(StringBuilder builder, string name, object value)
    {
        builder.Append(',');
        builder.Append('"');
        builder.Append(Escape(name));
        builder.Append("\":");
        builder.Append(value);
    }

    private static void AppendJsonBooleanProperty(StringBuilder builder, string name, bool value)
    {
        builder.Append(',');
        builder.Append('"');
        builder.Append(Escape(name));
        builder.Append("\":");
        builder.Append(value ? "true" : "false");
    }

    private static void AppendField(StringBuilder builder, SimEventField field)
    {
        switch (field.FieldType)
        {
            case SimEventFieldType.String:
                AppendJsonProperty(builder, field.Name, field.ToDisplayString());
                break;
            case SimEventFieldType.Number:
                AppendJsonNumberProperty(builder, field.Name, field.ToDisplayString());
                break;
            case SimEventFieldType.Boolean:
                AppendJsonBooleanProperty(builder, field.Name, (bool)field.Value);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(field), field.FieldType, "지원하지 않는 이벤트 필드 타입입니다.");
        }
    }

    private static string Escape(string value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        var builder = new StringBuilder(value.Length);
        foreach (var character in value)
        {
            switch (character)
            {
                case '\\':
                    builder.Append("\\\\");
                    break;
                case '"':
                    builder.Append("\\\"");
                    break;
                case '\r':
                    builder.Append("\\r");
                    break;
                case '\n':
                    builder.Append("\\n");
                    break;
                case '\t':
                    builder.Append("\\t");
                    break;
                default:
                    builder.Append(character);
                    break;
            }
        }

        return builder.ToString();
    }
}
