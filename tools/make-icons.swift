// Erzeugt alle Icons von LoxVersions aus einer Zeichnung.
//
//   swift tools/make-icons.swift
//
// Ausgabe:
//   Resources/AppIcon.icns                      App-Icon macOS (klassisch)
//   Resources/Assets.xcassets                   App-Icon macOS als Asset-Katalog
//   Resources/MenuBarIcon[Busy][@2x].png        Menüleiste macOS (Template, nur Alpha)
//   windows/LoxVersions.Windows/Assets/*.ico    App- und Tray-Icons Windows
//   docs/icon.png                               Icon für die README
//
// Motiv: drei gestapelte Karten (Versionen) in Schwarz auf Grün, vorne ein
// Loxone-artiger Dreiviertel-„Kreis“ (stark gerundetes Quadrat), unten rechts offen.
import AppKit

let green = CGColor(srgbRed: 0x8F / 255, green: 0xFF / 255, blue: 0x78 / 255, alpha: 1)
let black = CGColor(srgbRed: 0x14 / 255, green: 0x14 / 255, blue: 0x14 / 255, alpha: 1)
let orange = CGColor(srgbRed: 1, green: 0x9F / 255, blue: 0x0A / 255, alpha: 1)

let root = URL(fileURLWithPath: CommandLine.arguments.count > 1 ? CommandLine.arguments[1] : FileManager.default.currentDirectoryPath)

// MARK: - Zeichnen

/// Rendert eine Zeichnung im Raster `units`×`units` (y nach unten) auf `px`×`px` Pixel.
func render(_ px: Int, units: CGFloat, _ draw: (CGContext) -> Void) -> CGImage {
    let ctx = CGContext(data: nil, width: px, height: px, bitsPerComponent: 8, bytesPerRow: 0,
                        space: CGColorSpace(name: CGColorSpace.sRGB)!,
                        bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue)!
    ctx.interpolationQuality = .high
    ctx.translateBy(x: 0, y: CGFloat(px))
    ctx.scaleBy(x: CGFloat(px) / units, y: -CGFloat(px) / units)
    draw(ctx)
    return ctx.makeImage()!
}

func rounded(_ r: CGRect, _ radius: CGFloat) -> CGPath {
    CGPath(roundedRect: r, cornerWidth: radius, cornerHeight: radius, transform: nil)
}

/// Loxone-artiger „Dreiviertelkreis“ um `c`: ein Quadrat mit sehr stark gerundeten Ecken
/// (fast gerade Seiten) als Rahmen füllen, dann das Viertel unten rechts mit `gap` übermalen.
func ring(_ ctx: CGContext, center c: CGPoint, outer: CGFloat, inner: CGFloat, color: CGColor, gap: () -> Void) {
    let radius = outer * 0.7, thickness = outer - inner
    let p = CGMutablePath()
    p.addPath(rounded(CGRect(x: c.x - outer, y: c.y - outer, width: outer * 2, height: outer * 2), radius))
    p.addPath(rounded(CGRect(x: c.x - inner, y: c.y - inner, width: inner * 2, height: inner * 2),
                      max(radius - thickness, inner * 0.3)))
    ctx.addPath(p); ctx.setFillColor(color); ctx.fillPath(using: .evenOdd)
    ctx.saveGState()
    ctx.clip(to: CGRect(x: c.x, y: c.y, width: outer + 1, height: outer + 1))
    gap()
    ctx.restoreGState()
}

/// Großes App-Icon im 1024er Raster. `inset`/`radius` bestimmen die grüne Fläche.
func appIcon(_ ctx: CGContext, inset: CGFloat, radius: CGFloat) {
    ctx.addPath(rounded(CGRect(x: inset, y: inset, width: 1024 - 2 * inset, height: 1024 - 2 * inset), radius))
    ctx.setFillColor(green); ctx.fillPath()

    let size: CGFloat = 340, step: CGFloat = 74, stroke: CGFloat = 46, r: CGFloat = 72, x0: CGFloat = 268
    for k in [2, 1] {
        let card = CGRect(x: x0 + step * CGFloat(k), y: x0 + step * CGFloat(2 - k), width: size, height: size)
        ctx.addPath(rounded(card, r)); ctx.setFillColor(green); ctx.fillPath()
        ctx.addPath(rounded(card, r)); ctx.setStrokeColor(black); ctx.setLineWidth(stroke); ctx.strokePath()
    }
    let front = CGRect(x: x0, y: x0 + 2 * step, width: size, height: size)
    ctx.addPath(rounded(front.insetBy(dx: -stroke / 2, dy: -stroke / 2), r + stroke / 2))
    ctx.setFillColor(black); ctx.fillPath()
    ring(ctx, center: CGPoint(x: front.midX, y: front.midY), outer: 104, inner: 70, color: green) {
        ctx.setFillColor(black); ctx.fill(CGRect(x: front.midX, y: front.midY, width: 200, height: 200))
    }
}

/// Kleines Symbol im 32er Raster, einfarbig; Aussparungen sind transparent.
func glyph(_ ctx: CGContext, color: CGColor, busy: Bool) {
    // drei Karten: hinten und Mitte als Umriss, vorne gefüllt mit ausgespartem Ring
    let size: CGFloat = 15.6, step: CGFloat = 5.6, line: CGFloat = 2.2, gap: CGFloat = 1.7
    let back = CGRect(x: 2 + 2 * step, y: 2.2, width: size, height: size)
    let middle = back.offsetBy(dx: -step, dy: step)
    let front = middle.offsetBy(dx: -step, dy: step)

    func clear(_ r: CGRect) {
        ctx.setBlendMode(.clear)
        ctx.addPath(rounded(r.insetBy(dx: -gap - line / 2, dy: -gap - line / 2), 4 + gap)); ctx.fillPath()
        ctx.setBlendMode(.normal)
    }
    ctx.setStrokeColor(color); ctx.setLineWidth(line)
    ctx.addPath(rounded(back, 3.6)); ctx.strokePath()
    clear(middle)
    ctx.addPath(rounded(middle, 3.6)); ctx.strokePath()
    clear(front)
    ctx.addPath(rounded(front.insetBy(dx: -line / 2, dy: -line / 2), 3.6 + line / 2))
    ctx.setFillColor(color); ctx.fillPath()

    ctx.setBlendMode(.clear)
    ring(ctx, center: CGPoint(x: front.midX, y: front.midY), outer: 5.2, inner: 3.0, color: color) {
        ctx.setBlendMode(.normal); ctx.setFillColor(color)
        ctx.fill(CGRect(x: front.midX, y: front.midY, width: 6, height: 6))
    }
    ctx.setBlendMode(.normal)

    if busy {
        ctx.setBlendMode(.clear)
        ctx.fillEllipse(in: CGRect(x: 25.5 - 6.4, y: 26 - 6.4, width: 12.8, height: 12.8))
        ctx.setBlendMode(.normal)
        ctx.setFillColor(color)
        ctx.fillEllipse(in: CGRect(x: 25.5 - 4.5, y: 26 - 4.5, width: 9, height: 9))
    }
}

/// Windows-Tray und kleine Windows-App-Icons: grünes Kärtchen mit dunklem Symbol.
func trayWin(_ px: Int, busy: Bool) -> CGImage {
    let symbol = render(px, units: 32) { ctx in
        ctx.translateBy(x: 3.2, y: 3.2); ctx.scaleBy(x: 0.8, y: 0.8)
        glyph(ctx, color: black, busy: false)
    }
    return render(px, units: 32) { ctx in
        ctx.addPath(rounded(CGRect(x: 0, y: 0, width: 32, height: 32), 7))
        ctx.setFillColor(green); ctx.fillPath()
        // Symbol ungespiegelt einsetzen (render() hat y bereits umgedreht)
        ctx.saveGState(); ctx.translateBy(x: 0, y: 32); ctx.scaleBy(x: 1, y: -1)
        ctx.draw(symbol, in: CGRect(x: 0, y: 0, width: 32, height: 32))
        ctx.restoreGState()
        if busy {
            ctx.setFillColor(orange); ctx.setStrokeColor(black); ctx.setLineWidth(1.6)
            ctx.addEllipse(in: CGRect(x: 25 - 6.2, y: 25 - 6.2, width: 12.4, height: 12.4))
            ctx.drawPath(using: .fillStroke)
        }
    }
}

// MARK: - Dateien

func png(_ img: CGImage) -> Data {
    NSBitmapImageRep(cgImage: img).representation(using: .png, properties: [:])!
}

func write(_ data: Data, _ path: String) {
    let url = root.appendingPathComponent(path)
    try! FileManager.default.createDirectory(at: url.deletingLastPathComponent(), withIntermediateDirectories: true)
    try! data.write(to: url)
    print("  \(path)")
}

/// ICO mit 32-Bit-DIB-Einträgen (bis 128 px) und PNG für 256 px.
func ico(_ images: [CGImage]) -> Data {
    var entries: [(Int, Data)] = []
    for img in images {
        let n = img.width
        if n >= 256 { entries.append((n, png(img))); continue }
        let rep = NSBitmapImageRep(cgImage: img)
        var d = Data()
        func u32(_ v: UInt32) { withUnsafeBytes(of: v.littleEndian) { d.append(contentsOf: $0) } }
        func u16(_ v: UInt16) { withUnsafeBytes(of: v.littleEndian) { d.append(contentsOf: $0) } }
        let maskRow = ((n + 31) / 32) * 4
        u32(40); u32(UInt32(n)); u32(UInt32(n * 2)); u16(1); u16(32); u32(0)
        u32(UInt32(n * n * 4 + maskRow * n)); u32(0); u32(0); u32(0); u32(0)
        for y in stride(from: n - 1, through: 0, by: -1) {
            for x in 0..<n {
                let c = rep.colorAt(x: x, y: y)!.usingColorSpace(.sRGB)!
                let a = c.alphaComponent
                d.append(contentsOf: [c.blueComponent, c.greenComponent, c.redComponent].map { UInt8(($0 * 255).rounded()) })
                d.append(UInt8((a * 255).rounded()))
            }
        }
        d.append(Data(count: maskRow * n))
        entries.append((n, d))
    }
    var out = Data()
    func u16(_ v: UInt16) { withUnsafeBytes(of: v.littleEndian) { out.append(contentsOf: $0) } }
    func u32(_ v: UInt32) { withUnsafeBytes(of: v.littleEndian) { out.append(contentsOf: $0) } }
    u16(0); u16(1); u16(UInt16(entries.count))
    var offset = 6 + 16 * entries.count
    for (n, data) in entries {
        out.append(UInt8(n >= 256 ? 0 : n)); out.append(UInt8(n >= 256 ? 0 : n)); out.append(0); out.append(0)
        u16(1); u16(32); u32(UInt32(data.count)); u32(UInt32(offset))
        offset += data.count
    }
    for (_, data) in entries { out.append(data) }
    return out
}

print("Icons:")

// macOS App-Icon
let iconset = FileManager.default.temporaryDirectory.appendingPathComponent("AppIcon-\(UUID().uuidString).iconset")
try! FileManager.default.createDirectory(at: iconset, withIntermediateDirectories: true)
for base in [16, 32, 128, 256, 512] {
    for scale in [1, 2] {
        let name = scale == 1 ? "icon_\(base)x\(base).png" : "icon_\(base)x\(base)@2x.png"
        try! png(render(base * scale, units: 1024) { appIcon($0, inset: 100, radius: 185) })
            .write(to: iconset.appendingPathComponent(name))
    }
}
let icns = root.appendingPathComponent("Resources/AppIcon.icns")
try! FileManager.default.createDirectory(at: icns.deletingLastPathComponent(), withIntermediateDirectories: true)
let p = Process()
p.executableURL = URL(fileURLWithPath: "/usr/bin/iconutil")
p.arguments = ["-c", "icns", iconset.path, "-o", icns.path]
try! p.run(); p.waitUntilExit()
try? FileManager.default.removeItem(at: iconset)
print("  Resources/AppIcon.icns")

// macOS Asset-Katalog (für Assets.car / CFBundleIconName, wird von build.sh mit actool übersetzt)
let appiconset = "Resources/Assets.xcassets/AppIcon.appiconset"
var images: [String] = []
for base in [16, 32, 128, 256, 512] {
    for scale in [1, 2] {
        let name = "icon_\(base)x\(base)\(scale == 2 ? "@2x" : "").png"
        write(png(render(base * scale, units: 1024) { appIcon($0, inset: 100, radius: 185) }), "\(appiconset)/\(name)")
        images.append(#"{ "idiom": "mac", "size": "\#(base)x\#(base)", "scale": "\#(scale)x", "filename": "\#(name)" }"#)
    }
}
write(Data("{\n  \"images\": [\n    \(images.joined(separator: ",\n    "))\n  ],\n  \"info\": { \"version\": 1, \"author\": \"xcode\" }\n}\n".utf8),
      "\(appiconset)/Contents.json")
write(Data(#"{ "info": { "version": 1, "author": "xcode" } }"#.utf8), "Resources/Assets.xcassets/Contents.json")

// macOS Menüleiste (18 pt)
for busy in [false, true] {
    let name = busy ? "MenuBarIconBusy" : "MenuBarIcon"
    write(png(render(18, units: 32) { glyph($0, color: black, busy: busy) }), "Resources/\(name).png")
    write(png(render(36, units: 32) { glyph($0, color: black, busy: busy) }), "Resources/\(name)@2x.png")
}

// Windows
let assets = "windows/LoxVersions.Windows/Assets"
let small = [16, 20, 24, 32, 40, 48]
write(ico(small.map { trayWin($0, busy: false) }
          + [64, 128, 256].map { n in render(n, units: 1024) { appIcon($0, inset: 24, radius: 200) } }),
      "\(assets)/AppIcon.ico")
write(ico((small + [64]).map { trayWin($0, busy: false) }), "\(assets)/TrayIdle.ico")
write(ico((small + [64]).map { trayWin($0, busy: true) }), "\(assets)/TrayBusy.ico")

// README
write(png(render(256, units: 1024) { appIcon($0, inset: 100, radius: 185) }), "docs/icon.png")
