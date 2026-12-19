import Foundation

/// Update-Level, wie sie in updatecheck.xml vorkommen. Reihenfolge = Rang (Test < Beta < Release).
enum Level: Int, Codable, CaseIterable, Comparable, Identifiable {
    case test = 0, beta = 1, release = 2

    var id: Int { rawValue }
    static func < (a: Level, b: Level) -> Bool { a.rawValue < b.rawValue }

    var title: String {
        switch self {
        case .test: return "Test"
        case .beta: return "Beta"
        case .release: return "Release"
        }
    }

    init?(feedTag: String) {
        switch feedTag.lowercased() {
        case "test": self = .test
        case "beta": self = .beta
        case "release", "latestrelease": self = .release
        default: return nil
        }
    }
}

/// Ab wann eine Version auf einem Level veröffentlicht war.
struct LevelEvent: Codable, Hashable {
    var level: Level
    var date: Date
}

/// Eine bekannte Config-Version: aus dem Feed, heruntergeladen oder lokal gefunden.
struct ConfigVersion: Codable, Identifiable {
    var version: String
    var id: String { version }

    // Aus dem Feed
    var downloadURL: String?
    var crc32: String?
    var size: Int64?
    /// Erstes Auftreten je Level, chronologisch.
    var history: [LevelEvent] = []
    /// Level, auf denen die Version im letzten Feed veröffentlicht war.
    var currentLevels: [Level] = []

    // Lokal
    var installedPath: String?
    var installedAt: Date?
    /// Level beim Download bzw. bei der Übernahme (Kennzeichnung "geladen als").
    var originLevel: Level?
    /// Außerhalb des eigenen Ordners gefunden (z. B. /Applications): wird nicht gelöscht.
    var isExternal: Bool = false

    var highestLevel: Level? { history.map(\.level).max() }
    var currentLevel: Level? { currentLevels.max() }
    var isInstalled: Bool { installedPath != nil }
    var isPublished: Bool { !currentLevels.isEmpty }

    /// Level, von dem die Version aufgestiegen ist (nil = nicht aufgestiegen).
    var promotedFrom: Level? {
        guard let from = originLevel ?? history.first?.level,
              let top = highestLevel, top > from else { return nil }
        return from
    }

    func date(of level: Level) -> Date? {
        history.first { $0.level == level }?.date
    }
}

enum VersionNumber {
    static func parts(_ v: String) -> [Int] {
        v.split(separator: ".").map { Int($0) ?? 0 }
    }

    /// true, wenn a neuer als b ist.
    static func isNewer(_ a: String, than b: String) -> Bool {
        let pa = parts(a), pb = parts(b)
        for i in 0..<max(pa.count, pb.count) {
            let x = i < pa.count ? pa[i] : 0
            let y = i < pb.count ? pb[i] : 0
            if x != y { return x > y }
        }
        return false
    }
}

struct AppError: LocalizedError {
    let message: String
    init(_ message: String) { self.message = message }
    var errorDescription: String? { message }
}
