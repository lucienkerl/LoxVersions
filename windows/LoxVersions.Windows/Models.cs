using System.Text.Json.Serialization;

namespace LoxVersions;

/// <summary>Update-Level wie in updatecheck.xml. Reihenfolge = Rang (Test &lt; Beta &lt; Release).</summary>
public enum Level { Test = 0, Beta = 1, Release = 2 }

public static class LevelExtensions
{
    public static string Title(this Level level) => level switch
    {
        Level.Test => "Test",
        Level.Beta => "Beta",
        _ => "Release",
    };

    public static Level? FromFeedTag(string tag) => tag.ToLowerInvariant() switch
    {
        "test" => Level.Test,
        "beta" => Level.Beta,
        "release" or "latestrelease" => Level.Release,
        _ => null,
    };
}

/// <summary>Ab wann eine Version auf einem Level veröffentlicht war.</summary>
public sealed class LevelEvent
{
    public Level Level { get; set; }
    public DateTimeOffset Date { get; set; }
}

/// <summary>Eine bekannte Config-Version: aus dem Feed, heruntergeladen oder lokal gefunden.</summary>
public sealed class ConfigVersion
{
    public string Version { get; set; } = "";

    // Aus dem Feed
    public string? DownloadUrl { get; set; }
    public string? Crc32 { get; set; }
    public long? Size { get; set; }
    /// <summary>Erstes Auftreten je Level, chronologisch.</summary>
    public List<LevelEvent> History { get; set; } = new();
    /// <summary>Level, auf denen die Version im letzten Feed veröffentlicht war.</summary>
    public List<Level> CurrentLevels { get; set; } = new();

    // Lokal
    /// <summary>Installationsordner (enthält LoxoneConfig.exe).</summary>
    public string? InstalledPath { get; set; }
    public DateTimeOffset? InstalledAt { get; set; }
    /// <summary>Level beim Download bzw. bei der Übernahme ("geladen als").</summary>
    public Level? OriginLevel { get; set; }
    /// <summary>Nicht von LoxVersions installiert: wird nicht deinstalliert.</summary>
    public bool IsExternal { get; set; }

    [JsonIgnore] public Level? HighestLevel => History.Count == 0 ? null : History.Max(e => e.Level);
    [JsonIgnore] public Level? CurrentLevel => CurrentLevels.Count == 0 ? null : CurrentLevels.Max();
    [JsonIgnore] public bool IsInstalled => InstalledPath != null;
    [JsonIgnore] public bool IsPublished => CurrentLevels.Count > 0;

    /// <summary>Level, von dem die Version aufgestiegen ist (null = nicht aufgestiegen).</summary>
    [JsonIgnore]
    public Level? PromotedFrom
    {
        get
        {
            var from = OriginLevel ?? History.FirstOrDefault()?.Level;
            var top = HighestLevel;
            return from != null && top != null && top > from ? from : null;
        }
    }

    public DateTimeOffset? DateOf(Level level) => History.FirstOrDefault(e => e.Level == level)?.Date;
}

public static class VersionNumber
{
    static int[] Parts(string v) => v.Split('.').Select(p => int.TryParse(p, out var n) ? n : 0).ToArray();

    /// <summary>Negativ, wenn a älter als b ist.</summary>
    public static int Compare(string a, string b)
    {
        var pa = Parts(a);
        var pb = Parts(b);
        for (var i = 0; i < Math.Max(pa.Length, pb.Length); i++)
        {
            var x = i < pa.Length ? pa[i] : 0;
            var y = i < pb.Length ? pb[i] : 0;
            if (x != y) return x.CompareTo(y);
        }
        return 0;
    }
}

public sealed class AppException(string message) : Exception(message);
