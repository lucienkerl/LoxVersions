import AppKit
import Foundation
import ServiceManagement
import UniformTypeIdentifiers
import UserNotifications

@MainActor
final class Store: ObservableObject {
    @Published private(set) var versions: [ConfigVersion] = []
    @Published private(set) var lastCheck: Date?
    @Published private(set) var isChecking = false
    @Published var lastError: String?
    /// Version -> Fortschritt 0...1
    @Published private(set) var downloads: [String: Double] = [:]
    @Published private(set) var installing: Set<String> = []
    /// Pfade der gerade laufenden Config-Instanzen
    @Published private(set) var runningPaths: Set<String> = []
    /// Neuere LoxVersions-Version auf GitHub
    @Published private(set) var appUpdate: AppRelease?
    /// Fortschritt des Ein-Klick-Updates: nil = nichts läuft, 0…1 = Download, > 1 = Installation.
    @Published private(set) var appUpdateProgress: Double?

    @Published var autoDownload: Bool {
        didSet { UserDefaults.standard.set(autoDownload, forKey: "autoDownload"); if autoDownload { autoDownloadMissing() } }
    }
    @Published var deleteDMGAfterInstall: Bool {
        didSet { UserDefaults.standard.set(deleteDMGAfterInstall, forKey: "deleteDMGAfterInstall") }
    }

    let baseDir: URL
    let versionsDir: URL
    let downloadsDir: URL
    private let registryURL: URL
    private var tasks: [String: URLSessionDownloadTask] = [:]
    private var observations: [String: NSKeyValueObservation] = [:]
    private var timer: Timer?
    static let checkInterval: TimeInterval = 30 * 60
    /// Screenshot-Modus: Beispieldaten, keine Festplatte, kein Netz (siehe Demo.swift).
    private var isDemo = false

    init(demo scene: DemoScene) {
        isDemo = true
        baseDir = FileManager.default.temporaryDirectory.appendingPathComponent("LoxVersionsDemo", isDirectory: true)
        versionsDir = baseDir.appendingPathComponent("versions", isDirectory: true)
        downloadsDir = baseDir.appendingPathComponent("downloads", isDirectory: true)
        registryURL = baseDir.appendingPathComponent("registry.json")
        autoDownload = false
        deleteDMGAfterInstall = true
        versions = DemoData.versions(scene)
        lastCheck = Date().addingTimeInterval(-4 * 60)
        downloads = DemoData.downloads(scene)
        runningPaths = DemoData.running(scene)
        appUpdate = DemoData.appUpdate(scene)
    }

    init() {
        let support = FileManager.default.urls(for: .applicationSupportDirectory, in: .userDomainMask)[0]
        baseDir = support.appendingPathComponent("LoxVersions", isDirectory: true)
        versionsDir = baseDir.appendingPathComponent("versions", isDirectory: true)
        downloadsDir = baseDir.appendingPathComponent("downloads", isDirectory: true)
        registryURL = baseDir.appendingPathComponent("registry.json")
        for dir in [versionsDir, downloadsDir] {
            try? FileManager.default.createDirectory(at: dir, withIntermediateDirectories: true)
        }
        autoDownload = UserDefaults.standard.bool(forKey: "autoDownload")
        deleteDMGAfterInstall = UserDefaults.standard.object(forKey: "deleteDMGAfterInstall") as? Bool ?? true

        load()
        rescanLocal()
        updateRunning()

        let nc = NSWorkspace.shared.notificationCenter
        for name in [NSWorkspace.didLaunchApplicationNotification, NSWorkspace.didTerminateApplicationNotification] {
            nc.addObserver(forName: name, object: nil, queue: .main) { [weak self] _ in
                Task { @MainActor in self?.updateRunning() }
            }
        }
        timer = Timer.scheduledTimer(withTimeInterval: Self.checkInterval, repeats: true) { [weak self] _ in
            Task { @MainActor in await self?.check() }
        }
        UNUserNotificationCenter.current().requestAuthorization(options: [.alert, .sound]) { _, _ in }
        Task { await check() }
    }

    // MARK: - Abfragen für die Oberfläche

    /// Sichtbar: installiert, gerade veröffentlicht oder in Arbeit. Neueste zuerst.
    var visibleVersions: [ConfigVersion] {
        versions.filter { $0.isInstalled || $0.isPublished || downloads[$0.version] != nil || installing.contains($0.version) }
    }

    /// Oben angeheftet: je Kanal (Release, Beta, Test) die aktuell veröffentlichte Version,
    /// sonst die neueste installierte, die diesen Kanal erreicht hat.
    var pinnedVersions: [ConfigVersion] {
        let visible = visibleVersions
        var result: [ConfigVersion] = []
        for level in Level.allCases.reversed() {
            let pick = visible.first { $0.currentLevels.contains(level) }
                ?? visible.filter { $0.isInstalled && $0.highestLevel == level }
                    .max { VersionNumber.isNewer($1.version, than: $0.version) }
            if let pick, !result.contains(where: { $0.version == pick.version }) { result.append(pick) }
        }
        return result
    }

    /// Alle übrigen sichtbaren Versionen, neueste zuerst.
    var otherVersions: [ConfigVersion] {
        let pinned = Set(pinnedVersions.map(\.version))
        return visibleVersions.filter { !pinned.contains($0.version) }
    }

    /// Aktuell veröffentlichte Mac-Version je Level.
    func published(_ level: Level) -> String? {
        versions.first { $0.currentLevels.contains(level) }?.version
    }

    func isRunning(_ v: ConfigVersion) -> Bool {
        guard let p = v.installedPath else { return false }
        return runningPaths.contains(p)
    }

    var isBusy: Bool { isChecking || !downloads.isEmpty || !installing.isEmpty }

    // MARK: - Feed

    func check() async {
        guard !isChecking else { return }
        isChecking = true
        defer { isChecking = false }
        rescanLocal()
        do {
            let items = try await Feed.fetch()
            apply(items)
            lastCheck = Date()
            lastError = nil
            save()
            autoDownloadMissing()
        } catch {
            lastError = "Feed: \(error.localizedDescription)"
        }
        await checkAppUpdate()
    }

    /// Fehler hier sind nicht wichtig genug für die Fehlerleiste: dann eben beim nächsten Mal.
    private func checkAppUpdate() async {
        guard let release = try? await AppUpdater.newerRelease() else {
            appUpdate = nil
            return
        }
        appUpdate = release
        let key = "notifiedAppVersion"
        if UserDefaults.standard.string(forKey: key) != release.version {
            UserDefaults.standard.set(release.version, forKey: key)
            notify("LoxVersions \(release.version) ist verfügbar",
                   "Du nutzt \(AppUpdater.currentVersion). Installieren mit einem Klick im Menü.")
        }
    }

    /// Ein-Klick-Update; ohne DMG am Release wird die Release-Seite geöffnet.
    func installAppUpdate() {
        guard let release = appUpdate, appUpdateProgress == nil else { return }
        guard release.downloadURL != nil else { NSWorkspace.shared.open(release.pageURL); return }
        appUpdateProgress = 0
        Task {
            do {
                let staged = try await SelfUpdater.prepare(release) { value in
                    Task { @MainActor in self.appUpdateProgress = min(value, 1) }
                }
                appUpdateProgress = 2
                try SelfUpdater.replaceAndRelaunch(staged: staged)
                NSApp.terminate(nil)
            } catch {
                appUpdateProgress = nil
                lastError = "Update: \(error.localizedDescription)"
            }
        }
    }

    func openAppReleasePage() {
        guard let release = appUpdate else { return }
        NSWorkspace.shared.open(release.pageURL)
    }

    private func apply(_ items: [FeedItem]) {
        let firstRun = lastCheck == nil && versions.allSatisfy { $0.history.isEmpty }
        let now = Date()
        var current: [String: [Level]] = [:]

        for item in items {
            current[item.version, default: []].append(item.level)
            let isNew = index(of: item.version) == nil
            let i = index(of: item.version) ?? { versions.append(ConfigVersion(version: item.version)); return versions.count - 1 }()
            versions[i].downloadURL = item.url
            versions[i].crc32 = item.crc32
            versions[i].size = item.size

            guard versions[i].date(of: item.level) == nil else { continue }
            let previousTop = versions[i].highestLevel
            versions[i].history.append(LevelEvent(level: item.level, date: now))
            if versions[i].isInstalled && versions[i].originLevel == nil { versions[i].originLevel = item.level }
            if firstRun { continue }
            if let previousTop, item.level > previousTop {
                notify("\(item.version) ist jetzt \(item.level.title)",
                       "Aufgestiegen von \(previousTop.title)."
                       + (versions[i].isInstalled ? " Bereits installiert." : ""))
            } else if isNew {
                notify("Neue \(item.level.title)-Version \(item.version)",
                       autoDownload ? "Wird heruntergeladen." : "Im Menü verfügbar.")
            }
        }
        for i in versions.indices {
            versions[i].currentLevels = (current[versions[i].version] ?? []).sorted()
        }
        sort()
    }

    private func autoDownloadMissing() {
        guard autoDownload else { return }
        for v in versions where v.isPublished && !v.isInstalled && v.downloadURL != nil {
            download(v.version)
        }
    }

    // MARK: - Download und Installation

    func download(_ version: String) {
        guard let i = index(of: version), let raw = versions[i].downloadURL,
              var comps = URLComponents(string: raw),
              downloads[version] == nil, !installing.contains(version) else { return }
        if comps.scheme == "http" { comps.scheme = "https" }
        guard let url = comps.url else { return }

        let dest = downloadsDir.appendingPathComponent(url.lastPathComponent)
        downloads[version] = 0
        let task = URLSession.shared.downloadTask(with: url) { tmp, response, error in
            var result: Swift.Result<URL, Error>
            let code = (response as? HTTPURLResponse)?.statusCode ?? 0
            if let error {
                result = .failure(error)
            } else if let tmp, code == 200 {
                do {
                    try? FileManager.default.removeItem(at: dest)
                    try FileManager.default.moveItem(at: tmp, to: dest)
                    result = .success(dest)
                } catch { result = .failure(error) }
            } else {
                result = .failure(AppError("Download antwortet mit HTTP \(code)"))
            }
            Task { @MainActor in self.downloadFinished(version, result) }
        }
        observations[version] = task.progress.observe(\.fractionCompleted) { progress, _ in
            let f = progress.fractionCompleted
            Task { @MainActor in
                if self.downloads[version] != nil { self.downloads[version] = f }
            }
        }
        tasks[version] = task
        task.resume()
    }

    func cancelDownload(_ version: String) {
        tasks[version]?.cancel()
    }

    private func downloadFinished(_ version: String, _ result: Swift.Result<URL, Error>) {
        observations[version] = nil
        tasks[version] = nil
        downloads[version] = nil
        switch result {
        case .failure(let error as URLError) where error.code == .cancelled:
            return
        case .failure(let error):
            lastError = "\(version): \(error.localizedDescription)"
        case .success(let dmg):
            let entry = versions.first { $0.version == version }
            Task {
                await installDMG(dmg, expectedVersion: version, size: entry?.size, crc: entry?.crc32,
                                 deleteAfter: deleteDMGAfterInstall)
            }
        }
    }

    func importDMG() {
        NSApp.activate(ignoringOtherApps: true)
        let panel = NSOpenPanel()
        panel.title = "Loxone-Config-DMG importieren"
        panel.allowedContentTypes = [.diskImage]
        panel.allowsMultipleSelection = true
        guard panel.runModal() == .OK else { return }
        for url in panel.urls {
            Task { await installDMG(url, expectedVersion: nil, size: nil, crc: nil, deleteAfter: false) }
        }
    }

    private func installDMG(_ dmg: URL, expectedVersion: String?, size: Int64?, crc: String?, deleteAfter: Bool) async {
        let key = expectedVersion ?? dmg.lastPathComponent
        installing.insert(key)
        defer { installing.remove(key) }
        do {
            let result = try await Installer.install(dmg: dmg, expectedVersion: expectedVersion,
                                                     expectedSize: size, expectedCRC: crc,
                                                     versionsDir: versionsDir)
            let i = index(of: result.version) ?? { versions.append(ConfigVersion(version: result.version)); return versions.count - 1 }()
            versions[i].installedPath = result.appURL.path
            versions[i].installedAt = Date()
            versions[i].isExternal = false
            versions[i].originLevel = versions[i].currentLevel ?? versions[i].highestLevel
            sort()
            save()
            let label = versions[i].originLevel.map { " (\($0.title))" } ?? ""
            notify("Loxone Config \(result.version)\(label) installiert", "Im Menü startbereit.")
            if deleteAfter { try? FileManager.default.removeItem(at: dmg) }
        } catch {
            lastError = "\(key): \(error.localizedDescription)"
            if deleteAfter { try? FileManager.default.removeItem(at: dmg) }
        }
    }

    // MARK: - Starten, Finder, Löschen

    func launch(_ v: ConfigVersion, project: URL? = nil) {
        guard let path = v.installedPath else { return }
        let app = URL(fileURLWithPath: path)
        if project == nil, let running = NSWorkspace.shared.runningApplications.first(where: { $0.bundleURL?.path == path }) {
            running.activate()
            return
        }
        let config = NSWorkspace.OpenConfiguration()
        config.createsNewApplicationInstance = !isRunning(v)
        config.activates = true
        let done: @Sendable (NSRunningApplication?, Error?) -> Void = { _, error in
            if let error { Task { @MainActor in self.lastError = "Start \(v.version): \(error.localizedDescription)" } }
        }
        if let project {
            NSWorkspace.shared.open([project], withApplicationAt: app, configuration: config, completionHandler: done)
        } else {
            NSWorkspace.shared.openApplication(at: app, configuration: config, completionHandler: done)
        }
    }

    func openProject(with v: ConfigVersion) {
        NSApp.activate(ignoringOtherApps: true)
        let panel = NSOpenPanel()
        panel.title = "Projekt mit Loxone Config \(v.version) öffnen"
        if let type = UTType(filenameExtension: "Loxone") { panel.allowedContentTypes = [type] }
        guard panel.runModal() == .OK, let url = panel.url else { return }
        launch(v, project: url)
    }

    func reveal(_ v: ConfigVersion) {
        guard let path = v.installedPath else { return }
        NSWorkspace.shared.activateFileViewerSelecting([URL(fileURLWithPath: path)])
    }

    func openFolder() {
        NSWorkspace.shared.open(versionsDir)
    }

    /// Verschiebt die Version in den Papierkorb (wiederherstellbar).
    func delete(_ v: ConfigVersion) {
        guard let i = index(of: v.version), !v.isExternal, !isRunning(v) else { return }
        let dir = versionsDir.appendingPathComponent(v.version, isDirectory: true)
        do {
            try FileManager.default.trashItem(at: dir, resultingItemURL: nil)
        } catch {
            lastError = "Löschen \(v.version): \(error.localizedDescription)"
            return
        }
        versions[i].installedPath = nil
        versions[i].installedAt = nil
        versions[i].originLevel = nil
        if versions[i].history.isEmpty { versions.remove(at: i) }
        save()
    }

    // MARK: - Aufräumen

    /// Alte Versionen der gewählten Kanäle, die gefahrlos weg können: selbst installiert, nicht laufend,
    /// nicht mehr veröffentlicht, nie Release – und nicht die neueste installierte ihres Kanals.
    func cleanupCandidates(levels: Set<Level>) -> [ConfigVersion] {
        let installed = versions.filter { $0.isInstalled && !$0.isExternal }
        var newest: [Level: String] = [:]
        for v in installed {
            guard let level = v.highestLevel else { continue }
            if newest[level].map({ VersionNumber.isNewer(v.version, than: $0) }) ?? true { newest[level] = v.version }
        }
        return installed.filter { v in
            guard let level = v.highestLevel else { return false } // ohne bekannten Kanal: behalten
            return levels.contains(level) && level != .release
                && v.currentLevels.isEmpty && !isRunning(v)
                && newest[level] != v.version
        }
    }

    /// Belegter Speicher einer Version in Bytes.
    func diskSize(of v: ConfigVersion) -> Int64 {
        let dir = v.isExternal
            ? URL(fileURLWithPath: v.installedPath ?? "/nonexistent")
            : versionsDir.appendingPathComponent(v.version, isDirectory: true)
        guard let e = FileManager.default.enumerator(at: dir, includingPropertiesForKeys: [.totalFileAllocatedSizeKey]) else { return 0 }
        var total: Int64 = 0
        for case let url as URL in e {
            total += Int64((try? url.resourceValues(forKeys: [.totalFileAllocatedSizeKey]).totalFileAllocatedSize) ?? 0)
        }
        return total
    }

    /// Fragt nach und legt die alten Versionen in den Papierkorb.
    func cleanup(levels: Set<Level>) {
        let names = levels.sorted().reversed().map(\.title).joined(separator: " und ")
        let items = cleanupCandidates(levels: levels)
        NSApp.activate(ignoringOtherApps: true)
        let alert = NSAlert()
        guard !items.isEmpty else {
            alert.messageText = "Nichts aufzuräumen"
            alert.informativeText = "Es gibt keine älteren \(names)-Versionen, die LoxVersions entfernen kann. Die jeweils neueste, veröffentlichte und laufende Versionen bleiben immer erhalten."
            alert.runModal()
            return
        }
        let total = items.reduce(Int64(0)) { $0 + diskSize(of: $1) }
        let size = ByteCountFormatter.string(fromByteCount: total, countStyle: .file)
        alert.messageText = "\(items.count) alte \(names)-Version\(items.count == 1 ? "" : "en") entfernen?"
        alert.informativeText = items.map { "• \($0.version) (\($0.highestLevel?.title ?? "?"))" }.joined(separator: "\n")
            + "\n\nFrei werden etwa \(size). Die Apps kommen in den Papierkorb."
        alert.addButton(withTitle: "In den Papierkorb")
        alert.addButton(withTitle: "Abbrechen")
        guard alert.runModal() == .alertFirstButtonReturn else { return }
        for v in items { delete(v) }
    }

    /// Installierte Versionen, die nie im Feed waren („unbekannt“) und gerade nicht laufen –
    /// auch solche, die nicht LoxVersions installiert hat (z. B. in /Applications).
    func unknownCandidates() -> [ConfigVersion] {
        versions.filter { $0.isInstalled && $0.highestLevel == nil && !isRunning($0) }
    }

    /// Fragt nach und legt unbekannte Versionen in den Papierkorb.
    func cleanupUnknown() {
        let items = unknownCandidates()
        NSApp.activate(ignoringOtherApps: true)
        let alert = NSAlert()
        guard !items.isEmpty else {
            alert.messageText = "Nichts aufzuräumen"
            alert.informativeText = "Es gibt keine unbekannten Versionen, die gerade nicht laufen."
            alert.runModal()
            return
        }
        let total = items.reduce(Int64(0)) { $0 + diskSize(of: $1) }
        let size = ByteCountFormatter.string(fromByteCount: total, countStyle: .file)
        alert.messageText = "\(items.count) unbekannte Version\(items.count == 1 ? "" : "en") entfernen?"
        alert.informativeText = items.map { "• \($0.version)  \(($0.installedPath ?? "") as NSString).abbreviatingWithTildeInPath)" }
            .joined(separator: "\n")
            + "\n\nDiese Versionen waren nie in Loxones Update-Feed. Auch nicht von LoxVersions installierte Apps "
            + "(z. B. in „Programme“) werden entfernt. Frei werden etwa \(size). Alles kommt in den Papierkorb."
        alert.addButton(withTitle: "In den Papierkorb")
        alert.addButton(withTitle: "Abbrechen")
        guard alert.runModal() == .alertFirstButtonReturn else { return }
        var failed: [String] = []
        for v in items {
            if v.isExternal {
                guard let path = v.installedPath else { continue }
                do { try FileManager.default.trashItem(at: URL(fileURLWithPath: path), resultingItemURL: nil) }
                catch { failed.append(v.version) }
            } else {
                delete(v)
            }
        }
        rescanLocal()
        if !failed.isEmpty {
            lastError = "Nicht entfernt (fehlende Rechte?): " + failed.joined(separator: ", ")
        }
    }

    // MARK: - Lokaler Bestand

    /// Gleicht die Registry mit der Festplatte ab und übernimmt Installationen aus /Applications.
    func rescanLocal() {
        guard !isDemo else { return }
        let fm = FileManager.default
        for i in versions.indices {
            if versions[i].isExternal || (versions[i].installedPath.map { !fm.fileExists(atPath: $0) } ?? false) {
                versions[i].installedPath = nil
                versions[i].installedAt = nil
                versions[i].originLevel = nil
                versions[i].isExternal = false
            }
        }
        versions.removeAll { !$0.isInstalled && $0.history.isEmpty }
        // Eigener Ordner (auch von Hand abgelegte Versionen)
        let ownDirs = (try? fm.contentsOfDirectory(at: versionsDir, includingPropertiesForKeys: nil)) ?? []
        for dir in ownDirs {
            let apps = (try? fm.contentsOfDirectory(at: dir, includingPropertiesForKeys: nil)) ?? []
            for app in apps where app.pathExtension == "app" && !app.lastPathComponent.hasPrefix(".")
                && Installer.bundleIdentifier(at: app) == Installer.bundleID {
                adopt(app, external: false)
            }
        }
        // Programme-Ordner
        let appDirs = [URL(fileURLWithPath: "/Applications"),
                       fm.homeDirectoryForCurrentUser.appendingPathComponent("Applications")]
        for dir in appDirs {
            let apps = (try? fm.contentsOfDirectory(at: dir, includingPropertiesForKeys: nil)) ?? []
            for app in apps where app.pathExtension == "app" && Installer.bundleIdentifier(at: app) == Installer.bundleID {
                adopt(app, external: true)
            }
        }
        sort()
        save()
        updateRunning()
    }

    private func adopt(_ app: URL, external: Bool) {
        guard let version = Installer.appVersion(at: app) else { return }
        let i = index(of: version) ?? { versions.append(ConfigVersion(version: version)); return versions.count - 1 }()
        guard versions[i].installedPath == nil else { return }
        versions[i].installedPath = app.path
        versions[i].isExternal = external
        if versions[i].installedAt == nil {
            versions[i].installedAt = (try? app.resourceValues(forKeys: [.creationDateKey]).creationDate) ?? Date()
        }
        if versions[i].originLevel == nil {
            versions[i].originLevel = versions[i].currentLevel ?? versions[i].highestLevel
        }
    }

    private func updateRunning() {
        guard !isDemo else { return }
        runningPaths = Set(NSWorkspace.shared.runningApplications
            .filter { $0.bundleIdentifier == Installer.bundleID }
            .compactMap { $0.bundleURL?.path })
    }

    // MARK: - Bei Anmeldung starten

    var launchAtLogin: Bool {
        get { SMAppService.mainApp.status == .enabled }
        set {
            do {
                if newValue { try SMAppService.mainApp.register() } else { try SMAppService.mainApp.unregister() }
            } catch {
                lastError = "Anmeldeobjekt: \(error.localizedDescription)"
            }
            objectWillChange.send()
        }
    }

    // MARK: - Speicher

    private struct Registry: Codable {
        var versions: [ConfigVersion]
        var lastCheck: Date?
    }

    private func load() {
        guard let data = try? Data(contentsOf: registryURL) else { return }
        let decoder = JSONDecoder()
        decoder.dateDecodingStrategy = .iso8601
        if let reg = try? decoder.decode(Registry.self, from: data) {
            versions = reg.versions
            lastCheck = reg.lastCheck
            sort()
        }
    }

    private func save() {
        guard !isDemo else { return }
        let encoder = JSONEncoder()
        encoder.dateEncodingStrategy = .iso8601
        encoder.outputFormatting = [.prettyPrinted, .sortedKeys]
        if let data = try? encoder.encode(Registry(versions: versions, lastCheck: lastCheck)) {
            try? data.write(to: registryURL, options: .atomic)
        }
    }

    private func index(of version: String) -> Int? {
        versions.firstIndex { $0.version == version }
    }

    private func sort() {
        versions.sort { VersionNumber.isNewer($0.version, than: $1.version) }
    }

    private func notify(_ title: String, _ body: String) {
        let content = UNMutableNotificationContent()
        content.title = title
        content.body = body
        UNUserNotificationCenter.current().add(
            UNNotificationRequest(identifier: UUID().uuidString, content: content, trigger: nil))
    }
}
