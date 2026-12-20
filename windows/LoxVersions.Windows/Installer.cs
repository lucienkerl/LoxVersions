using System.ComponentModel;
using System.Diagnostics;
using System.IO.Compression;

namespace LoxVersions;

/// <summary>Prüft und installiert ein Loxone-Config-Setup still in einen eigenen Ordner pro Version.</summary>
public static class Installer
{
    public const string ExeName = "LoxoneConfig.exe";

    /// <summary>Standardordner des Loxone-Setups: C:\Program Files (x86)\Loxone</summary>
    public static string LoxoneRoot =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Loxone");

    /// <summary>Gleiches Schema wie das Loxone-Setup selbst: LoxoneConfig&lt;Version&gt;</summary>
    public static string TargetDir(string version) => Path.Combine(LoxoneRoot, "LoxoneConfig" + version);

    public static string? ExeVersion(string exe)
    {
        try { return FileVersionInfo.GetVersionInfo(exe).FileVersion?.Trim(); }
        catch { return null; }
    }

    /// <summary>
    /// Installiert aus einer ZIP (wie im Feed) oder direkt aus einer Setup-exe.
    /// Wirft bei jedem Prüffehler; die Installation selbst übernimmt das Loxone-Setup (UAC-Abfrage).
    /// </summary>
    public static async Task<(string Version, string Dir)> InstallAsync(
        string file, string? expectedVersion, long? expectedSize, string? expectedCrc,
        Action<string> status, CancellationToken ct = default)
    {
        // 1. Größe und CRC32 gegen den Feed prüfen
        if (expectedSize is { } size && new FileInfo(file).Length != size)
            throw new AppException($"Dateigröße stimmt nicht ({new FileInfo(file).Length} statt {size} Bytes)");
        if (expectedCrc != null && uint.TryParse(expectedCrc, System.Globalization.NumberStyles.HexNumber, null, out var want))
        {
            status("Prüfe …");
            var got = await Crc32.OfFileAsync(file, ct);
            if (got != want) throw new AppException($"CRC32 stimmt nicht ({got:x} statt {expectedCrc})");
        }

        var temp = Path.Combine(Path.GetTempPath(), "LoxVersions-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temp);
        try
        {
            // 2. Setup aus der ZIP holen
            string setup;
            if (file.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            {
                status("Entpacke …");
                setup = await Task.Run(() =>
                {
                    using var zip = ZipFile.OpenRead(file);
                    var entry = zip.Entries.FirstOrDefault(e => e.Name.Equals("LoxoneConfigSetup.exe", StringComparison.OrdinalIgnoreCase))
                                ?? zip.Entries.FirstOrDefault(e => e.Name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                                ?? throw new AppException("In der ZIP wurde kein Setup gefunden");
                    var target = Path.Combine(temp, entry.Name);
                    entry.ExtractToFile(target);
                    return target;
                }, ct);
            }
            else
            {
                setup = file;
            }

            // 3. Nur von Loxone signierte Setups
            status("Prüfe Signatur …");
            if (!await Task.Run(() => Authenticode.IsSignedByLoxone(setup), ct))
                throw new AppException("Setup ist nicht gültig von Loxone signiert");

            var version = ExeVersion(setup) ?? throw new AppException("Version des Setups nicht lesbar");
            if (expectedVersion != null && expectedVersion != version)
                throw new AppException($"Setup enthält {version} statt {expectedVersion}");

            // 4. Still installieren (ohne Desktop- und Startmenü-Verknüpfungen, ohne Autostart der Config)
            var dir = TargetDir(version);
            var log = Path.Combine(temp, "setup.log");
            status("Installiere …");
            var info = new ProcessStartInfo(setup)
            {
                UseShellExecute = true,
                Verb = "runas",
                Arguments = $"/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /NOICONS /TASKS=\"\" /DIR=\"{dir}\" /LOG=\"{log}\"",
            };
            Process process;
            try
            {
                process = Process.Start(info) ?? throw new AppException("Setup konnte nicht gestartet werden");
            }
            catch (Win32Exception e) when (e.NativeErrorCode == 1223)
            {
                throw new AppException("Installation abgebrochen (keine Administratorrechte erteilt)");
            }
            using (process)
            {
                await process.WaitForExitAsync(ct);
                if (process.ExitCode != 0)
                    throw new AppException($"Setup endete mit Fehlercode {process.ExitCode}");
            }

            // 5. Ergebnis prüfen
            var exe = Path.Combine(dir, ExeName);
            if (!File.Exists(exe)) throw new AppException($"Nach der Installation fehlt {exe}");
            if (ExeVersion(exe) != version) throw new AppException($"Installierte Version ist {ExeVersion(exe)} statt {version}");
            if (!Authenticode.IsSignedByLoxone(exe)) throw new AppException("Installierte Config ist nicht gültig signiert");
            return (version, dir);
        }
        finally
        {
            try { Directory.Delete(temp, true); } catch { /* aufräumen ist optional */ }
        }
    }

    /// <summary>Deinstalliert über den Inno-Uninstaller der jeweiligen Version (UAC-Abfrage).</summary>
    public static async Task UninstallAsync(string dir, CancellationToken ct = default)
    {
        var uninstaller = Path.Combine(dir, "unins000.exe");
        if (!File.Exists(uninstaller)) throw new AppException("Deinstallationsprogramm nicht gefunden");
        var info = new ProcessStartInfo(uninstaller)
        {
            UseShellExecute = true,
            Verb = "runas",
            Arguments = "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART",
        };
        try
        {
            using var process = Process.Start(info);
            if (process != null) await process.WaitForExitAsync(ct);
        }
        catch (Win32Exception e) when (e.NativeErrorCode == 1223)
        {
            throw new AppException("Deinstallation abgebrochen (keine Administratorrechte erteilt)");
        }
        // Der Inno-Uninstaller arbeitet in einer Kopie weiter: warten, bis die exe weg ist.
        var exe = Path.Combine(dir, ExeName);
        for (var i = 0; i < 240 && File.Exists(exe); i++) await Task.Delay(500, ct);
        if (File.Exists(exe)) throw new AppException("Deinstallation nicht abgeschlossen");
    }

    /// <summary>Mehrere Versionen nacheinander deinstallieren – mit nur einer UAC-Abfrage.
    /// Ein Skript ruft je Ordner den Inno-Uninstaller auf und wartet, bis dessen exe weg ist.</summary>
    public static Task UninstallManyAsync(IReadOnlyList<string> dirs, CancellationToken ct = default)
        => RemoveManyAsync(dirs, [], ct);

    /// <summary>Darf dieser Ordner direkt gelöscht werden? Nur ein Unterordner direkt in …\Loxone mit LoxoneConfig.exe.</summary>
    public static bool IsDeletableConfigDir(string dir)
    {
        var full = Path.GetFullPath(dir).TrimEnd('\\');
        var parent = Path.GetDirectoryName(full);
        var roots = new[] { Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.ProgramFiles }
            .Select(f => Path.Combine(Environment.GetFolderPath(f), "Loxone"));
        return parent != null && roots.Any(r => parent.Equals(r, StringComparison.OrdinalIgnoreCase))
            && File.Exists(Path.Combine(full, ExeName));
    }

    /// <summary>Mit einer UAC-Abfrage: <paramref name="uninstallDirs"/> per Inno-Uninstaller entfernen,
    /// <paramref name="deleteDirs"/> (fremd installierte, evtl. umbenannte Ordner) direkt löschen.</summary>
    public static async Task RemoveManyAsync(IReadOnlyList<string> uninstallDirs, IReadOnlyList<string> deleteDirs, CancellationToken ct = default)
    {
        var dirs = uninstallDirs;
        if (dirs.Count == 0 && deleteDirs.Count == 0) return;
        foreach (var d in deleteDirs)
            if (!IsDeletableConfigDir(d)) throw new AppException($"Ordner wird aus Sicherheitsgründen nicht gelöscht: {d}");
        var script = Path.Combine(Path.GetTempPath(), $"LoxVersions-cleanup-{Guid.NewGuid():N}.cmd");
        var lines = new List<string> { "@echo off" };
        for (var i = 0; i < dirs.Count; i++)
        {
            var uninstaller = Path.Combine(dirs[i], "unins000.exe");
            if (!File.Exists(uninstaller)) throw new AppException($"Deinstallationsprogramm fehlt in {dirs[i]}");
            var exe = Path.Combine(dirs[i], ExeName);
            lines.Add($"start \"\" /wait \"{uninstaller}\" /VERYSILENT /SUPPRESSMSGBOXES /NORESTART");
            lines.Add("set n=0");
            lines.Add($":wait{i}");
            lines.Add($"if exist \"{exe}\" if %n% lss 240 (ping -n 2 127.0.0.1 >nul & set /a n+=1 & goto wait{i})");
        }
        foreach (var d in deleteDirs) lines.Add($"rmdir /s /q \"{Path.GetFullPath(d).TrimEnd('\\')}\"");
        await File.WriteAllLinesAsync(script, lines, System.Text.Encoding.Default, ct);
        try
        {
            var info = new ProcessStartInfo("cmd.exe", $"/c \"{script}\"")
            {
                UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden,
            };
            using var process = Process.Start(info);
            if (process != null) await process.WaitForExitAsync(ct);
        }
        catch (Win32Exception e) when (e.NativeErrorCode == 1223)
        {
            throw new AppException("Aufräumen abgebrochen (keine Administratorrechte erteilt)");
        }
        finally
        {
            try { File.Delete(script); } catch { }
        }
        var left = dirs.Concat(deleteDirs).Where(d => File.Exists(Path.Combine(d, ExeName))).ToList();
        if (left.Count > 0) throw new AppException($"Nicht vollständig entfernt: {string.Join(", ", left.Select(Path.GetFileName))}");
    }
}
