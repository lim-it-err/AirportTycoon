using System.Text.Json;

namespace AirportTycoon.Game.Runtime;

public sealed class CampaignSaveStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
    };

    public CampaignSaveStore(string savePath)
    {
        if (string.IsNullOrWhiteSpace(savePath))
        {
            throw new ArgumentException("세이브 경로는 비어 있을 수 없습니다.", nameof(savePath));
        }

        SavePath = savePath;
    }

    public string SavePath { get; }

    public CampaignSaveLoadResult Load()
    {
        if (!File.Exists(SavePath))
        {
            return CampaignSaveLoadResult.Missing(SavePath);
        }

        try
        {
            using var stream = File.OpenRead(SavePath);
            var save = JsonSerializer.Deserialize<CampaignSaveData>(stream, JsonOptions);
            return save is null
                ? CampaignSaveLoadResult.Corrupt(SavePath, "campaign.json 내용이 비어 있습니다.")
                : CampaignSaveLoadResult.Loaded(SavePath, Normalize(save));
        }
        catch (Exception exception) when (exception is JsonException or IOException or UnauthorizedAccessException)
        {
            return CampaignSaveLoadResult.Corrupt(SavePath, exception.Message);
        }
    }

    public void Save(CampaignSaveData save)
    {
        ArgumentNullException.ThrowIfNull(save);

        var directory = Path.GetDirectoryName(SavePath);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        using var stream = File.Create(SavePath);
        JsonSerializer.Serialize(stream, Normalize(save), JsonOptions);
    }

    private static CampaignSaveData Normalize(CampaignSaveData save)
    {
        var airportId = string.IsNullOrWhiteSpace(save.AirportId)
            ? "GMP"
            : save.AirportId.Trim().ToUpperInvariant();
        var score = Math.Clamp(save.ReputationScore, 0, 100);
        var grade = string.IsNullOrWhiteSpace(save.ReputationGrade)
            ? CampaignSaveData.BuildReputationGrade(score)
            : save.ReputationGrade.Trim();
        var reputations = new Dictionary<string, CampaignAirportProgressSaveData>(StringComparer.OrdinalIgnoreCase);
        if (save.AirportReputations is not null)
        {
            foreach (var item in save.AirportReputations.Values)
            {
                if (string.IsNullOrWhiteSpace(item.AirportId))
                {
                    continue;
                }

                var airportScore = Math.Clamp(item.ReputationScore, 0, 100);
                var airportGrade = string.IsNullOrWhiteSpace(item.ReputationGrade)
                    ? CampaignSaveData.BuildReputationGrade(airportScore)
                    : item.ReputationGrade.Trim();
                var normalizedAirportId = item.AirportId.Trim().ToUpperInvariant();
                reputations[normalizedAirportId] = new CampaignAirportProgressSaveData(normalizedAirportId, airportScore, airportGrade);
            }
        }

        reputations[airportId] = new CampaignAirportProgressSaveData(airportId, score, grade);

        return new CampaignSaveData
        {
            AirportId = airportId,
            DayNumber = Math.Max(1, save.DayNumber),
            ReputationScore = score,
            ReputationGrade = grade,
            NextDaySeed = save.NextDaySeed,
            ActiveContracts = save.ActiveContracts?.ToList() ?? new List<CampaignContractSaveData>(),
            AirportReputations = reputations,
        };
    }
}

public sealed record CampaignSaveLoadResult(
    CampaignSaveLoadStatus Status,
    string SavePath,
    CampaignSaveData? Save,
    string? ErrorMessage)
{
    public static CampaignSaveLoadResult Missing(string savePath)
    {
        return new CampaignSaveLoadResult(CampaignSaveLoadStatus.Missing, savePath, null, null);
    }

    public static CampaignSaveLoadResult Loaded(string savePath, CampaignSaveData save)
    {
        return new CampaignSaveLoadResult(CampaignSaveLoadStatus.Loaded, savePath, save, null);
    }

    public static CampaignSaveLoadResult Corrupt(string savePath, string errorMessage)
    {
        return new CampaignSaveLoadResult(CampaignSaveLoadStatus.Corrupt, savePath, null, errorMessage);
    }
}

public enum CampaignSaveLoadStatus
{
    Missing,
    Loaded,
    Corrupt,
}
