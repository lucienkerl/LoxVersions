using System.Diagnostics;
using System.Text.Json;
using Microsoft.Win32;

namespace LoxVersions;

/// <summary>
/// Zustand und Logik (Feed, Download, Installation, Start). Wird auf dem UI-Thread benutzt;
/// async-Fortsetzungen laufen dort über den SynchronizationContext von WinForms.
/// </summary>
public sealed class Store
{
    public static readonly TimeSpan CheckInterval = TimeSpan.FromMinutes(30);

    public List<ConfigVersion> Versions { get; private set; } = new();
    public DateTimeOffset? LastCheck { get; private set; }
    public bool IsChecking { get; private set; }
    public string? LastError { get; set; }
    /// <summary>Version → Fortschritt 0…1</summary>
    public Dictionary<string, double> Downloads { get; } = new();
    /// <summary>Version (oder Dateiname) → Statustext während Prüfung und Installation</summary>
    public Dictionary<string, string> Installing { get; } = new();
    public HashSet<string> Uninstalling { get; } = new();
    /// <summary>Neuere LoxVersions-Version auf GitHub</summary>
    public AppRelease? AppUpdate { get; private set; }
    HashSet<string> runningDirs = new(StringComparer.OrdinalIgnoreCase);

    public event Action? Changed;
    public event Action<string, string>? Notify;
    /// <summary>Die App soll sich beenden (nach Update oder Installation startet die neue Instanz).</summary>
    public event Action? ExitRequested;
    /// <summary>Ein-Klick-Update: null = nichts läuft, 0…1 = Download, &gt; 1 = Austausch.</summary>
    public double? AppUpdateProgress { get; private set; }

    public string BaseDir { get; }
    public string DownloadsDir { get; }
    readonly string registryPath;
    readonly string settingsPath;
    readonly HttpClient http;
    readonly Dictionary<string, CancellationTokenSource> downloadTokens = new();
    Settings settings = new();

    static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
    };

    public Store()
    {
        BaseDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LoxVersions");
        DownloadsDir = Path.Combine(BaseDir, "downloads");
        registryPath = Path.Combine(BaseDir, "registry.json");
        settingsPath = Path.Combine(BaseDir, "settings.json");
        Directory.CreateDirectory(DownloadsDir);

        http = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
        http.DefaultRequestHeaders.UserAgent.ParseAdd($"LoxVersions/{AppUpdater.CurrentVersion}");

        LoadSettings();
        FixRunKey();
        Load();
        RescanLocal();
        UpdateRunning();
    }

    /// <summary>Screenshot-Modus: Beispieldaten, keine Festplatte, kein Netz (siehe Demo.cs).</summary>
    readonly bool isDemo;

    Store(DemoScene scene)
    {
        isDemo = true;
        BaseDir = Path.Combine(Path.GetTempPath(), "LoxVersionsDemo");
        DownloadsDir = Path.Combine(BaseDir, "downloads");
        registryPath = Path.Combine(BaseDir, "registry.json");
        settingsPath = Path.Combine(BaseDir, "settings.json");
        http = new HttpClient();
        settings = new Settings { InstallHintDismissed = scene != DemoScene.First };
        Versions = DemoData.Versions(scene);
        LastCheck = DateTimeOffset.Now.AddMinutes(-4);
        foreach (var (version, progress) in DemoData.Downloads(scene)) Downloads[version] = progress;
        AppUpdate = DemoData.AppUpdate(scene);
        runningDirs = new HashSet<string>(DemoData.Running(scene).Select(Normalize), StringComparer.OrdinalIgnoreCase);
    }

    public static Store Demo(DemoScene scene) => new(scene);

    // ---------- Einstellungen ----------

    sealed class Settings
    {
        public bool AutoDownload { get; set; }
        public bool DeleteZipAfterInstall { get; set; } = true;
        public string? NotifiedAppVersion { get; set; }
        public bool InstallHintDismissed { get; set; }
    }

    // ---------- Installation und Update der App selbst ----------

    /// <summary>Hinweis anzeigen, die App fest zu installieren?</summary>
    public bool ShowInstallHint => !SelfUpdater.IsInstalled && !settings.InstallHintDismissed;

    public void DismissInstallHint()
    {
        settings.InstallHintDismissed = true;
        SaveSettings();
        Changed?.Invoke();
    }

    public void InstallSelf()
    {
        try
        {
            var autostart = LaunchAtLogin;
            SelfUpdater.InstallSelf();
            if (autostart) SetRunKey(SelfUpdater.InstalledExe);
            ExitRequested?.Invoke();
        }
        catch (Exception e)
        {
            LastError = $"Installation: {e.Message}";
            Changed?.Invoke();
        }
    }

    public async Task InstallAppUpdateAsync()
    {
        if (AppUpdate is not { } release || AppUpdateProgress != null) return;
        if (release.DownloadUrl == null) { OpenAppUpdate(releasePage: true); return; }
        AppUpdateProgress = 0;
        Changed?.Invoke();
        var progress = new Progress<double>(p => { AppUpdateProgress = Math.Min(p, 1); Changed?.Invoke(); });
        try
        {
            await SelfUpdater.UpdateAsync(http, release, progress);
            AppUpdateProgress = 2;
            Changed?.Invoke();
            ExitRequested?.Invoke();
        }
        catch (Exception e)
        {
            AppUpdateProgress = null;
            LastError = $"Update: {e.Message}";
            Changed?.Invoke();
        }
    }

    static void SetRunKey(string exe)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey);
        key.SetValue("LoxVersions", $"\"{exe}\"");
    }

    /// <summary>Autostart auf die laufende exe zeigen lassen, wenn er noch auf eine alte Kopie zeigt.</summary>
    void FixRunKey()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            if (key?.GetValue("LoxVersions") is string value && SelfUpdater.IsInstalled
                && !value.Trim('"').Equals(Environment.ProcessPath, StringComparison.OrdinalIgnoreCase))
                SetRunKey(Environment.ProcessPath!);
        }
        catch { /* nicht wichtig */ }
    }

    public bool AutoDownload
    {
        get => settings.AutoDownload;
        set { settings.AutoDownload = value; SaveSettings(); if (value) AutoDownloadMissing(); }
    }

    public bool DeleteZipAfterInstall
    {
        get => settings.DeleteZipAfterInstall;
        set { settings.DeleteZipAfterInstall = value; SaveSettings(); }
    }

    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    public bool LaunchAtLogin
    {
        get
        {
            if (isDemo) return false;
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue("LoxVersions") is string;
        }
        set
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey);
            if (value) key.SetValue("LoxVersions", $"\"{Environment.ProcessPath}\"");
            else key.DeleteValue("LoxVersions", false);
            Changed?.Invoke();
        }
    }

    // ---------- Abfragen für die Oberfläche ----------

    /// <summary>Sichtbar: installiert, gerade veröffentlicht oder in Arbeit. Neueste zuerst.</summary>
    public List<ConfigVersion> VisibleVersions => Versions
        .Where(v => v.IsInstalled || v.IsPublished || Downloads.ContainsKey(v.Version) || Installing.ContainsKey(v.Version))
        .ToList();

    /// <summary>Oben angeheftet: je Kanal (Release, Beta, Test) die aktuell veröffentlichte Version,
    /// sonst die neueste installierte, die diesen Kanal erreicht hat.</summary>
    public List<ConfigVersion> PinnedVersions
    {
        get
        {
            var visible = VisibleVersions;
            var result = new List<ConfigVersion>();
            foreach (var level in new[] { Level.Release, Level.Beta, Level.Test })
            {
                var pick = visible.FirstOrDefault(v => v.CurrentLevels.Contains(level))
                    ?? visible.Where(v => v.IsInstalled && v.HighestLevel == level)
                        .OrderByDescending(v => v.Version, Comparer<string>.Create(VersionNumber.Compare))
                        .FirstOrDefault();
                if (pick != null && !result.Any(r => r.Version == pick.Version)) result.Add(pick);
            }
            return result;
        }
    }

    public string? Published(Level level) => Versions.FirstOrDefault(v => v.CurrentLevels.Contains(level))?.Version;

    public bool IsRunning(ConfigVersion v) => v.InstalledPath != null && runningDirs.Contains(Normalize(v.InstalledPath));

    public bool HasActiveDownloads => Downloads.Count > 0;

    // ---------- Feed ----------

    public async Task CheckAsync()
    {
        if (IsChecking) return;
        IsChecking = true;
        RescanLocal();
        Changed?.Invoke();
        try
        {
            var items = await Feed.FetchAsync(http);
            Apply(items);
            LastCheck = DateTimeOffset.Now;
            LastError = null;
            Save();
            AutoDownloadMissing();
        }
        catch (Exception e)
        {
            LastError = $"Feed: {e.Message}";
        }
        finally
        {
            IsChecking = false;
            Changed?.Invoke();
        }
        await CheckAppUpdateAsync();
    }

    /// <summary>Fehler hier landen nicht in der Fehlerleiste: dann eben beim nächsten Mal.</summary>
    async Task CheckAppUpdateAsync()
    {
        try { AppUpdate = await AppUpdater.NewerReleaseAsync(http); }
        catch { AppUpdate = null; }
        if (AppUpdate is { } release && settings.NotifiedAppVersion != release.Version)
        {
            settings.NotifiedAppVersion = release.Version;
            SaveSettings();
            Notify?.Invoke($"LoxVersions {release.Version} ist verfügbar",
                $"Du nutzt {AppUpdater.CurrentVersion}. Installieren mit einem Klick im Popup.");
        }
        Changed?.Invoke();
    }

    public void OpenAppUpdate(bool releasePage)
    {
        if (AppUpdate is not { } release) return;
        var url = releasePage ? release.PageUrl : release.DownloadUrl ?? release.PageUrl;
        Process.Start(new ProcessStartInfo(url) { UseShellExecute = true })?.Dispose();
    }

    void Apply(List<FeedItem> items)
    {
        var firstRun = LastCheck == null && Versions.All(v => v.History.Count == 0);
        var now = DateTimeOffset.Now;
        var current = new Dictionary<string, List<Level>>();

        foreach (var item in items)
        {
            if (!current.TryGetValue(item.Version, out var levels)) current[item.Version] = levels = new();
            levels.Add(item.Level);

            var entry = Find(item.Version);
            var isNew = entry == null;
            entry ??= Add(item.Version);
            entry.DownloadUrl = item.Url;
            entry.Crc32 = item.Crc32;
            entry.Size = item.Size;

            if (entry.DateOf(item.Level) != null) continue;
            var previousTop = entry.HighestLevel;
            entry.History.Add(new LevelEvent { Level = item.Level, Date = now });
            if (entry.IsInstalled && entry.OriginLevel == null) entry.OriginLevel = item.Level;
            if (firstRun) continue;

            if (previousTop != null && item.Level > previousTop)
                Notify?.Invoke($"{item.Version} ist jetzt {item.Level.Title()}",
                    $"Aufgestiegen von {previousTop.Value.Title()}." + (entry.IsInstalled ? " Bereits installiert." : ""));
            else if (isNew)
                Notify?.Invoke($"Neue {item.Level.Title()}-Version {item.Version}",
                    AutoDownload ? "Wird heruntergeladen." : "Im Menü verfügbar.");
        }

        foreach (var v in Versions)
            v.CurrentLevels = current.TryGetValue(v.Version, out var levels) ? levels.Distinct().OrderBy(l => l).ToList() : new();
        Sort();
    }

    void AutoDownloadMissing()
    {
        if (!AutoDownload) return;
        foreach (var v in Versions.Where(v => v.IsPublished && !v.IsInstalled && v.DownloadUrl != null).ToList())
            Download(v.Version);
    }

    // ---------- Download und Installation ----------

    public async void Download(string version)
    {
        var entry = Find(version);
        if (entry?.DownloadUrl == null || Downloads.ContainsKey(version) || Installing.ContainsKey(version)) return;

        var builder = new UriBuilder(entry.DownloadUrl);
        if (builder.Scheme == "http") { builder.Scheme = "https"; builder.Port = -1; }
        var url = builder.Uri;
        var target = Path.Combine(DownloadsDir, Path.GetFileName(url.LocalPath));
        var cts = new CancellationTokenSource();
        downloadTokens[version] = cts;
        Downloads[version] = 0;
        Changed?.Invoke();

        try
        {
            using (var response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cts.Token))
            {
                if (!response.IsSuccessStatusCode)
                    throw new AppException($"Download antwortet mit HTTP {(int)response.StatusCode}");
                var total = response.Content.Headers.ContentLength ?? entry.Size ?? 0;
                await using var input = await response.Content.ReadAsStreamAsync(cts.Token);
                await using var output = new FileStream(target, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 20, true);
                var buffer = new byte[1 << 20];
                long done = 0;
                var lastPercent = -1;
                int read;
                while ((read = await input.ReadAsync(buffer, cts.Token)) > 0)
                {
                    await output.WriteAsync(buffer.AsMemory(0, read), cts.Token);
                    done += read;
                    var percent = total > 0 ? (int)(done * 100 / total) : 0;
                    if (percent != lastPercent)
                    {
                        lastPercent = percent;
                        Downloads[version] = percent / 100.0;
                        Changed?.Invoke();
                    }
                }
            }
            Downloads.Remove(version);
            downloadTokens.Remove(version);
            await InstallFileAsync(target, version, entry.Size, entry.Crc32, DeleteZipAfterInstall);
        }
        catch (OperationCanceledException)
        {
            TryDelete(target);
        }
        catch (Exception e)
        {
            LastError = $"{version}: {e.Message}";
            TryDelete(target);
        }
        finally
        {
            Downloads.Remove(version);
            downloadTokens.Remove(version);
            cts.Dispose();
            Changed?.Invoke();
        }
    }

    public void CancelDownload(string version)
    {
        if (downloadTokens.TryGetValue(version, out var cts)) cts.Cancel();
    }

    /// <summary>Setup (.zip oder .exe) aus einer anderen Quelle installieren.</summary>
    public Task ImportAsync(string file) => InstallFileAsync(file, null, null, null, false);

    async Task InstallFileAsync(string file, string? expectedVersion, long? size, string? crc, bool deleteAfter)
    {
        var key = expectedVersion ?? Path.GetFileName(file);
        Installing[key] = "Prüfe …";
        Changed?.Invoke();
        try
        {
            var (version, dir) = await Installer.InstallAsync(file, expectedVersion, size, crc, text =>
            {
                Installing[key] = text;
                Changed?.Invoke();
            });
            var entry = Find(version) ?? Add(version);
            entry.InstalledPath = dir;
            entry.InstalledAt = DateTimeOffset.Now;
            entry.IsExternal = false;
            entry.OriginLevel = entry.CurrentLevel ?? entry.HighestLevel;
            Sort();
            Save();
            var label = entry.OriginLevel is { } l ? $" ({l.Title()})" : "";
            Notify?.Invoke($"Loxone Config {version}{label} installiert", "Im Menü startbereit.");
        }
        catch (Exception e)
        {
            LastError = $"{key}: {e.Message}";
        }
        finally
        {
            Installing.Remove(key);
            if (deleteAfter) TryDelete(file);
            Changed?.Invoke();
        }
    }

    // ---------- Starten, Explorer, Deinstallieren ----------

    public void Launch(ConfigVersion v, string? project = null)
    {
        if (v.InstalledPath == null) return;
        var exe = Path.Combine(v.InstalledPath, Installer.ExeName);
        if (project == null && RunningProcess(v) is { } running)
        {
            NativeProcess.BringToFront(running.MainWindowHandle);
            return;
        }
        try
        {
            var info = new ProcessStartInfo(exe) { UseShellExecute = false, WorkingDirectory = v.InstalledPath };
            if (project != null) info.ArgumentList.Add(project);
            Process.Start(info)?.Dispose();
        }
        catch (Exception e)
        {
            LastError = $"Start {v.Version}: {e.Message}";
            Changed?.Invoke();
        }
    }

    public void Reveal(ConfigVersion v)
    {
        if (v.InstalledPath == null) return;
        Process.Start("explorer.exe", $"/select,\"{Path.Combine(v.InstalledPath, Installer.ExeName)}\"")?.Dispose();
    }

    public void OpenFolder()
    {
        var folder = Directory.Exists(Installer.LoxoneRoot) ? Installer.LoxoneRoot : BaseDir;
        Process.Start("explorer.exe", $"\"{folder}\"")?.Dispose();
    }

    /// <summary>Alte Versionen der gewählten Kanäle, die gefahrlos weg können: selbst installiert, nicht laufend,
    /// nicht mehr veröffentlicht, nie Release – und nicht die neueste installierte ihres Kanals.</summary>
    public List<ConfigVersion> CleanupCandidates(IReadOnlyCollection<Level> levels)
    {
        var installed = Versions.Where(v => v.IsInstalled && !v.IsExternal).ToList();
        var newest = installed.Where(v => v.HighestLevel != null)
            .GroupBy(v => v.HighestLevel!.Value)
            .ToDictionary(g => g.Key, g => g.Aggregate((a, b) => VersionNumber.Compare(a.Version, b.Version) >= 0 ? a : b).Version);
        return installed.Where(v => v.HighestLevel is { } level && level != Level.Release && levels.Contains(level)
                && !v.IsPublished && !IsRunning(v) && newest[level] != v.Version)
            .ToList();
    }

    public static long DiskSize(ConfigVersion v)
    {
        if (v.InstalledPath is not { } dir || !Directory.Exists(dir)) return 0;
        try { return new DirectoryInfo(dir).EnumerateFiles("*", SearchOption.AllDirectories).Sum(f => f.Length); }
        catch { return 0; }
    }

    /// <summary>Installierte Versionen, die nie im Feed waren („unbekannt“), nicht laufen und entfernt werden können –
    /// auch fremd installierte Ordner unter …\Loxone.</summary>
    public List<ConfigVersion> UnknownCandidates() => Versions
        .Where(v => v.IsInstalled && v.HighestLevel == null && !IsRunning(v) && !Uninstalling.Contains(v.Version)
            && (!v.IsExternal || Installer.IsDeletableConfigDir(v.InstalledPath!)))
        .ToList();

    public async Task CleanupAsync(List<ConfigVersion> items)
    {
        // eigene: Inno-Uninstaller; fremde (evtl. umbenannte Ordner): Ordner direkt löschen
        var own = items.Where(CanUninstall).ToList();
        var foreign = items.Where(v => v.IsExternal && v.IsInstalled && !IsRunning(v)
                                       && Installer.IsDeletableConfigDir(v.InstalledPath!)).ToList();
        items = own.Concat(foreign).ToList();
        if (items.Count == 0) return;
        foreach (var v in items) Uninstalling.Add(v.Version);
        Changed?.Invoke();
        try
        {
            await Installer.RemoveManyAsync(own.Select(v => v.InstalledPath!).ToList(), foreign.Select(v => v.InstalledPath!).ToList());
        }
        catch (Exception e)
        {
            LastError = $"Aufräumen: {e.Message}";
        }
        finally
        {
            foreach (var v in items)
            {
                Uninstalling.Remove(v.Version);
                if (v.InstalledPath != null && !File.Exists(Path.Combine(v.InstalledPath, Installer.ExeName)))
                {
                    v.InstalledPath = null; v.InstalledAt = null; v.OriginLevel = null; v.IsExternal = false;
                    if (v.History.Count == 0) Versions.Remove(v);
                }
            }
            Save();
            Changed?.Invoke();
        }
    }

    /// <summary>Nur von LoxVersions installierte, nicht laufende Versionen.</summary>
    public bool CanUninstall(ConfigVersion v) => v.IsInstalled && !v.IsExternal && !IsRunning(v) && !Uninstalling.Contains(v.Version);

    public async Task UninstallAsync(ConfigVersion v)
    {
        if (!CanUninstall(v) || v.InstalledPath == null) return;
        Uninstalling.Add(v.Version);
        Changed?.Invoke();
        try
        {
            await Installer.UninstallAsync(v.InstalledPath);
            v.InstalledPath = null;
            v.InstalledAt = null;
            v.OriginLevel = null;
            if (v.History.Count == 0) Versions.Remove(v);
            Save();
        }
        catch (Exception e)
        {
            LastError = $"Deinstallieren {v.Version}: {e.Message}";
        }
        finally
        {
            Uninstalling.Remove(v.Version);
            Changed?.Invoke();
        }
    }

    // ---------- Lokaler Bestand ----------

    /// <summary>Gleicht die Registry mit der Festplatte ab und übernimmt vorhandene Installationen.</summary>
    public void RescanLocal()
    {
        if (isDemo) return;
        foreach (var v in Versions)
        {
            var exeMissing = v.InstalledPath != null && !File.Exists(Path.Combine(v.InstalledPath, Installer.ExeName));
            if (v.IsExternal || exeMissing)
            {
                v.InstalledPath = null;
                v.InstalledAt = null;
                v.OriginLevel = null;
                v.IsExternal = false;
            }
        }
        Versions.RemoveAll(v => !v.IsInstalled && v.History.Count == 0);

        // Eigene Installationen gelten als "eigen", alles andere unter ...\Loxone als "extern".
        foreach (var root in CandidateRoots())
        {
            if (!Directory.Exists(root)) continue;
            foreach (var dir in Directory.EnumerateDirectories(root))
            {
                var exe = Path.Combine(dir, Installer.ExeName);
                if (!File.Exists(exe)) continue;
                if (Installer.ExeVersion(exe) is not { Length: > 0 } version) continue;
                Adopt(version, dir);
            }
        }
        Sort();
        Save();
        UpdateRunning();
    }

    static IEnumerable<string> CandidateRoots()
    {
        yield return Installer.LoxoneRoot;
        yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Loxone");
    }

    void Adopt(string version, string dir)
    {
        var entry = Find(version) ?? Add(version);
        if (entry.InstalledPath != null) return;
        entry.InstalledPath = dir;
        entry.IsExternal = true;
        entry.InstalledAt ??= Directory.GetCreationTime(dir);
        entry.OriginLevel ??= entry.CurrentLevel ?? entry.HighestLevel;
    }

    public void UpdateRunning()
    {
        if (isDemo) return;
        var dirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in Process.GetProcessesByName("LoxoneConfig"))
        {
            using (p)
            {
                if (NativeProcess.ImagePath(p.Id) is { } path && Path.GetDirectoryName(path) is { } dir)
                    dirs.Add(Normalize(dir));
            }
        }
        if (!dirs.SetEquals(runningDirs))
        {
            runningDirs = dirs;
            Changed?.Invoke();
        }
    }

    Process? RunningProcess(ConfigVersion v)
    {
        if (v.InstalledPath == null) return null;
        var target = Normalize(v.InstalledPath);
        foreach (var p in Process.GetProcessesByName("LoxoneConfig"))
        {
            if (NativeProcess.ImagePath(p.Id) is { } path &&
                string.Equals(Normalize(Path.GetDirectoryName(path) ?? ""), target, StringComparison.OrdinalIgnoreCase))
                return p;
            p.Dispose();
        }
        return null;
    }

    // ---------- Speicher ----------

    sealed class RegistryFile
    {
        public List<ConfigVersion> Versions { get; set; } = new();
        public DateTimeOffset? LastCheck { get; set; }
    }

    void Load()
    {
        try
        {
            if (!File.Exists(registryPath)) return;
            var reg = JsonSerializer.Deserialize<RegistryFile>(File.ReadAllText(registryPath), Json);
            if (reg == null) return;
            Versions = reg.Versions;
            LastCheck = reg.LastCheck;
            Sort();
        }
        catch (Exception e)
        {
            LastError = $"registry.json nicht lesbar: {e.Message}";
        }
    }

    void Save()
    {
        if (isDemo) return;
        var tmp = registryPath + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(new RegistryFile { Versions = Versions, LastCheck = LastCheck }, Json));
        File.Move(tmp, registryPath, true);
    }

    void LoadSettings()
    {
        try
        {
            if (File.Exists(settingsPath))
                settings = JsonSerializer.Deserialize<Settings>(File.ReadAllText(settingsPath), Json) ?? new();
        }
        catch { settings = new(); }
    }

    void SaveSettings()
    {
        if (isDemo) return;
        File.WriteAllText(settingsPath, JsonSerializer.Serialize(settings, Json));
        Changed?.Invoke();
    }

    ConfigVersion? Find(string version) => Versions.FirstOrDefault(v => v.Version == version);

    ConfigVersion Add(string version)
    {
        var entry = new ConfigVersion { Version = version };
        Versions.Add(entry);
        return entry;
    }

    void Sort() => Versions.Sort((a, b) => VersionNumber.Compare(b.Version, a.Version));

    static string Normalize(string path) => Path.GetFullPath(path).TrimEnd('\\');

    static void TryDelete(string file)
    {
        try { File.Delete(file); } catch { /* egal */ }
    }
}
