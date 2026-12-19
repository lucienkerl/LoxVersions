import Foundation
import zlib

/// Prüft, entpackt und installiert eine Loxone-Config-DMG als eigene, versionierte App.
enum Installer {
    static let bundleID = "com.loxone.LoxoneConfig"
    /// Team-ID, mit der Loxone die Mac-Config signiert.
    static let loxoneTeamID = "6RTZZ2378K"

    struct Result {
        var version: String
        var appURL: URL
    }

    /// Läuft im Hintergrund; wirft bei jedem Prüffehler und hinterlässt dann keine halbe Installation.
    static func install(dmg: URL, expectedVersion: String?, expectedSize: Int64?,
                        expectedCRC: String?, versionsDir: URL) async throws -> Result {
        try await Task.detached(priority: .userInitiated) {
            try installSync(dmg: dmg, expectedVersion: expectedVersion, expectedSize: expectedSize,
                            expectedCRC: expectedCRC, versionsDir: versionsDir)
        }.value
    }

    private static func installSync(dmg: URL, expectedVersion: String?, expectedSize: Int64?,
                                    expectedCRC: String?, versionsDir: URL) throws -> Result {
        let fm = FileManager.default

        // 1. Größe und CRC32 gegen den Feed prüfen
        if let expectedSize {
            let size = (try fm.attributesOfItem(atPath: dmg.path)[.size] as? NSNumber)?.int64Value ?? -1
            guard size == expectedSize else {
                throw AppError("Dateigröße stimmt nicht (\(size) statt \(expectedSize) Bytes)")
            }
        }
        if let expectedCRC, let want = UInt32(expectedCRC, radix: 16) {
            let got = try crc32(of: dmg)
            guard got == want else {
                throw AppError("CRC32 stimmt nicht (\(String(got, radix: 16)) statt \(expectedCRC))")
            }
        }

        // 2. DMG einhängen (ohne Finder-Fenster, nur lesend)
        let mount = fm.temporaryDirectory.appendingPathComponent("LoxVersions-\(UUID().uuidString)")
        try fm.createDirectory(at: mount, withIntermediateDirectories: true)
        _ = try run("/usr/bin/hdiutil", ["attach", dmg.path, "-nobrowse", "-readonly", "-noautoopen",
                                         "-mountpoint", mount.path])
        defer {
            _ = try? run("/usr/bin/hdiutil", ["detach", mount.path, "-force"])
            try? fm.removeItem(at: mount)
        }

        // 3. Config-App im Image finden
        guard let source = findConfigApp(in: mount) else {
            throw AppError("In der DMG wurde keine Loxone-Config-App gefunden")
        }
        guard let version = appVersion(at: source) else {
            throw AppError("Version der App in der DMG nicht lesbar")
        }
        if let expectedVersion, expectedVersion != version {
            throw AppError("DMG enthält \(version) statt \(expectedVersion)")
        }

        // 4. Unter eigenem Namen kopieren
        let dir = versionsDir.appendingPathComponent(version, isDirectory: true)
        let dest = dir.appendingPathComponent("Loxone Config \(version).app", isDirectory: true)
        let staging = dir.appendingPathComponent(".installing-\(UUID().uuidString).app", isDirectory: true)
        try fm.createDirectory(at: dir, withIntermediateDirectories: true)
        do {
            _ = try run("/usr/bin/ditto", [source.path, staging.path])
            try verifySignature(staging)
            if fm.fileExists(atPath: dest.path) { try fm.removeItem(at: dest) }
            try fm.moveItem(at: staging, to: dest)
        } catch {
            try? fm.removeItem(at: staging)
            throw error
        }
        return Result(version: version, appURL: dest)
    }

    /// Bundle muss gültig von Loxone signiert sein, sonst wird nicht installiert.
    static func verifySignature(_ app: URL) throws {
        do {
            _ = try run("/usr/bin/codesign", ["--verify", "--deep", "--strict", app.path])
        } catch {
            throw AppError("Signatur ungültig: \(error.localizedDescription)")
        }
        let info = (try? run("/usr/bin/codesign", ["-dv", "--verbose=2", app.path], mergeStderr: true)) ?? ""
        guard info.contains("TeamIdentifier=\(loxoneTeamID)") else {
            throw AppError("App ist nicht von Loxone signiert (Team-ID fehlt)")
        }
    }

    static func findConfigApp(in root: URL) -> URL? {
        let fm = FileManager.default
        var candidates: [URL] = []
        let level1 = (try? fm.contentsOfDirectory(at: root, includingPropertiesForKeys: nil)) ?? []
        for item in level1 {
            if item.pathExtension == "app" { candidates.append(item) }
            else if (try? item.resourceValues(forKeys: [.isDirectoryKey]).isDirectory) == true,
                    !item.lastPathComponent.hasPrefix(".") {
                let level2 = (try? fm.contentsOfDirectory(at: item, includingPropertiesForKeys: nil)) ?? []
                candidates += level2.filter { $0.pathExtension == "app" }
            }
        }
        return candidates.first { bundleIdentifier(at: $0) == bundleID }
    }

    static func bundleIdentifier(at app: URL) -> String? {
        infoPlist(app)?["CFBundleIdentifier"] as? String
    }

    /// Vierstellige Version steht in CFBundleVersion (z. B. 17.4.12.18).
    static func appVersion(at app: URL) -> String? {
        let info = infoPlist(app)
        return (info?["CFBundleVersion"] as? String) ?? (info?["CFBundleShortVersionString"] as? String)
    }

    private static func infoPlist(_ app: URL) -> [String: Any]? {
        let url = app.appendingPathComponent("Contents/Info.plist")
        guard let data = try? Data(contentsOf: url) else { return nil }
        return (try? PropertyListSerialization.propertyList(from: data, format: nil)) as? [String: Any]
    }

    static func crc32(of file: URL) throws -> UInt32 {
        let handle = try FileHandle(forReadingFrom: file)
        defer { try? handle.close() }
        var crc: uLong = zlib.crc32(0, nil, 0)
        while let chunk = try handle.read(upToCount: 8 << 20), !chunk.isEmpty {
            crc = chunk.withUnsafeBytes { buf in
                zlib.crc32(crc, buf.bindMemory(to: Bytef.self).baseAddress, uInt(buf.count))
            }
        }
        return UInt32(truncatingIfNeeded: crc)
    }

    @discardableResult
    static func run(_ tool: String, _ args: [String], mergeStderr: Bool = false) throws -> String {
        let p = Process()
        p.executableURL = URL(fileURLWithPath: tool)
        p.arguments = args
        p.standardInput = FileHandle.nullDevice
        let out = Pipe(), err = Pipe()
        p.standardOutput = out
        p.standardError = mergeStderr ? out : err
        try p.run()
        let outData = out.fileHandleForReading.readDataToEndOfFile()
        let errData = mergeStderr ? Data() : err.fileHandleForReading.readDataToEndOfFile()
        p.waitUntilExit()
        let output = String(decoding: outData, as: UTF8.self)
        guard p.terminationStatus == 0 else {
            let msg = String(decoding: errData, as: UTF8.self).trimmingCharacters(in: .whitespacesAndNewlines)
            throw AppError("\((tool as NSString).lastPathComponent) fehlgeschlagen: \(msg.isEmpty ? output : msg)")
        }
        return output
    }
}
