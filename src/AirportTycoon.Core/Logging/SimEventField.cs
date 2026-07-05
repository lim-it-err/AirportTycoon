using System.Globalization;

namespace AirportTycoon.Core.Logging;

public sealed class SimEventField
{
    private SimEventField(string name, object value, SimEventFieldType fieldType)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException("필드 이름은 비어 있을 수 없습니다.", nameof(name));
        }

        Name = name;
        Value = value;
        FieldType = fieldType;
    }

    public string Name { get; }

    public object Value { get; }

    public SimEventFieldType FieldType { get; }

    public static SimEventField FromValue(string name, object? value)
    {
        if (value is null)
        {
            return FromString(name, string.Empty);
        }

        return value switch
        {
            string stringValue => FromString(name, stringValue),
            bool boolValue => FromBoolean(name, boolValue),
            byte byteValue => FromNumber(name, byteValue),
            short shortValue => FromNumber(name, shortValue),
            int intValue => FromNumber(name, intValue),
            long longValue => FromNumber(name, longValue),
            float floatValue => FromNumber(name, floatValue),
            double doubleValue => FromNumber(name, doubleValue),
            decimal decimalValue => FromNumber(name, decimalValue),
            _ => FromString(name, Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty),
        };
    }

    public static SimEventField FromString(string name, string value)
    {
        return new SimEventField(name, value ?? string.Empty, SimEventFieldType.String);
    }

    public static SimEventField FromNumber(string name, IFormattable value)
    {
        return new SimEventField(name, value, SimEventFieldType.Number);
    }

    public static SimEventField FromBoolean(string name, bool value)
    {
        return new SimEventField(name, value, SimEventFieldType.Boolean);
    }

    public string ToDisplayString()
    {
        return Value switch
        {
            IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
            _ => Value.ToString() ?? string.Empty,
        };
    }
}
