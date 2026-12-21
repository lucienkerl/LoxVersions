// Baut die Bilder mit nachgestellter Menüleiste (macOS) und Taskleiste (Windows)
// um die gerenderten Popups herum.
//
//   swift tools/make-screenshots.swift
//
// Eingaben:  docs/screens/mac-overview.png, docs/screens/mac-overview-dark.png (2x),
//            docs/screens/windows-overview.png (beide aus --render-screenshots),
//            Resources/MenuBarIcon@2x.png, windows/LoxVersions.Windows/Assets/TrayIdle.ico
// Ausgaben:  docs/screens/mac-desktop.png, docs/screens/mac-desktop-dark.png, docs/screens/windows-desktop.png
//
// Läuft automatisch in .github/workflows/screenshots.yml.
import AppKit

let root = URL(fileURLWithPath: FileManager.default.currentDirectoryPath)
func load(_ p: String) -> NSImage { NSImage(contentsOf: root.appendingPathComponent(p))! }

func canvas(_ w: Int, _ h: Int, _ draw: () -> Void) -> NSBitmapImageRep {
    let rep = NSBitmapImageRep(bitmapDataPlanes: nil, pixelsWide: w, pixelsHigh: h, bitsPerSample: 8,
                               samplesPerPixel: 4, hasAlpha: true, isPlanar: false,
                               colorSpaceName: .deviceRGB, bytesPerRow: 0, bitsPerPixel: 0)!
    rep.size = NSSize(width: w, height: h)
    NSGraphicsContext.saveGraphicsState()
    NSGraphicsContext.current = NSGraphicsContext(bitmapImageRep: rep)
    NSGraphicsContext.current?.imageInterpolation = .high
    draw()
    NSGraphicsContext.restoreGraphicsState()
    return rep
}

func save(_ rep: NSBitmapImageRep, _ path: String) {
    try! rep.representation(using: .png, properties: [:])!.write(to: root.appendingPathComponent(path))
    print("  \(path)")
}

func symbol(_ name: String, _ size: CGFloat, _ color: NSColor, weight: NSFont.Weight = .regular) -> NSImage {
    let cfg = NSImage.SymbolConfiguration(pointSize: size, weight: weight)
        .applying(.init(paletteColors: [color]))
    return NSImage(systemSymbolName: name, accessibilityDescription: nil)!.withSymbolConfiguration(cfg)!
}

func tinted(_ img: NSImage, _ color: NSColor, _ size: NSSize) -> NSImage {
    NSImage(size: size, flipped: false) { r in
        img.draw(in: r); color.set(); r.fill(using: .sourceAtop); return true
    }
}

func text(_ s: String, _ font: NSFont, _ color: NSColor, at p: NSPoint) -> CGFloat {
    let a: [NSAttributedString.Key: Any] = [.font: font, .foregroundColor: color]
    (s as NSString).draw(at: p, withAttributes: a)
    return (s as NSString).size(withAttributes: a).width
}

func gradient(_ colors: [NSColor], _ rect: NSRect, angle: CGFloat) {
    NSGradient(colors: colors)!.draw(in: rect, angle: angle)
}

func shadowed(_ radius: CGFloat, _ offset: CGFloat, _ alpha: CGFloat, _ draw: () -> Void) {
    NSGraphicsContext.saveGraphicsState()
    let sh = NSShadow()
    sh.shadowBlurRadius = radius; sh.shadowOffset = NSSize(width: 0, height: -offset)
    sh.shadowColor = NSColor.black.withAlphaComponent(alpha)
    sh.set()
    draw()
    NSGraphicsContext.restoreGraphicsState()
}

// MARK: - macOS (alles in 2x-Pixeln)

func mac(dark: Bool) -> NSBitmapImageRep {
    let popup = load(dark ? "docs/screens/mac-overview-dark.png" : "docs/screens/mac-overview.png")
    let pw = popup.representations[0].pixelsWide, ph = popup.representations[0].pixelsHigh
    let bar: CGFloat = 48
    let W = 1280, H = Int(bar) + 12 + ph + 56
    return canvas(W, H) {
        let full = NSRect(x: 0, y: 0, width: W, height: H)
        gradient(dark ? [NSColor(calibratedRed: 0.10, green: 0.12, blue: 0.22, alpha: 1),
                         NSColor(calibratedRed: 0.27, green: 0.16, blue: 0.36, alpha: 1)]
                      : [NSColor(calibratedRed: 0.55, green: 0.72, blue: 0.95, alpha: 1),
                         NSColor(calibratedRed: 0.86, green: 0.75, blue: 0.93, alpha: 1)], full, angle: 300)

        // Menüleiste
        let barRect = NSRect(x: 0, y: CGFloat(H) - bar, width: CGFloat(W), height: bar)
        (dark ? NSColor(white: 0.12, alpha: 0.78) : NSColor(white: 1, alpha: 0.55)).setFill()
        barRect.fill()
        let fg = dark ? NSColor.white : NSColor.black
        let y = barRect.minY + 10, font = NSFont.systemFont(ofSize: 26), bold = NSFont.boldSystemFont(ofSize: 26)
        symbol("apple.logo", 28, fg).draw(at: NSPoint(x: 36, y: barRect.minY + 9), from: .zero, operation: .sourceOver, fraction: 1)
        var x: CGFloat = 96
        x += text("Finder", bold, fg, at: NSPoint(x: x, y: y)) + 40
        for item in ["Ablage", "Bearbeiten", "Darstellung"] {
            x += text(item, font, fg, at: NSPoint(x: x, y: y)) + 36
        }

        // rechts: Uhr, Kontrollzentrum, Akku, WLAN, LoxVersions (hervorgehoben)
        var rx = CGFloat(W) - 32
        let clock = "Sa. 20. Dez.  09:41"
        let cw = (clock as NSString).size(withAttributes: [.font: font]).width
        rx -= cw; _ = text(clock, font, fg, at: NSPoint(x: rx, y: y))
        for name in ["switch.2", "battery.75percent", "wifi"] {
            let s = symbol(name, 26, fg)
            rx -= s.size.width + 36
            s.draw(at: NSPoint(x: rx, y: barRect.midY - s.size.height / 2), from: .zero, operation: .sourceOver, fraction: 1)
        }
        rx -= 36 + 52
        let hl = NSRect(x: rx, y: barRect.minY + 4, width: 52, height: bar - 8)
        (dark ? NSColor(white: 1, alpha: 0.22) : NSColor(white: 0, alpha: 0.12)).setFill()
        NSBezierPath(roundedRect: hl, xRadius: 10, yRadius: 10).fill()
        tinted(load("Resources/MenuBarIcon@2x.png"), fg, NSSize(width: 36, height: 36))
            .draw(in: NSRect(x: hl.midX - 18, y: hl.midY - 18, width: 36, height: 36))

        // Popup unter dem Symbol
        let px = min(hl.midX - CGFloat(pw) / 2, CGFloat(W) - CGFloat(pw) - 24)
        let pr = NSRect(x: px, y: barRect.minY - 12 - CGFloat(ph), width: CGFloat(pw), height: CGFloat(ph))
        let shape = NSBezierPath(roundedRect: pr, xRadius: 24, yRadius: 24)
        shadowed(40, 16, dark ? 0.6 : 0.3) { NSColor.windowBackgroundColor.setFill(); shape.fill() }
        NSGraphicsContext.saveGraphicsState(); shape.addClip()
        popup.draw(in: pr); NSGraphicsContext.restoreGraphicsState()
        (dark ? NSColor(white: 1, alpha: 0.18) : NSColor(white: 0, alpha: 0.14)).setStroke()
        shape.lineWidth = 2; shape.stroke()
    }
}

// MARK: - Windows (1x-Pixel wie die Aufnahme)

func windows() -> NSBitmapImageRep {
    // docs/screens/windows-overview.png ist genau das Fenster
    var rect = CGRect.zero
    let cg = load("docs/screens/windows-overview.png").cgImage(forProposedRect: &rect, context: nil, hints: nil)!
    let pw = cg.width, ph = cg.height
    let bar: CGFloat = 48
    let W = 640, H = Int(bar) + 12 + ph + 40
    let popup = NSImage(cgImage: cg, size: NSSize(width: pw, height: ph))
    return canvas(W, H) {
        let full = NSRect(x: 0, y: 0, width: W, height: H)
        gradient([NSColor(calibratedRed: 0.02, green: 0.20, blue: 0.48, alpha: 1),
                  NSColor(calibratedRed: 0.20, green: 0.52, blue: 0.88, alpha: 1),
                  NSColor(calibratedRed: 0.70, green: 0.84, blue: 0.98, alpha: 1)], full, angle: 70)

        // Taskleiste
        let barRect = NSRect(x: 0, y: 0, width: CGFloat(W), height: bar)
        NSColor(white: 0.95, alpha: 0.96).setFill(); barRect.fill()
        NSColor(white: 0, alpha: 0.08).setFill(); NSRect(x: 0, y: bar - 1, width: CGFloat(W), height: 1).fill()
        let fg = NSColor(white: 0.1, alpha: 1)

        var rx = CGFloat(W) - 16
        let small = NSFont.systemFont(ofSize: 12)
        let date = "20.12.2026", time = "09:41"
        let dw = (date as NSString).size(withAttributes: [.font: small]).width
        rx -= dw
        _ = text(time, small, fg, at: NSPoint(x: rx + dw - (time as NSString).size(withAttributes: [.font: small]).width, y: 25))
        _ = text(date, small, fg, at: NSPoint(x: rx, y: 8))
        rx -= 16
        // Netzwerk, Lautstärke, Akku als Gruppe
        let group = NSRect(x: rx - 84, y: 8, width: 84, height: 32)
        rx = group.minX
        var gx = group.minX + 8
        for name in ["wifi", "speaker.wave.2", "battery.75percent"] {
            let s = symbol(name, 13, fg)
            s.draw(at: NSPoint(x: gx, y: group.midY - s.size.height / 2), from: .zero, operation: .sourceOver, fraction: 1)
            gx += 26
        }
        // LoxVersions-Tray-Icon (hervorgehoben)
        let hl = NSRect(x: rx - 6 - 32, y: 8, width: 32, height: 32)
        NSColor(white: 0, alpha: 0.07).setFill()
        NSBezierPath(roundedRect: hl, xRadius: 5, yRadius: 5).fill()
        load("windows/LoxVersions.Windows/Assets/TrayIdle.ico")
            .draw(in: NSRect(x: hl.midX - 8, y: hl.midY - 8, width: 16, height: 16))
        // Überlauf-Pfeil
        let chevron = symbol("chevron.up", 11, fg, weight: .medium)
        chevron.draw(at: NSPoint(x: hl.minX - 8 - 16 + (16 - chevron.size.width) / 2, y: 24 - chevron.size.height / 2),
                     from: .zero, operation: .sourceOver, fraction: 1)

        // Popup über der Taskleiste, rechts
        let pr = NSRect(x: CGFloat(W) - CGFloat(pw) - 12, y: bar + 12, width: CGFloat(pw), height: CGFloat(ph))
        let shape = NSBezierPath(roundedRect: pr, xRadius: 8, yRadius: 8)
        shadowed(24, 8, 0.35) { NSColor.white.setFill(); shape.fill() }
        NSGraphicsContext.saveGraphicsState(); shape.addClip()
        popup.draw(in: pr)
        NSGraphicsContext.restoreGraphicsState()
        NSColor(white: 0, alpha: 0.18).setStroke(); shape.lineWidth = 1; shape.stroke()
    }
}

print("Screenshots:")
save(mac(dark: false), "docs/screens/mac-desktop.png")
save(mac(dark: true), "docs/screens/mac-desktop-dark.png")
save(windows(), "docs/screens/windows-desktop.png")
