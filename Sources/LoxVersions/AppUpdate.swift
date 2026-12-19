import Foundation

/// Neueres LoxVersions-Release auf GitHub.
struct AppRelease: Equatable {
    var version: String
    var pageURL: URL
    /// Direkter Download der DMG, falls am Release vorhanden.
    var downloadURL: URL?
}

/// Prüft https://github.com/lucienkerl/LoxVersions/releases auf eine neuere Version.
enum AppUpdater {
    static let latestURL = URL(string: "https://api.github.com/repos/lucienkerl/LoxVersions/releases/latest")!

    static var currentVersion: String {
        Bundle.main.infoDictionary?["CFBundleShortVersionString"] as? String ?? "0"
    }

    /// nil, wenn es nichts Neueres gibt (oder noch kein Release existiert).
    static func newerRelease() async throws -> AppRelease? {
        var request = URLRequest(url: latestURL, cachePolicy: .reloadIgnoringLocalCacheData, timeoutInterval: 20)
        request.setValue("application/vnd.github+json", forHTTPHeaderField: "Accept")
        request.setValue("LoxVersions/\(currentVersion)", forHTTPHeaderField: "User-Agent")
        let (data, response) = try await URLSession.shared.data(for: request)
        let code = (response as? HTTPURLResponse)?.statusCode ?? 0
        if code == 404 { return nil }
        guard code == 200 else { throw AppError("GitHub antwortet mit HTTP \(code)") }

        struct Asset: Decodable { let name: String; let browser_download_url: URL }
        struct Release: Decodable { let tag_name: String; let html_url: URL; let assets: [Asset] }
        let release = try JSONDecoder().decode(Release.self, from: data)

        let version = release.tag_name.hasPrefix("v") ? String(release.tag_name.dropFirst()) : release.tag_name
        guard VersionNumber.isNewer(version, than: currentVersion) else { return nil }
        let dmg = release.assets.first { $0.name.lowercased().hasSuffix(".dmg") }
        return AppRelease(version: version, pageURL: release.html_url, downloadURL: dmg?.browser_download_url)
    }
}

/// Ein-Klick-Update: DMG laden, prüfen, neben der laufenden App bereitlegen,
/// nach dem Beenden austauschen und neu starten.
enum SelfUpdater {
    /// Nur Updates mit dieser Developer-ID werden installiert.
    static let teamID = "4JT3V7XVXM"
    static let bundleID = "local.loxversions"

    /// Lädt die DMG, prüft Signatur, Notarisierung und Version und legt die neue App
    /// neben `target` ab. Gibt den Pfad der bereitgelegten App zurück.
    static func prepare(_ release: AppRelease, target: URL = Bundle.main.bundleURL,
                        progress: @escaping @Sendable (Double) -> Void) async throws -> URL {
        guard let url = release.downloadURL else { throw AppError("Das Release enthält keine DMG") }
        let fm = FileManager.default
        if target.path.contains("/AppTranslocation/") {
            throw AppError("Bitte LoxVersions zuerst in den Programme-Ordner verschieben, dann geht das Update.")
        }
        let parent = target.deletingLastPathComponent()
        guard fm.isWritableFile(atPath: parent.path) else {
            throw AppError("Keine Schreibrechte in \(parent.path) – bitte die DMG manuell installieren.")
        }

        // 1. Laden
        let dmg = try await download(url, progress: progress)
        defer { try? fm.removeItem(at: dmg) }

        // 2. Einhängen
        let mount = fm.temporaryDirectory.appendingPathComponent("LoxVersions-update-\(UUID().uuidString)")
        try fm.createDirectory(at: mount, withIntermediateDirectories: true)
        try Installer.run("/usr/bin/hdiutil", ["attach", dmg.path, "-nobrowse", "-readonly", "-noautoopen",
                                               "-mountpoint", mount.path])
        defer {
            _ = try? Installer.run("/usr/bin/hdiutil", ["detach", mount.path, "-force"])
            try? fm.removeItem(at: mount)
        }

        // 3. Prüfen
        let source = mount.appendingPathComponent("LoxVersions.app")
        guard let info = Bundle(url: source)?.infoDictionary,
              info["CFBundleIdentifier"] as? String == bundleID else {
            throw AppError("In der DMG ist keine LoxVersions-App")
        }
        let version = info["CFBundleShortVersionString"] as? String ?? "?"
        guard version == release.version else {
            throw AppError("DMG enthält \(version) statt \(release.version)")
        }
        try verify(source)

        // 4. Neben der laufenden App bereitlegen (gleiches Volume → späteres mv ist atomar)
        let staged = parent.appendingPathComponent(".LoxVersions-\(version)-\(UUID().uuidString).app")
        do {
            try Installer.run("/usr/bin/ditto", [source.path, staged.path])
            try verify(staged)
        } catch {
            try? fm.removeItem(at: staged)
            throw error
        }
        return staged
    }

    /// Gültig signiert, mit unserer Team-ID und von Apple notarisiert.
    static func verify(_ app: URL) throws {
        do {
            try Installer.run("/usr/bin/codesign", ["--verify", "--deep", "--strict", app.path])
        } catch {
            throw AppError("Signatur des Updates ungültig")
        }
        let info = (try? Installer.run("/usr/bin/codesign", ["-dv", "--verbose=2", app.path], mergeStderr: true)) ?? ""
        guard info.contains("TeamIdentifier=\(teamID)") else {
            throw AppError("Update ist nicht mit der erwarteten Developer ID signiert")
        }
        let gatekeeper = (try? Installer.run("/usr/sbin/spctl", ["--assess", "--type", "execute", "-vv", app.path],
                                             mergeStderr: true)) ?? ""
        guard gatekeeper.contains("Notarized Developer ID") else {
            throw AppError("Update ist nicht von Apple notarisiert")
        }
    }

    /// Startet ein kleines Skript, das auf das Ende von `pid` wartet, `target` durch `staged`
    /// ersetzt (bei Fehler zurückrollt) und die App neu öffnet.
    static func replaceAndRelaunch(staged: URL, target: URL = Bundle.main.bundleURL,
                                   pid: Int32 = ProcessInfo.processInfo.processIdentifier) throws {
        let backup = target.deletingLastPathComponent()
            .appendingPathComponent(".LoxVersions-backup-\(UUID().uuidString).app")
        let script = """
        i=0
        while kill -0 "$1" 2>/dev/null; do sleep 0.2; i=$((i+1)); [ $i -gt 150 ] && exit 1; done
        if mv "$2" "$4"; then
          if mv "$3" "$2"; then rm -rf "$4"; else mv "$4" "$2"; rm -rf "$3"; fi
        else
          rm -rf "$3"
        fi
        open "$2"
        """
        let p = Process()
        p.executableURL = URL(fileURLWithPath: "/usr/bin/nohup")
        p.arguments = ["/bin/sh", "-c", script, "sh", String(pid), target.path, staged.path, backup.path]
        p.standardInput = FileHandle.nullDevice
        p.standardOutput = FileHandle.nullDevice
        p.standardError = FileHandle.nullDevice
        try p.run()
    }

    private static func download(_ url: URL, progress: @escaping @Sendable (Double) -> Void) async throws -> URL {
        let (bytes, response) = try await URLSession.shared.bytes(from: url)
        guard (response as? HTTPURLResponse)?.statusCode == 200 else {
            throw AppError("Download fehlgeschlagen (HTTP \((response as? HTTPURLResponse)?.statusCode ?? 0))")
        }
        let total = max(response.expectedContentLength, 1)
        let file = FileManager.default.temporaryDirectory.appendingPathComponent("LoxVersions-\(UUID().uuidString).dmg")
        FileManager.default.createFile(atPath: file.path, contents: nil)
        let handle = try FileHandle(forWritingTo: file)
        defer { try? handle.close() }
        var buffer = Data(); buffer.reserveCapacity(1 << 16)
        var written: Int64 = 0
        for try await byte in bytes {
            buffer.append(byte)
            if buffer.count >= 1 << 16 {
                try handle.write(contentsOf: buffer); written += Int64(buffer.count); buffer.removeAll(keepingCapacity: true)
                progress(Double(written) / Double(total))
            }
        }
        try handle.write(contentsOf: buffer)
        progress(1)
        return file
    }
}
