namespace AirportTycoon.Core.Build;

public static class VersionFileReader
{
    public static string ReadVersion(string repositoryRoot)
    {
        if (string.IsNullOrWhiteSpace(repositoryRoot))
        {
            throw new ArgumentException("저장소 루트 경로는 비어 있을 수 없습니다.", nameof(repositoryRoot));
        }

        var versionPath = Path.Combine(repositoryRoot, "VERSION");
        if (!File.Exists(versionPath))
        {
            throw new FileNotFoundException("VERSION 파일을 찾지 못했습니다.", versionPath);
        }

        return File.ReadAllText(versionPath).Trim();
    }
}
