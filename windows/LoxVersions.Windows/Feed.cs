using System.Xml.Linq;

namespace LoxVersions;

/// <summary>Windows-Eintrag der Loxone Config aus updatecheck.xml (direkt unter dem Wurzelelement).</summary>
public sealed record FeedItem(Level Level, string Version, string Url, string? Crc32, long? Size);

public static class Feed
{
    public static readonly Uri Url = new("https://update.loxone.com/updatecheck.xml");

    public static async Task<List<FeedItem>> FetchAsync(HttpClient http, CancellationToken ct = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, Url);
        request.Headers.CacheControl = new System.Net.Http.Headers.CacheControlHeaderValue { NoCache = true };
        using var response = await http.SendAsync(request, ct);
        if (!response.IsSuccessStatusCode)
            throw new AppException($"Update-Feed antwortet mit HTTP {(int)response.StatusCode}");
        return Parse(await response.Content.ReadAsStringAsync(ct));
    }

    public static List<FeedItem> Parse(string xml)
    {
        XDocument doc;
        try { doc = XDocument.Parse(xml); }
        catch (Exception e) { throw new AppException($"Update-Feed nicht lesbar: {e.Message}"); }

        var items = new List<FeedItem>();
        var seen = new HashSet<string>();
        foreach (var el in doc.Root?.Elements() ?? [])
        {
            if (LevelExtensions.FromFeedTag(el.Name.LocalName) is not { } level) continue;
            var path = (string?)el.Attribute("Path");
            var version = (string?)el.Attribute("Version");
            if (path == null || version == null) continue;
            // Nur die Windows-Config: .../LoxConfig/LoxoneConfigSetup_XXXXXXXX.zip
            if (!path.Contains("/LoxConfig/", StringComparison.OrdinalIgnoreCase) ||
                !path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) continue;
            long? size = long.TryParse((string?)el.Attribute("Filesize"), out var s) ? s : null;
            if (seen.Add($"{level}|{version}"))
                items.Add(new FeedItem(level, version, path, (string?)el.Attribute("crc32"), size));
        }
        return items;
    }
}
