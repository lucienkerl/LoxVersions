using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace LoxVersions;

/// <summary>Neueres LoxVersions-Release auf GitHub.</summary>
public sealed record AppRelease(string Version, string PageUrl, string? DownloadUrl,
    string? AssetName = null, string? SumsUrl = null);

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

        string? download = null, assetName = null, sums = null;
        foreach (var asset in root.GetProperty("assets").EnumerateArray())
        {
            var name = asset.GetProperty("name").GetString() ?? "";
            var url = asset.GetProperty("browser_download_url").GetString();
            if (name.EndsWith(AssetSuffix, StringComparison.OrdinalIgnoreCase)
                && (download == null || !name.Any(char.IsDigit))) // bevorzugt Namen ohne Version
            {
                download = url; assetName = name;
            }
            if (name.Equals("SHA256SUMS.txt", StringComparison.OrdinalIgnoreCase)) sums = url;
        }
        return new AppRelease(version, root.GetProperty("html_url").GetString() ?? "https://github.com/lucienkerl/LoxVersions/releases",
            download, assetName, sums);
    }
}

/// <summary>
/// Fester Installationsort und Ein-Klick-Update.
/// Eine laufende exe kann unter Windows nicht überschrieben, aber umbenannt werden:
/// alte exe → LoxVersions.old.exe, neue exe an ihre Stelle, neu starten.
/// </summary>
public static class SelfUpdater
{
    public static string InstallDir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "LoxVersions");
    public static string InstalledExe => Path.Combine(InstallDir, "LoxVersions.exe");
    static string StartMenuLink => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.Programs), "LoxVersions.lnk");

    static string CurrentExe => Environment.ProcessPath ?? throw new AppException("Pfad der App unbekannt");

    /// <summary>Läuft die App aus dem festen Installationsordner?</summary>
    public static bool IsInstalled =>
        string.Equals(Path.GetFullPath(CurrentExe), Path.GetFullPath(InstalledExe), StringComparison.OrdinalIgnoreCase);

    /// <summary>Kopiert die laufende exe nach %LOCALAPPDATA%\Programs\LoxVersions, legt den
    /// Startmenü-Eintrag an und startet die installierte Kopie (die alte Instanz beendet sich danach).</summary>
    public static void InstallSelf()
    {
        Directory.CreateDirectory(InstallDir);
        File.Copy(CurrentExe, InstalledExe, overwrite: true);
        CreateShortcut(StartMenuLink, InstalledExe);
        RelaunchAndWait(InstalledExe);
    }

    /// <summary>Startmenü-Eintrag nach dem Update/der Installation sicherstellen.</summary>
    public static void EnsureShortcut()
    {
        if (IsInstalled && !File.Exists(StartMenuLink))
        {
            try { CreateShortcut(StartMenuLink, InstalledExe); } catch { /* nicht wichtig */ }
        }
    }

    /// <summary>Lädt die neue exe, prüft SHA-256 und Version, tauscht sie gegen die laufende
    /// und startet sie. Danach muss sich die App beenden.</summary>
    public static async Task UpdateAsync(HttpClient http, AppRelease release, IProgress<double> progress, CancellationToken ct = default)
    {
        if (release.DownloadUrl is null || release.AssetName is null) throw new AppException("Release enthält keine passende exe");
        if (release.SumsUrl is null) throw new AppException("Release enthält keine SHA256SUMS.txt");
        var exe = CurrentExe;
        var dir = Path.GetDirectoryName(exe)!;
        var fresh = Path.Combine(dir, "LoxVersions.new.exe");
        var old = Path.Combine(dir, "LoxVersions.old.exe");

        // erwartete Prüfsumme
        var sums = await http.GetStringAsync(release.SumsUrl, ct);
        var expected = sums.Split('\n')
            .Select(l => l.Trim().Split(' ', 2, StringSplitOptions.RemoveEmptyEntries))
            .Where(p => p.Length == 2 && p[1].TrimStart('*', ' ').Equals(release.AssetName, StringComparison.OrdinalIgnoreCase))
            .Select(p => p[0].ToLowerInvariant()).FirstOrDefault()
            ?? throw new AppException($"Keine Prüfsumme für {release.AssetName}");

        // laden
        try
        {
            using (var response = await http.GetAsync(release.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, ct))
            {
                response.EnsureSuccessStatusCode();
                var total = response.Content.Headers.ContentLength ?? 0;
                await using var input = await response.Content.ReadAsStreamAsync(ct);
                await using var output = File.Create(fresh);
                var buffer = new byte[81920];
                long done = 0; int n;
                while ((n = await input.ReadAsync(buffer, ct)) > 0)
                {
                    await output.WriteAsync(buffer.AsMemory(0, n), ct);
                    done += n;
                    if (total > 0) progress.Report((double)done / total);
                }
            }

            // prüfen
            string actual;
            await using (var file = File.OpenRead(fresh))
                actual = Convert.ToHexString(await System.Security.Cryptography.SHA256.HashDataAsync(file, ct)).ToLowerInvariant();
            if (actual != expected) throw new AppException("Prüfsumme des Updates stimmt nicht");
            var info = FileVersionInfo.GetVersionInfo(fresh);
            var got = $"{info.FileMajorPart}.{info.FileMinorPart}.{info.FileBuildPart}";
            if (got != release.Version) throw new AppException($"Update enthält {got} statt {release.Version}");
        }
        catch
        {
            TryDelete(fresh);
            throw;
        }

        // austauschen (bei Fehler zurückrollen)
        TryDelete(old);
        File.Move(exe, old);
        try { File.Move(fresh, exe); }
        catch
        {
            File.Move(old, exe);
            TryDelete(fresh);
            throw;
        }
        RelaunchAndWait(exe);
    }

    /// <summary>Beim Start: Reste eines Updates entfernen (die alte Instanz ist dann beendet).</summary>
    public static void CleanupAfterUpdate()
    {
        var dir = Path.GetDirectoryName(Environment.ProcessPath ?? "");
        if (string.IsNullOrEmpty(dir)) return;
        TryDelete(Path.Combine(dir, "LoxVersions.old.exe"));
        TryDelete(Path.Combine(dir, "LoxVersions.new.exe"));
    }

    /// <summary>Startet <paramref name="exe"/>, die mit --after auf das Ende dieser Instanz wartet.</summary>
    static void RelaunchAndWait(string exe) =>
        Process.Start(new ProcessStartInfo(exe, $"--after {Environment.ProcessId}") { UseShellExecute = false })?.Dispose();

    static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { /* später erneut */ }
    }

    static void CreateShortcut(string link, string target)
    {
        var type = Type.GetTypeFromProgID("WScript.Shell") ?? throw new AppException("WScript.Shell fehlt");
        dynamic shell = Activator.CreateInstance(type)!;
        try
        {
            dynamic shortcut = shell.CreateShortcut(link);
            shortcut.TargetPath = target;
            shortcut.WorkingDirectory = Path.GetDirectoryName(target);
            shortcut.Description = "Loxone-Config-Versionen verwalten";
            shortcut.Save();
            System.Runtime.InteropServices.Marshal.FinalReleaseComObject(shortcut);
        }
        finally { System.Runtime.InteropServices.Marshal.FinalReleaseComObject(shell); }
    }
}
