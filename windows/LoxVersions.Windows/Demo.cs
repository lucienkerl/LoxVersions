namespace LoxVersions;

// Screenshot-Modus mit Beispieldaten für README und Projektseite.
//
//   LoxVersions.exe --render-screenshots <Ordner>
//
// Rendert jede Szene als PNG und beendet sich. Liest und schreibt keine echten Daten:
// der Store läuft im Demo-Modus ohne Festplatte, Netz und Timer.
// Der Workflow .github/workflows/screenshots.yml ruft das bei jeder App-Änderung auf.

public enum DemoScene { Overview, Download, Update, First }

static class DemoData
{
    static DateTimeOffset Day(int offset) => DateTimeOffset.Now.Date.AddDays(offset).AddHours(10);

    static ConfigVersion Version(string v, (Level Level, int Day)[] history, Level[]? current = null,
        Level? origin = null, int? installed = null, bool external = false)
    {
        var c = new ConfigVersion
        {
            Version = v,
            History = history.Select(h => new LevelEvent { Level = h.Level, Date = Day(h.Day) }).ToList(),
            CurrentLevels = (current ?? []).ToList(),
            OriginLevel = origin,
            IsExternal = external,
            Size = 52_000_000,
            DownloadUrl = $"https://updatefiles.loxone.com/windows/demo/{v}.zip",
        };
        if (installed is { } day)
        {
            c.InstalledPath = $@"C:\Program Files (x86)\Loxone\LoxoneConfig{v}";
            c.InstalledAt = Day(day);
        }
        return c;
    }

    /// <summary>Versionen der Szene, neueste zuerst.</summary>
    public static List<ConfigVersion> Versions(DemoScene scene)
    {
        switch (scene)
        {
            case DemoScene.First:
                return
                [
                    Version("17.4.12.21", [(Level.Test, -1)], [Level.Test]),
                    Version("17.4.11.30", [(Level.Test, -20), (Level.Beta, -6)], [Level.Beta]),
                    Version("17.3.12.11", [(Level.Beta, -30), (Level.Release, -9)], [Level.Release]),
                ];
            case DemoScene.Download:
                var rest = Versions(DemoScene.Overview);
                foreach (var v in rest) v.CurrentLevels.Remove(Level.Test);
                return [Version("17.4.12.24", [(Level.Test, 0)], [Level.Test]), .. rest];
            default:
                return
                [
                    Version("17.4.12.21", [(Level.Test, -1)], [Level.Test], Level.Test, -1),
                    Version("17.4.12.18", [(Level.Test, -3)], null, Level.Test, -3),
                    Version("17.4.12.15", [(Level.Test, -6)], null, Level.Test, -6),
                    Version("17.4.11.30", [(Level.Test, -20), (Level.Beta, -6)], [Level.Beta], Level.Test, -20),
                    Version("17.3.12.11", [(Level.Beta, -30), (Level.Release, -9)], [Level.Release], Level.Beta, -30),
                    Version("17.3.11.23", [(Level.Beta, -60), (Level.Release, -45)], null, Level.Release, -45),
                    Version("17.2.10.21", [], null, null, -120, external: true),
                ];
        }
    }

    public static IEnumerable<string> Running(DemoScene scene) => scene == DemoScene.First ? []
        : Versions(scene).Where(v => v.Version is "17.4.12.21" or "17.3.12.11").Select(v => v.InstalledPath!);

    public static Dictionary<string, double> Downloads(DemoScene scene) =>
        scene == DemoScene.Download ? new() { ["17.4.12.24"] = 0.42 } : new();

    /// <summary>Nächste Nebenversion der laufenden App, damit der Hinweis plausibel aussieht.</summary>
    public static AppRelease? AppUpdate(DemoScene scene)
    {
        if (scene != DemoScene.Update) return null;
        var parts = AppUpdater.CurrentVersion.Split('.').Select(p => int.TryParse(p, out var n) ? n : 0).ToArray();
        var next = parts.Length >= 2 ? $"{parts[0]}.{parts[1] + 1}.0" : "2.0.0";
        return new AppRelease(next, "https://github.com/lucienkerl/LoxVersions/releases", null);
    }
}

static class ScreenshotRenderer
{
    public static void Run(string dir)
    {
        Directory.CreateDirectory(dir);
        foreach (var scene in Enum.GetValues<DemoScene>())
        {
            var store = Store.Demo(scene);
            using var popup = new PopupForm(store);
            var path = Path.Combine(dir, $"windows-{scene.ToString().ToLowerInvariant()}.png");
            popup.RenderTo(path);
            Console.WriteLine(path);
        }
    }
}
