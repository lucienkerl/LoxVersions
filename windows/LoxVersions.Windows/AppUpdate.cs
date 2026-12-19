using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace LoxVersions;

/// <summary>Neueres LoxVersions-Release auf GitHub.</summary>
public sealed record AppRelease(string Version, string PageUrl, string? DownloadUrl);

/// <summary>Prüft https://github.com/lucienkerl/LoxVersions/releases auf eine neuere Version.</summary>
public static class AppUpdater
{
    const string LatestUrl = "https://api.github.com/repos/lucienkerl/LoxVersions/releases/latest";

    public static string CurrentVersion
    {
        get
        {
            var v = Assembly.GetEntryAssembly()?.GetName().Version;
            return v == null ? "0" : $"{v.Major}.{v.Minor}.{Math.Max(v.Build, 0)}";
        }
    }

    /// <summary>Passende exe für diesen Rechner, z. B. "-win-arm64.exe".</summary>
    static string AssetSuffix => RuntimeInformation.ProcessArchitecture == Architecture.Arm64 ? "-win-arm64.exe" : "-win-x64.exe";

    /// <summary>null, wenn es nichts Neueres gibt (oder noch kein Release existiert).</summary>
    public static async Task<AppRelease?> NewerReleaseAsync(HttpClient http, CancellationToken ct = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, LatestUrl);
        request.Headers.Accept.ParseAdd("application/vnd.github+json");
        using var response = await http.SendAsync(request, ct);
        if (response.StatusCode == System.Net.HttpStatusCode.NotFound) return null;
        if (!response.IsSuccessStatusCode) throw new AppException($"GitHub antwortet mit HTTP {(int)response.StatusCode}");

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        var root = doc.RootElement;
        var tag = root.GetProperty("tag_name").GetString() ?? "";
        var version = tag.TrimStart('v', 'V');
        if (VersionNumber.Compare(version, CurrentVersion) <= 0) return null;

        string? download = null;
        foreach (var asset in root.GetProperty("assets").EnumerateArray())
        {
            var name = asset.GetProperty("name").GetString() ?? "";
            if (name.EndsWith(AssetSuffix, StringComparison.OrdinalIgnoreCase))
                download = asset.GetProperty("browser_download_url").GetString();
        }
        return new AppRelease(version, root.GetProperty("html_url").GetString() ?? "https://github.com/lucienkerl/LoxVersions/releases", download);
    }
}
