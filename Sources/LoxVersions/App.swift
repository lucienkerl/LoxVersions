import SwiftUI

@main
struct LoxVersionsApp: App {
    @StateObject private var store = Store()

    init() {
        // Screenshot-Modus für README und Projektseite (siehe Demo.swift)
        let args = CommandLine.arguments
        if let i = args.firstIndex(of: "--render-screenshots"), i + 1 < args.count {
            MainActor.assumeIsolated { ScreenshotRenderer.run(to: args[i + 1]) }
            exit(0)
        }
    }

    var body: some Scene {
        MenuBarExtra {
            MenuContent()
                .environmentObject(store)
        } label: {
            MenuBarIcon(busy: store.isBusy && !store.downloads.isEmpty)
        }
        .menuBarExtraStyle(.window)
    }
}

/// Menüleisten-Symbol aus dem App-Bundle (Template, passt sich hell/dunkel an).
/// Ohne Bundle (z. B. `swift run`) ein SF-Symbol als Ersatz.
struct MenuBarIcon: View {
    let busy: Bool

    private static func load(_ name: String) -> NSImage? {
        guard let image = Bundle.main.image(forResource: name) else { return nil }
        image.isTemplate = true
        image.size = NSSize(width: 18, height: 18)
        return image
    }
    private static let idle = load("MenuBarIcon")
    private static let downloading = load("MenuBarIconBusy")

    var body: some View {
        if let image = busy ? Self.downloading : Self.idle {
            Image(nsImage: image)
        } else {
            Image(systemName: busy ? "arrow.down.circle" : "square.stack.3d.up")
        }
    }
}

// MARK: - Menü

struct MenuContent: View {
    @EnvironmentObject var store: Store

    var body: some View {
        VStack(alignment: .leading, spacing: 0) {
            header
            if let update = store.appUpdate {
                UpdateBanner(release: update)
            }
            if let error = store.lastError {
                ErrorBanner(text: error) { store.lastError = nil }
            }
            Divider()
            list
            Divider()
            footer
        }
        .frame(width: 380)
        .onAppear { store.rescanLocal() }
    }

    private var header: some View {
        VStack(alignment: .leading, spacing: 8) {
            HStack {
                Text("Loxone Config für Mac").font(.headline)
                Spacer()
                if store.isChecking {
                    ProgressView().controlSize(.small)
                } else {
                    Button { Task { await store.check() } } label: { Image(systemName: "arrow.clockwise") }
                        .buttonStyle(.borderless)
                        .help("Jetzt auf neue Versionen prüfen")
                }
            }
            Text("Aktuell von Loxone veröffentlicht").font(.caption).foregroundStyle(.secondary)
            HStack(spacing: 6) {
                ForEach(Level.allCases.reversed()) { level in
                    PublishedChip(level: level, version: store.published(level))
                }
            }
            Text(checkedText).font(.caption).foregroundStyle(.secondary)
        }
        .padding(12)
    }

    private var checkedText: String {
        guard let date = store.lastCheck else { return "Noch nicht geprüft" }
        if Date().timeIntervalSince(date) < 60 { return "Geprüft gerade eben" }
        let f = RelativeDateTimeFormatter()
        f.locale = Locale(identifier: "de_DE")
        return "Geprüft " + f.localizedString(for: date, relativeTo: Date())
    }

    @ViewBuilder private var list: some View {
        let items = store.visibleVersions
        if items.isEmpty {
            Text("Keine Versionen. Prüfe den Feed oder importiere eine DMG.")
                .font(.callout).foregroundStyle(.secondary)
                .padding(12)
        } else {
            let pinned = store.pinnedVersions
            let others = store.otherVersions
            ScrollView {
                VStack(spacing: 0) {
                    if !pinned.isEmpty && !others.isEmpty { sectionTitle("Aktuell je Kanal") }
                    ForEach(pinned) { v in
                        VersionRow(version: v)
                        if v.id != pinned.last?.id { Divider().padding(.leading, 12) }
                    }
                    if !pinned.isEmpty && !others.isEmpty {
                        Divider()
                        sectionTitle("Weitere Versionen")
                    }
                    ForEach(others) { v in
                        VersionRow(version: v)
                        if v.id != others.last?.id { Divider().padding(.leading, 12) }
                    }
                }
            }
            .frame(maxHeight: 440)
            .fixedSize(horizontal: false, vertical: true)
        }
    }

    private func sectionTitle(_ text: String) -> some View {
        Text(text)
            .font(.caption.weight(.semibold))
            .foregroundStyle(.secondary)
            .frame(maxWidth: .infinity, alignment: .leading)
            .padding(.horizontal, 12)
            .padding(.top, 8)
            .padding(.bottom, 2)
    }

    private var footer: some View {
        VStack(alignment: .leading, spacing: 6) {
            Toggle("Neue Versionen automatisch laden", isOn: $store.autoDownload)
            Toggle("DMG nach Installation löschen", isOn: $store.deleteDMGAfterInstall)
            Toggle("Bei Anmeldung starten", isOn: Binding(get: { store.launchAtLogin },
                                                          set: { store.launchAtLogin = $0 }))
            HStack {
                Button("DMG importieren …") { store.importDMG() }
                Button("Ordner") { store.openFolder() }
                Menu("Aufräumen") {
                    Button("Alte Test-Versionen …") { store.cleanup(levels: [.test]) }
                    Button("Alte Beta-Versionen …") { store.cleanup(levels: [.beta]) }
                    Button("Alte Test- und Beta-Versionen …") { store.cleanup(levels: [.test, .beta]) }
                    Divider()
                    Button("Unbekannte Versionen …") { store.cleanupUnknown() }
                }
                .fixedSize()
                .help("Ältere Test-/Beta-Versionen entfernen – die neueste je Kanal bleibt")
                Spacer()
            }
            .padding(.top, 4)
            HStack {
                Link("LoxVersions \(AppUpdater.currentVersion)",
                     destination: URL(string: "https://github.com/lucienkerl/LoxVersions")!)
                    .font(.caption2).foregroundStyle(.tertiary)
                    .help("Installierte Version – öffnet die Projektseite")
                Spacer()
                Button("Beenden") { NSApp.terminate(nil) }
            }
        }
        .toggleStyle(.checkbox)
        .font(.callout)
        .padding(12)
    }
}

// MARK: - Zeile

struct VersionRow: View {
    @EnvironmentObject var store: Store
    let version: ConfigVersion
    @State private var hovering = false

    /// Klick auf die Zeile: installiert → starten bzw. nach vorn holen, sonst laden.
    private var rowAction: (() -> Void)? {
        if store.downloads[version.version] != nil || store.installing.contains(version.version) { return nil }
        if version.isInstalled { return { store.launch(version) } }
        if version.downloadURL != nil { return { store.download(version.version) } }
        return nil
    }

    var body: some View {
        HStack(alignment: .center, spacing: 10) {
            VStack(alignment: .leading, spacing: 3) {
                HStack(spacing: 6) {
                    Text(version.version).font(.system(.body, design: .monospaced)).fontWeight(.semibold)
                    LevelBadge(level: version.highestLevel)
                    if let from = version.promotedFrom {
                        Text("↑ aus \(from.title)")
                            .font(.caption2.weight(.semibold))
                            .foregroundStyle(.orange)
                            .help(promotionHelp(from: from))
                    }
                    if store.isRunning(version) {
                        Circle().fill(.green).frame(width: 7, height: 7).help("Läuft")
                    }
                }
                Text(subtitle).font(.caption).foregroundStyle(.secondary)
                    .lineLimit(2).fixedSize(horizontal: false, vertical: true)
                    .help(subtitle)
            }
            Spacer(minLength: 4)
            actions
        }
        .padding(.horizontal, 12)
        .padding(.vertical, 8)
        .background(hovering && rowAction != nil ? Color.primary.opacity(0.06) : .clear)
        .contentShape(Rectangle())
        .onHover { hovering = $0 }
        .onTapGesture { rowAction?() }
    }

    @ViewBuilder private var actions: some View {
        if let progress = store.downloads[version.version] {
            ProgressView(value: progress).frame(width: 70)
            Button { store.cancelDownload(version.version) } label: { Image(systemName: "xmark.circle.fill") }
                .buttonStyle(.borderless).help("Download abbrechen")
        } else if store.installing.contains(version.version) {
            ProgressView().controlSize(.small)
            Text("Installiere …").font(.caption).foregroundStyle(.secondary)
        } else if version.isInstalled {
            Button(store.isRunning(version) ? "Zeigen" : "Starten") { store.launch(version) }
                .controlSize(.small)
            Menu {
                Button("Projekt öffnen …") { store.openProject(with: version) }
                Button("Im Finder zeigen") { store.reveal(version) }
                if !version.isExternal {
                    Divider()
                    Button("In den Papierkorb legen") { store.delete(version) }
                        .disabled(store.isRunning(version))
                }
            } label: { Image(systemName: "ellipsis.circle") }
                .menuStyle(.borderlessButton)
                .menuIndicator(.hidden)
                .fixedSize()
        } else if version.downloadURL != nil {
            Button("Laden") { store.download(version.version) }.controlSize(.small)
        }
    }

    private var subtitle: String {
        var parts: [String] = []
        if version.isInstalled {
            if let origin = version.originLevel { parts.append("geladen als \(origin.title)") }
            if version.isExternal, let path = version.installedPath {
                parts.append("in \((path as NSString).deletingLastPathComponent)")
            } else if let date = version.installedAt {
                parts.append("installiert \(date.formatted(date: .numeric, time: .omitted))")
            }
        } else if let size = version.size {
            parts.append("verfügbar · \(ByteCountFormatter.string(fromByteCount: size, countStyle: .file))")
        }
        if !version.isPublished && !version.history.isEmpty {
            parts.append("nicht mehr im Feed")
        } else if version.history.isEmpty {
            parts.append("nie im Feed")
        }
        return parts.joined(separator: " · ")
    }

    private func promotionHelp(from: Level) -> String {
        version.history.map { e in
            "\(e.level.title) seit \(e.date.formatted(date: .abbreviated, time: .shortened))"
        }.joined(separator: "\n")
    }
}

// MARK: - Bausteine

struct LevelBadge: View {
    let level: Level?

    var body: some View {
        Text(level?.title ?? "unbekannt")
            .font(.caption2.weight(.bold))
            .padding(.horizontal, 6).padding(.vertical, 2)
            .background(color.opacity(0.18), in: Capsule())
            .foregroundStyle(color)
    }

    private var color: Color {
        switch level {
        case .release: return .green
        case .beta: return .blue
        case .test: return .orange
        case nil: return .gray
        }
    }
}

struct PublishedChip: View {
    let level: Level
    let version: String?

    var body: some View {
        // Kanal oben, Version darunter: drei volle Versionsnummern passen so nebeneinander
        VStack(alignment: .leading, spacing: 3) {
            LevelBadge(level: level)
            if let version {
                Text(version).font(.caption.monospaced()).lineLimit(1)
            } else {
                Text("keine").font(.caption).foregroundStyle(.secondary)
            }
        }
        .padding(.horizontal, 6).padding(.vertical, 5)
        .frame(maxWidth: .infinity, alignment: .leading)
        .background(RoundedRectangle(cornerRadius: 8).fill(Color.primary.opacity(0.05)))
        .help(version == nil ? "Für den Mac ist auf \(level.title) derzeit keine Version veröffentlicht"
                             : "Aktuell als \(level.title) veröffentlicht")
    }
}

struct UpdateBanner: View {
    @EnvironmentObject var store: Store
    let release: AppRelease

    var body: some View {
        HStack(spacing: 8) {
            Image(systemName: "arrow.down.app.fill").foregroundStyle(.blue)
            VStack(alignment: .leading, spacing: 1) {
                Text("LoxVersions \(release.version) ist verfügbar").font(.caption.weight(.semibold))
                Text("Installiert: \(AppUpdater.currentVersion)").font(.caption2).foregroundStyle(.secondary)
            }
            Spacer()
            if let progress = store.appUpdateProgress {
                if progress > 1 {
                    ProgressView().controlSize(.small)
                    Text("Neustart …").font(.caption).foregroundStyle(.secondary)
                } else {
                    ProgressView(value: progress).frame(width: 70)
                }
            } else {
                Button("Was ist neu") { store.openAppReleasePage() }.buttonStyle(.link).font(.caption)
                Button("Installieren") { store.installAppUpdate() }.controlSize(.small)
            }
        }
        .padding(.horizontal, 12).padding(.vertical, 8)
        .background(Color.blue.opacity(0.08))
    }
}

struct ErrorBanner: View {
    let text: String
    let dismiss: () -> Void

    var body: some View {
        HStack(alignment: .top) {
            Image(systemName: "exclamationmark.triangle.fill").foregroundStyle(.yellow)
            Text(text).font(.caption).fixedSize(horizontal: false, vertical: true)
            Spacer()
            Button(action: dismiss) { Image(systemName: "xmark") }.buttonStyle(.borderless)
        }
        .padding(.horizontal, 12).padding(.vertical, 8)
        .background(Color.yellow.opacity(0.1))
    }
}
