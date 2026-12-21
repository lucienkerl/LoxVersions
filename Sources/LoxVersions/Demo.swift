import AppKit
import SwiftUI

// Screenshot-Modus mit Beispieldaten für README und Projektseite.
//
//   LoxVersions.app/Contents/MacOS/LoxVersions --render-screenshots <Ordner>
//
// Rendert jede Szene hell und dunkel als PNG (2x) und beendet sich. Liest und schreibt
// keine echten Daten: der Store läuft im Demo-Modus ohne Festplatte, Netz und Timer.
// Der Workflow .github/workflows/screenshots.yml ruft das bei jeder App-Änderung auf.

enum DemoScene: String, CaseIterable {
    /// Alltag: aktuelle Version je Kanal oben, ältere Tests darunter, zwei laufen.
    case overview
    /// Eine neue Testversion wird gerade geladen.
    case download
    /// Neue LoxVersions-Version auf GitHub.
    case update
    /// Erster Start: nichts installiert, alles aus dem Feed ladbar.
    case first
}

enum DemoData {
    private static func day(_ offset: Int) -> Date {
        Calendar.current.date(byAdding: .day, value: offset, to: Date())!
    }

    private static func version(_ v: String, _ history: [(Level, Int)], current: [Level] = [],
                                origin: Level? = nil, installed: Int? = nil, external: Bool = false) -> ConfigVersion {
        var c = ConfigVersion(version: v)
        c.history = history.map { LevelEvent(level: $0.0, date: day($0.1)) }
        c.currentLevels = current
        c.originLevel = origin
        c.isExternal = external
        c.size = 640_000_000
        c.downloadURL = "https://updatefiles.loxone.com/macOS/demo/\(v).dmg"
        if let installed {
            c.installedPath = external ? "/Applications/Loxone Config \(v).app" : "/demo/versions/\(v)/Loxone Config.app"
            c.installedAt = day(installed)
        }
        return c
    }

    /// Versionen der Szene, neueste zuerst.
    static func versions(_ scene: DemoScene) -> [ConfigVersion] {
        switch scene {
        case .first:
            return [
                version("17.4.12.21", [(.test, -1)], current: [.test]),
                version("17.4.11.30", [(.test, -20), (.beta, -6)], current: [.beta]),
                version("17.3.12.11", [(.beta, -30), (.release, -9)], current: [.release]),
            ]
        case .download:
            return [version("17.4.12.24", [(.test, 0)], current: [.test])]
                + versions(.overview).map { v in
                    var v = v
                    v.currentLevels.removeAll { $0 == .test }
                    return v
                }
        case .overview, .update:
            return [
                version("17.4.12.21", [(.test, -1)], current: [.test], origin: .test, installed: -1),
                version("17.4.12.18", [(.test, -3)], origin: .test, installed: -3),
                version("17.4.12.15", [(.test, -6)], origin: .test, installed: -6),
                version("17.4.11.30", [(.test, -20), (.beta, -6)], current: [.beta], origin: .test, installed: -20),
                version("17.3.12.11", [(.beta, -30), (.release, -9)], current: [.release], origin: .beta, installed: -30),
                version("17.3.11.23", [(.beta, -60), (.release, -45)], origin: .release, installed: -45),
                version("17.2.10.21", [], installed: -120, external: true),
            ]
        }
    }

    static func running(_ scene: DemoScene) -> Set<String> {
        guard scene != .first else { return [] }
        return Set(versions(scene).filter { ["17.4.12.21", "17.3.12.11"].contains($0.version) }.compactMap(\.installedPath))
    }

    static func downloads(_ scene: DemoScene) -> [String: Double] {
        scene == .download ? ["17.4.12.24": 0.42] : [:]
    }

    /// Nächste Nebenversion der laufenden App, damit der Hinweis plausibel aussieht.
    static func appUpdate(_ scene: DemoScene) -> AppRelease? {
        guard scene == .update else { return nil }
        let parts = AppUpdater.currentVersion.split(separator: ".").compactMap { Int($0) }
        let next = parts.count >= 2 ? "\(parts[0]).\(parts[1] + 1).0" : "2.0.0"
        return AppRelease(version: next, pageURL: URL(string: "https://github.com/lucienkerl/LoxVersions/releases")!,
                          downloadURL: nil)
    }
}

@MainActor
enum ScreenshotRenderer {
    static func run(to dir: String) {
        _ = NSApplication.shared
        NSApp.setActivationPolicy(.prohibited)
        try? FileManager.default.createDirectory(atPath: dir, withIntermediateDirectories: true)
        for scene in DemoScene.allCases {
            let store = Store(demo: scene)
            for dark in [false, true] {
                let name = "mac-\(scene.rawValue)\(dark ? "-dark" : "").png"
                render(MenuContent().environmentObject(store), dark: dark,
                       to: URL(fileURLWithPath: dir).appendingPathComponent(name))
            }
            // Nur der Update-Hinweis, für die README
            if let release = store.appUpdate {
                render(VStack(spacing: 0) { UpdateBanner(release: release) }.frame(width: 380).environmentObject(store),
                       dark: false, to: URL(fileURLWithPath: dir).appendingPathComponent("mac-update-banner.png"))
            }
        }
    }

    /// Rendert eine Ansicht in fester 2x-Auflösung, unabhängig vom Bildschirm (auch in CI).
    private static func render<V: View>(_ view: V, dark: Bool, to url: URL) {
        let appearance = NSAppearance(named: dark ? .darkAqua : .aqua)!
        let host = NSHostingView(rootView: view
            .environment(\.colorScheme, dark ? .dark : .light)
            .background(Color(nsColor: .windowBackgroundColor)))
        host.appearance = appearance
        let size = host.fittingSize
        let window = NSWindow(contentRect: NSRect(origin: .zero, size: size), styleMask: .borderless,
                              backing: .buffered, defer: false)
        window.appearance = appearance
        window.contentView = host
        host.frame = NSRect(origin: .zero, size: size)
        host.layoutSubtreeIfNeeded()

        let rep = NSBitmapImageRep(bitmapDataPlanes: nil, pixelsWide: Int(size.width * 2), pixelsHigh: Int(size.height * 2),
                                   bitsPerSample: 8, samplesPerPixel: 4, hasAlpha: true, isPlanar: false,
                                   colorSpaceName: .deviceRGB, bytesPerRow: 0, bitsPerPixel: 0)!
        rep.size = size
        appearance.performAsCurrentDrawingAppearance {
            host.cacheDisplay(in: host.bounds, to: rep)
        }
        try? rep.representation(using: .png, properties: [:])?.write(to: url)
        print(url.lastPathComponent, rep.pixelsWide, rep.pixelsHigh)
    }
}
