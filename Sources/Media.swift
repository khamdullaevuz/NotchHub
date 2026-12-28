import AppKit
import SwiftUI

/// Reads now-playing info for any app (Spotify, Music, browsers, VLC…) through the bridge process.
final class MediaModel: ObservableObject {
    static let shared = MediaModel()

    @Published private(set) var title = ""
    @Published private(set) var artist = ""
    @Published private(set) var playing = false
    @Published private(set) var duration: Double = 0
    @Published private(set) var artwork: NSImage?
    @Published private(set) var tint = Color.white
    @Published private(set) var appName = ""
    @Published private(set) var appIcon: NSImage?
    private var bundleID = ""
    private var elapsedBase: Double = 0
    private var stamp = Date()

    var hasTrack: Bool { !title.isEmpty }

    private var process: Process?
    private var buffer = Data()
    private var stopping = false

    func elapsed(at now: Date = Date()) -> Double {
        let e = elapsedBase + (playing ? now.timeIntervalSince(stamp) : 0)
        return duration > 0 ? min(max(e, 0), duration) : max(e, 0)
    }

    func start() {
        guard let lib = Bundle.main.path(forResource: "NowPlayingBridge", ofType: "dylib"),
              let script = Bundle.main.path(forResource: "nowplaying", ofType: "pl") else { return }
        let p = Process(), out = Pipe()
        p.executableURL = URL(fileURLWithPath: "/usr/bin/perl")
        p.arguments = [script, lib]
        p.standardOutput = out
        p.standardError = FileHandle.nullDevice
        buffer.removeAll()
        out.fileHandleForReading.readabilityHandler = { [weak self] h in
            let chunk = h.availableData
            if chunk.isEmpty { h.readabilityHandler = nil; return }
            DispatchQueue.main.async { self?.consume(chunk) }
        }
        p.terminationHandler = { [weak self] _ in
            DispatchQueue.main.asyncAfter(deadline: .now() + 5) {
                guard let self, !self.stopping else { return }
                self.start()
            }
        }
        do { try p.run(); process = p } catch { NSLog("NotchHub: media bridge failed: \(error)") }
    }

    func stop() { stopping = true; process?.terminate() }

    private func consume(_ data: Data) {
        buffer.append(data)
        while let nl = buffer.firstIndex(of: 10) {
            let line = buffer.subdata(in: buffer.startIndex..<nl)
            buffer.removeSubrange(buffer.startIndex...nl)
            if let o = try? JSONSerialization.jsonObject(with: line) as? [String: Any] { apply(o) }
        }
    }

    private func apply(_ o: [String: Any]) {
        let newTitle = o["title"] as? String ?? "", newArtist = o["artist"] as? String ?? ""
        let changed = newTitle != title || newArtist != artist
        if let s = o["artwork"] as? String, let d = Data(base64Encoded: s), let img = NSImage(data: d) {
            artwork = Thumbs.flatten(img, side: 256)   // covers can be thousands of pixels wide
            tint = Self.averageColor(img)
        } else if changed {
            artwork = nil
            tint = .white
        }
        title = newTitle
        artist = newArtist
        playing = (o["playing"] as? NSNumber)?.boolValue ?? false
        duration = (o["duration"] as? NSNumber)?.doubleValue ?? 0
        elapsedBase = (o["elapsedtime"] as? NSNumber)?.doubleValue ?? 0
        stamp = (o["timestamp"] as? NSNumber).map { Date(timeIntervalSince1970: $0.doubleValue) } ?? Date()

        let bid = o["bundle"] as? String ?? ""
        if bid != bundleID {
            bundleID = bid
            if let u = NSWorkspace.shared.urlForApplication(withBundleIdentifier: bid) {
                appName = FileManager.default.displayName(atPath: u.path).replacingOccurrences(of: ".app", with: "")
                appIcon = nil
                DispatchQueue.global(qos: .userInitiated).async {
                    let icon = Thumbs.flatten(NSWorkspace.shared.icon(forFile: u.path), side: 64)
                    DispatchQueue.main.async { if self.bundleID == bid { self.appIcon = icon } }
                }
            } else { appName = ""; appIcon = nil }
        }
    }

    func openApp() {
        if let u = NSWorkspace.shared.urlForApplication(withBundleIdentifier: bundleID) { NSWorkspace.shared.open(u) }
    }

    // MARK: Commands

    private static let handle = dlopen("/System/Library/PrivateFrameworks/MediaRemote.framework/MediaRemote", RTLD_NOW)

    private func send(_ command: Int) {
        guard let s = dlsym(Self.handle, "MRMediaRemoteSendCommand") else { return }
        typealias F = @convention(c) (Int, CFDictionary?) -> Bool
        _ = unsafeBitCast(s, to: F.self)(command, nil)
    }

    func toggle() {
        elapsedBase = elapsed(); stamp = Date()
        send(playing ? 1 : 0)
        playing.toggle()
    }
    func next() { send(4) }
    func previous() { send(5) }

    func seek(to t: Double) {
        guard let s = dlsym(Self.handle, "MRMediaRemoteSetElapsedTime") else { return }
        typealias F = @convention(c) (Double) -> Void
        unsafeBitCast(s, to: F.self)(t)
        elapsedBase = t; stamp = Date()
        objectWillChange.send()
    }

    private static func averageColor(_ image: NSImage) -> Color {
        guard let cg = image.cgImage(forProposedRect: nil, context: nil, hints: nil) else { return .white }
        var px = [UInt8](repeating: 0, count: 4)
        guard let c = CGContext(data: &px, width: 1, height: 1, bitsPerComponent: 8, bytesPerRow: 4,
                                space: CGColorSpaceCreateDeviceRGB(),
                                bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue) else { return .white }
        c.interpolationQuality = .medium
        c.draw(cg, in: CGRect(x: 0, y: 0, width: 1, height: 1))
        let n = NSColor(red: CGFloat(px[0]) / 255, green: CGFloat(px[1]) / 255, blue: CGFloat(px[2]) / 255, alpha: 1)
        // Keep the hue but make it bright enough to read on black.
        return Color(hue: n.hueComponent, saturation: min(n.saturationComponent, 0.65), brightness: max(n.brightnessComponent, 0.85))
    }
}
