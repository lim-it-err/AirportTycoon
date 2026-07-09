namespace AirportTycoon.Game.Runtime;

public static class AirlineTagPalette
{
    public const string KoreanAir = "#7EB6E8";
    public const string Asiana = "#D9B25C";
    public const string JejuAir = "#E8946B";
    public const string TWay = "#A8C86B";
    public const string JinAir = "#A88BD4";
    public const string Other = "#D48BA6";

    public static string ResolveHex(string flightNumber)
    {
        return ExtractAirlineCode(flightNumber) switch
        {
            "KE" => KoreanAir,
            "OZ" => Asiana,
            "7C" => JejuAir,
            "TW" => TWay,
            "LJ" => JinAir,
            _ => Other,
        };
    }

    public static string ExtractAirlineCode(string flightNumber)
    {
        var normalized = (flightNumber ?? string.Empty).Trim().ToUpperInvariant();
        if (normalized.Length >= 2 && normalized[0] == '7' && normalized[1] == 'C')
        {
            return "7C";
        }

        if (normalized.Length < 2)
        {
            return "OTHER";
        }

        return normalized[..2] switch
        {
            "KE" => "KE",
            "OZ" => "OZ",
            "TW" => "TW",
            "LJ" => "LJ",
            "BX" => "BX",
            _ => "OTHER",
        };
    }
}
