// Draws the app icon. Usage: swift Icon/make-icon.swift   (writes Icon/AppIcon.icns)
import AppKit

let space = CGColorSpace(name: CGColorSpace.sRGB)!
func rgb(_ h: Int, _ a: CGFloat = 1) -> CGColor {
    CGColor(colorSpace: space, components: [CGFloat(h >> 16 & 255) / 255, CGFloat(h >> 8 & 255) / 255, CGFloat(h & 255) / 255, a])!
}
func gradient(_ c: [CGColor]) -> CGGradient { CGGradient(colorsSpace: space, colors: c as CFArray, locations: nil)! }

/// Drawn on Apple's 1024 grid: an 824-point tile with a 100-point margin.
func draw(_ c: CGContext) {
    let tile = CGRect(x: 100, y: 100, width: 824, height: 824)
    let shape = CGPath(roundedRect: tile, cornerWidth: 186, cornerHeight: 186, transform: nil)
    c.saveGState()
    c.setShadow(offset: CGSize(width: 0, height: -10), blur: 24, color: rgb(0x000000, 0.35))
    c.addPath(shape); c.setFillColor(rgb(0x5B2BE0)); c.fillPath()
    c.restoreGState()

    c.addPath(shape); c.clip()
    c.drawLinearGradient(gradient([rgb(0xFF5C8A), rgb(0x9A3DF0), rgb(0x3A2BD8)]), start: CGPoint(x: 200, y: 924), end: CGPoint(x: 824, y: 100), options: [])
    c.drawRadialGradient(gradient([rgb(0xFF7FB0, 0.6), rgb(0xFF7FB0, 0)]), startCenter: CGPoint(x: 512, y: 430), startRadius: 0,
                         endCenter: CGPoint(x: 512, y: 430), endRadius: 430, options: [])

    // The open notch, hanging from the top edge with the same flared corners as in the app.
    let l: CGFloat = 304, r: CGFloat = 720, top: CGFloat = 924, bottom: CGFloat = 440, f: CGFloat = 40, b: CGFloat = 120
    let n = CGMutablePath()
    n.move(to: CGPoint(x: l - f, y: top))
    n.addQuadCurve(to: CGPoint(x: l, y: top - f), control: CGPoint(x: l, y: top))
    n.addLine(to: CGPoint(x: l, y: bottom + b))
    n.addQuadCurve(to: CGPoint(x: l + b, y: bottom), control: CGPoint(x: l, y: bottom))
    n.addLine(to: CGPoint(x: r - b, y: bottom))
    n.addQuadCurve(to: CGPoint(x: r, y: bottom + b), control: CGPoint(x: r, y: bottom))
    n.addLine(to: CGPoint(x: r, y: top - f))
    n.addQuadCurve(to: CGPoint(x: r + f, y: top), control: CGPoint(x: r, y: top))
    n.closeSubpath()
    c.saveGState()
    c.setShadow(offset: CGSize(width: 0, height: -18), blur: 50, color: rgb(0x14003A, 0.6))
    c.addPath(n); c.setFillColor(rgb(0x08080C)); c.fillPath()
    c.restoreGState()

    // Equalizer.
    let heights: [CGFloat] = [120, 230, 310, 190, 140], w: CGFloat = 42, gap: CGFloat = 26
    var x = 512 - (w * 5 + gap * 4) / 2
    let bars = CGMutablePath()
    for h in heights {
        bars.addRoundedRect(in: CGRect(x: x, y: 662 - h / 2, width: w, height: h), cornerWidth: w / 2, cornerHeight: w / 2)
        x += w + gap
    }
    c.addPath(bars); c.clip()
    c.drawLinearGradient(gradient([rgb(0xFFC27A), rgb(0xFF6FA0), rgb(0xB98CFF)]), start: CGPoint(x: 300, y: 600), end: CGPoint(x: 724, y: 720), options: [.drawsBeforeStartLocation, .drawsAfterEndLocation])
}

func png(_ side: Int) -> Data {
    let c = CGContext(data: nil, width: side, height: side, bitsPerComponent: 8, bytesPerRow: 0, space: space, bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue)!
    c.scaleBy(x: CGFloat(side) / 1024, y: CGFloat(side) / 1024)
    draw(c)
    return NSBitmapImageRep(cgImage: c.makeImage()!).representation(using: .png, properties: [:])!
}

let here = URL(fileURLWithPath: #filePath).deletingLastPathComponent()
let set = FileManager.default.temporaryDirectory.appendingPathComponent("NotchHub-\(getpid()).iconset")
try FileManager.default.createDirectory(at: set, withIntermediateDirectories: true)
// No 16 and 32 point versions: macOS puts those in a grey frame, but scales the larger ones cleanly.
for s in [128, 256, 512] {
    try png(s).write(to: set.appendingPathComponent("icon_\(s)x\(s).png"))
    try png(s * 2).write(to: set.appendingPathComponent("icon_\(s)x\(s)@2x.png"))
}
let p = Process()
p.executableURL = URL(fileURLWithPath: "/usr/bin/iconutil")
p.arguments = ["-c", "icns", set.path, "-o", here.appendingPathComponent("AppIcon.icns").path]
try p.run(); p.waitUntilExit()
try FileManager.default.removeItem(at: set)
exit(p.terminationStatus)
