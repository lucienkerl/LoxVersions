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
