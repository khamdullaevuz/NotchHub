import AppKit
import SwiftUI
import UniformTypeIdentifiers
import Combine

/// In the macOS 27 SDK `@State` is a macro whose plugin ships only with Xcode.
/// The alias reaches the property wrapper itself, so Command Line Tools are enough to build.
typealias ViewState = SwiftUI.State

// MARK: - Shell

struct NotchShape: Shape {
    var flare: CGFloat
    var radius: CGFloat
    var animatableData: AnimatablePair<CGFloat, CGFloat> {
        get { .init(flare, radius) }
        set { flare = newValue.first; radius = newValue.second }
    }
    func path(in r: CGRect) -> Path {
        let f = max(flare, 0), b = max(min(radius, r.height - f), 0)
        var p = Path()
        p.move(to: CGPoint(x: r.minX, y: r.minY))
        p.addQuadCurve(to: CGPoint(x: r.minX + f, y: r.minY + f), control: CGPoint(x: r.minX + f, y: r.minY))
        p.addLine(to: CGPoint(x: r.minX + f, y: r.maxY - b))
        p.addQuadCurve(to: CGPoint(x: r.minX + f + b, y: r.maxY), control: CGPoint(x: r.minX + f, y: r.maxY))
        p.addLine(to: CGPoint(x: r.maxX - f - b, y: r.maxY))
        p.addQuadCurve(to: CGPoint(x: r.maxX - f, y: r.maxY - b), control: CGPoint(x: r.maxX - f, y: r.maxY))
        p.addLine(to: CGPoint(x: r.maxX - f, y: r.minY + f))
        p.addQuadCurve(to: CGPoint(x: r.maxX, y: r.minY), control: CGPoint(x: r.maxX - f, y: r.minY))
        p.closeSubpath()
        return p
    }
}

struct NotchView: View {
    @ObservedObject var state: NotchState
    @ObservedObject private var shelf = ShelfStore.shared
    let controller: WeakController

    var body: some View {
        let size = state.body, shape = NotchShape(flare: state.flare, radius: state.open ? 26 : 9)
        ZStack(alignment: .top) {
            Color.black
            if state.open {
                VStack(spacing: 0) {
                    header.frame(height: state.header)
                    page
                        .padding(.horizontal, 18).padding(.top, 6).padding(.bottom, 16)
                        .frame(width: size.width, height: state.tab.height, alignment: .top)
                        .id(state.tab)
                        .transition(.identity)   // cross-fading would draw two pages at once
                }
                .transition(.opacity)
            } else if state.wings {
                CompactView(notchWidth: state.notch.width).frame(height: state.notch.height).transition(.opacity)
            }
        }
        .frame(width: size.width + state.flare * 2, height: size.height, alignment: .top)
        .clipShape(shape)
        .contentShape(shape)
        .onDrop(of: [.fileURL, .image, .url, .text], isTargeted: Binding(get: { shelf.targeted }, set: { on in
            guard !DragSourceView.dragging else { return }
            shelf.targeted = on
            if on { controller.open(.files) }
        })) { ShelfStore.shared.accept($0) }
        .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .top)
        .environment(\.colorScheme, .dark)
        .foregroundStyle(.white)
        .ignoresSafeArea()
    }

    private var header: some View {
        HStack(spacing: 0) {
            HStack(spacing: 2) { ForEach(Tab.left, id: \.self, content: tabButton) }
            Spacer(minLength: state.notch.width)
            HStack(spacing: 2) { ForEach(Tab.right, id: \.self, content: tabButton) }
        }
        .padding(.horizontal, 14)
        .frame(width: NotchState.width)
    }

    private func tabButton(_ t: Tab) -> some View {
        Button { controller.select(t) } label: {
            Image(systemName: state.tab == t && t != .calendar && t != .timer && t != .notes && t != .system ? t.icon + ".fill" : t.icon)
                .font(.system(size: 13, weight: .medium))
                .frame(width: 28, height: 26)
                .background(Circle().fill(state.tab == t ? Color.pink.opacity(0.35) : .clear).padding(1))
                .foregroundStyle(state.tab == t ? .white : .white.opacity(0.65))
                .overlay(alignment: .topTrailing) {
                    if t == .files && !shelf.items.isEmpty {
                        Text("\(min(shelf.items.count, 99))").font(.system(size: 8, weight: .bold))
                            .padding(.horizontal, 3).frame(minWidth: 13, minHeight: 13)
                            .background(Capsule().fill(.blue)).offset(x: 1, y: 0)
                    }
                }
                .contentShape(Rectangle())
        }
        .buttonStyle(PressStyle()).help(t.name).accessibilityLabel(t.name)
    }

    @ViewBuilder private var page: some View {
        switch state.tab {
        case .home: HomeView(controller: controller)
        case .files: FilesView()
        case .clipboard: ClipboardView(state: state, controller: controller)
        case .calendar: CalendarView()
        case .timer: TimerView()
        case .weather: WeatherView()
        case .notes: NotesView()
        case .system: SystemView()
        case .mirror: MirrorView()
        case .settings: SettingsView()
        }
    }
}

struct PressStyle: ButtonStyle {
    func makeBody(configuration: Configuration) -> some View {
        configuration.label.opacity(configuration.isPressed ? 0.55 : 1).scaleEffect(configuration.isPressed ? 0.94 : 1)
    }
}

/// The system switch turns grey in a window that is not focused, so on and off look alike there.
struct MiniSwitch: ToggleStyle {
    func makeBody(configuration c: Configuration) -> some View {
        Button { withAnimation(.easeOut(duration: 0.15)) { c.isOn.toggle() } } label: {
            HStack {
                c.label
                Capsule().fill(c.isOn ? Color.green : .white.opacity(0.2)).frame(width: 30, height: 17)
                    .overlay(alignment: c.isOn ? .trailing : .leading) { Circle().fill(.white).padding(2) }
            }.contentShape(Rectangle())
        }.buttonStyle(.plain).accessibilityAddTraits(.isToggle).accessibilityValue(c.isOn ? "Yoqilgan" : "O'chirilgan")
    }
}

struct Pill: View {
    let title: String
    var icon: String?
    var on = false
    let action: () -> Void
    var body: some View {
        Button(action: action) {
            HStack(spacing: 4) {
                if let icon { Image(systemName: icon).font(.system(size: 10, weight: .semibold)).foregroundStyle(on ? Color.black : .white) }
                Text(title).font(.system(size: 11, weight: .medium)).lineLimit(1)
            }
            .padding(.horizontal, 9).frame(height: 22)
            .background(Capsule().fill(.white.opacity(on ? 0.9 : 0.12)))
            .foregroundStyle(on ? .black : .white)
            .contentShape(Capsule())
        }.buttonStyle(PressStyle())
    }
}

struct Empty: View {
    let icon: String, title: String, hint: String
    var body: some View {
        VStack(spacing: 5) {
            Image(systemName: icon).font(.system(size: 22)).foregroundStyle(.white.opacity(0.5))
            Text(title).font(.system(size: 13, weight: .semibold))
            Text(hint).font(.system(size: 11)).foregroundStyle(.white.opacity(0.55)).multilineTextAlignment(.center)
        }.frame(maxWidth: .infinity, maxHeight: .infinity)
    }
}

// MARK: - Collapsed

struct CompactView: View {
    let notchWidth: CGFloat
    @ObservedObject private var media = MediaModel.shared
    @ObservedObject private var timer = TimerModel.shared
    var body: some View {
        HStack(spacing: 0) {
            Group {
                if media.playing && media.hasTrack { Artwork(size: 20, corner: 5) }
                else { Image(systemName: "timer").font(.system(size: 12, weight: .semibold)).foregroundStyle(.orange) }
            }.frame(width: NotchState.wing)
            Color.clear.frame(width: notchWidth)
            Group {
                if timer.started {
                    TimelineView(.periodic(from: .now, by: 0.5)) { _ in
                        Text(TimerModel.format(timer.remaining)).font(.system(size: 11, weight: .semibold).monospacedDigit())
                            .foregroundStyle(.orange).minimumScaleFactor(0.7).lineLimit(1)
                    }
                } else { Equalizer(active: media.playing, color: media.tint) }
            }.frame(width: NotchState.wing)
        }
    }
}

struct Artwork: View {
    let size: CGFloat, corner: CGFloat
    @ObservedObject private var media = MediaModel.shared
    var body: some View {
        Group {
            if let a = media.artwork { Image(nsImage: a).resizable().scaledToFill() }
            else {
                ZStack { Color.white.opacity(0.1); Image(systemName: "music.note").font(.system(size: size * 0.4)).foregroundStyle(.white.opacity(0.5)) }
            }
        }
        .frame(width: size, height: size).clipShape(RoundedRectangle(cornerRadius: corner, style: .continuous))
    }
}

/// Core Animation runs these bars outside our process; a SwiftUI version cost about 15% CPU.
struct Equalizer: View {
    let active: Bool, color: Color
    var body: some View { Bars(active: active, color: NSColor(color)).frame(width: 21, height: 15) }

    private struct Bars: NSViewRepresentable {
        let active: Bool, color: NSColor
        func makeNSView(context: Context) -> BarsView { BarsView() }
        func updateNSView(_ v: BarsView, context: Context) { v.set(active, color) }
    }

    final class BarsView: NSView {
        private let bars = (0..<5).map { _ in CALayer() }
        private var active = false
        override init(frame: NSRect) {
            super.init(frame: frame)
            wantsLayer = true
            for (i, b) in bars.enumerated() {
                b.bounds = CGRect(x: 0, y: 0, width: 2.5, height: 14)
                b.position = CGPoint(x: 1.5 + CGFloat(i) * 4.5, y: 7.5)
                b.cornerRadius = 1.25
                b.transform = CATransform3DMakeScale(1, 0.22, 1)
                layer?.addSublayer(b)
            }
        }
        required init?(coder: NSCoder) { fatalError() }
        // Layers drop their animations when the view leaves a window.
        override func viewDidMoveToWindow() { super.viewDidMoveToWindow(); if window != nil { animate() } }
        func set(_ on: Bool, _ color: NSColor) {
            bars.forEach { $0.backgroundColor = color.cgColor }
            if on != active { active = on; animate() }
        }
        private func animate() {
            for (i, b) in bars.enumerated() {
                b.removeAllAnimations()
                guard active else { continue }
                let a = CAKeyframeAnimation(keyPath: "transform.scale.y")
                let shape: [CGFloat] = [0.3, 0.9, 0.45, 1, 0.35, 0.7, 0.3]
                a.values = shape
                a.duration = 1.5 + Double(i) * 0.23
                a.timeOffset = Double(i) * 0.41
                a.repeatCount = .infinity
                a.calculationMode = .cubic
                a.preferredFrameRateRange = CAFrameRateRange(minimum: 15, maximum: 30, preferred: 30)
                b.add(a, forKey: "eq")
            }
        }
    }
}

// MARK: - Home

struct HomeView: View {
    let controller: WeakController
    @ObservedObject private var media = MediaModel.shared
    @ObservedObject private var weather = WeatherModel.shared
    @ViewState private var scrub: Double?

    var body: some View {
        HStack(spacing: 16) {
            Button(action: media.openApp) { Artwork(size: 128, corner: 18) }.buttonStyle(PressStyle())
            if media.hasTrack { player } else {
                Empty(icon: "music.note", title: "Hozir hech narsa ijro etilmayapti", hint: "Istalgan pleyer yoki brauzerda musiqa yoqing")
            }
            Button { controller.select(.weather) } label: { card }.buttonStyle(PressStyle())
        }
    }

    private var player: some View {
        VStack(alignment: .leading, spacing: 0) {
            HStack(spacing: 6) {
                if !media.appName.isEmpty {
                    Button(action: media.openApp) {
                        HStack(spacing: 5) {
                            if let i = media.appIcon { Image(nsImage: i).resizable().frame(width: 16, height: 16) }
                            Text(media.appName).font(.system(size: 11, weight: .medium)).lineLimit(1)
                        }.padding(.leading, 4).padding(.trailing, 9).frame(height: 22).background(Capsule().fill(.white.opacity(0.12)))
                    }.buttonStyle(PressStyle())
                }
                Spacer()
                Equalizer(active: media.playing, color: media.tint)
            }.frame(height: 22)
            Text(media.title).font(.system(size: 16, weight: .bold)).lineLimit(1).padding(.top, 6)
            Text(media.artist).font(.system(size: 12)).foregroundStyle(.white.opacity(0.6)).lineLimit(1)
            Spacer(minLength: 2)
            TimelineView(.periodic(from: .now, by: 0.5)) { c in progress(c.date) }
            HStack(spacing: 30) {
                control("backward.fill", 15, "Oldingi", media.previous)
                control(media.playing ? "pause.fill" : "play.fill", 22, media.playing ? "Pauza" : "Ijro", media.toggle)
                control("forward.fill", 15, "Keyingi", media.next)
            }.frame(maxWidth: .infinity)
        }.frame(maxWidth: .infinity, maxHeight: 128)
    }

    private func progress(_ now: Date) -> some View {
        let e = scrub ?? media.elapsed(at: now), d = media.duration
        return VStack(spacing: 2) {
            GeometryReader { g in
                ZStack(alignment: .leading) {
                    Capsule().fill(.white.opacity(0.2))
                    Capsule().fill(.white).frame(width: d > 0 ? g.size.width * min(e / d, 1) : 0)
                }
                .frame(height: 5).frame(maxHeight: .infinity).contentShape(Rectangle())
                .gesture(DragGesture(minimumDistance: 0)
                    .onChanged { v in if d > 0 { scrub = d * min(max(v.location.x / g.size.width, 0), 1) } }
                    .onEnded { _ in if let s = scrub { media.seek(to: s) }; scrub = nil })
            }.frame(height: 10)
            HStack {
                Text(TimerModel.format(e, up: false))
                Spacer()
                if d > 0 { Text("−" + TimerModel.format(d - e, up: false)) }
            }.font(.system(size: 10).monospacedDigit()).foregroundStyle(.white.opacity(0.6))
        }
    }

    private func control(_ icon: String, _ size: CGFloat, _ label: String, _ act: @escaping () -> Void) -> some View {
        Button(action: act) { Image(systemName: icon).font(.system(size: size)).frame(width: 34, height: 28).contentShape(Rectangle()) }
            .buttonStyle(PressStyle()).accessibilityLabel(label)
    }

    private var card: some View {
        VStack(alignment: .leading, spacing: 0) {
            Text(weather.city.name).font(.system(size: 12, weight: .semibold)).lineLimit(1)
            Text(weather.temp.map { "\($0)°" } ?? "—").font(.system(size: 36, weight: .light))
            Spacer(minLength: 0)
            Image(systemName: weather.symbol).symbolRenderingMode(.multicolor).font(.system(size: 18))
            Spacer(minLength: 0)
            if weather.temp != nil { Text("↑\(weather.high)°  ↓\(weather.low)°").font(.system(size: 11, weight: .medium)) }
        }
        .padding(11).frame(width: 100, height: 128, alignment: .leading)
        .background(LinearGradient(colors: [Color(red: 0.13, green: 0.32, blue: 0.6), Color(red: 0.3, green: 0.55, blue: 0.82)], startPoint: .top, endPoint: .bottom))
        .clipShape(RoundedRectangle(cornerRadius: 18, style: .continuous))
    }
}

// MARK: - Drag source

/// Drags always copy, so dragging a file out never moves the original.
final class DragSourceView: NSView, NSDraggingSource {
    static var dragging = false
    var writers: () -> [NSPasteboardWriting] = { [] }
    var image: () -> NSImage? = { nil }
    var click: (Int) -> Void = { _ in }
    private var down: NSPoint?

    override func acceptsFirstMouse(for event: NSEvent?) -> Bool { true }
    override func mouseDown(with e: NSEvent) { down = e.locationInWindow }
    override func mouseUp(with e: NSEvent) { if down != nil { click(e.clickCount) }; down = nil }
    override func mouseDragged(with e: NSEvent) {
        guard let d = down, hypot(e.locationInWindow.x - d.x, e.locationInWindow.y - d.y) > 4 else { return }
        down = nil
        let p = convert(e.locationInWindow, from: nil)
        let items = writers().enumerated().map { n, w -> NSDraggingItem in
            let i = NSDraggingItem(pasteboardWriter: w)
            let pic = image() ?? NSImage(systemSymbolName: "doc.text", accessibilityDescription: nil)!
            let k = 48 / max(pic.size.width, pic.size.height, 1), o = CGFloat(min(n, 4)) * 5
            i.setDraggingFrame(NSRect(x: p.x - 24 + o, y: p.y - 24 - o, width: pic.size.width * k, height: pic.size.height * k), contents: pic)
            return i
        }
        guard !items.isEmpty else { return }
        Self.dragging = true
        beginDraggingSession(with: items, event: e, source: self)
    }
    func draggingSession(_ s: NSDraggingSession, sourceOperationMaskFor c: NSDraggingContext) -> NSDragOperation { .copy }
    func draggingSession(_ s: NSDraggingSession, endedAt p: NSPoint, operation: NSDragOperation) { Self.dragging = false }
}

struct DragSource: NSViewRepresentable {
    let writers: () -> [NSPasteboardWriting]
    let image: () -> NSImage?
    let click: (Int) -> Void
    func makeNSView(context: Context) -> DragSourceView { DragSourceView() }
    func updateNSView(_ v: DragSourceView, context: Context) { v.writers = writers; v.image = image; v.click = click }
}

/// Small pictures of files, decoded off the main thread so opening a tab never stalls.
final class Thumbs {
    private static let cache: NSCache<NSURL, NSImage> = { let c = NSCache<NSURL, NSImage>(); c.countLimit = 300; return c }()
    private static let queue = DispatchQueue(label: "thumbs", qos: .userInitiated)

    static func cached(_ url: URL) -> NSImage? { cache.object(forKey: url as NSURL) }

    static func load(_ url: URL) async -> NSImage {
        await withCheckedContinuation { done in
            queue.async {
                if let hit = cached(url) { done.resume(returning: hit); return }
                let img = make(url)
                cache.setObject(img, forKey: url as NSURL)
                done.resume(returning: img)
            }
        }
    }

    private static func make(_ url: URL) -> NSImage {
        if UTType(filenameExtension: url.pathExtension)?.conforms(to: .image) == true,
           let s = CGImageSourceCreateWithURL(url as CFURL, [kCGImageSourceShouldCache: false] as CFDictionary),
           let cg = CGImageSourceCreateThumbnailAtIndex(s, 0, [kCGImageSourceCreateThumbnailFromImageAlways: true,
                                                               kCGImageSourceCreateThumbnailWithTransform: true,
                                                               kCGImageSourceShouldCacheImmediately: true,
                                                               kCGImageSourceThumbnailMaxPixelSize: 120] as CFDictionary) {
            return NSImage(cgImage: cg, size: NSSize(width: cg.width / 2, height: cg.height / 2))
        }
        return flatten(NSWorkspace.shared.icon(forFile: url.path), side: 120)
    }

    /// Draws a multi-size icon or large picture into one small bitmap, ready for the screen.
    static func flatten(_ image: NSImage, side: Int) -> NSImage {
        guard let c = CGContext(data: nil, width: side, height: side, bitsPerComponent: 8, bytesPerRow: 0, space: CGColorSpaceCreateDeviceRGB(),
                                bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue) else { return image }
        let k = CGFloat(side) / max(image.size.width, image.size.height, 1), w = image.size.width * k, h = image.size.height * k
        c.interpolationQuality = .high
        NSGraphicsContext.saveGraphicsState()
        NSGraphicsContext.current = NSGraphicsContext(cgContext: c, flipped: false)
        image.draw(in: NSRect(x: (CGFloat(side) - w) / 2, y: (CGFloat(side) - h) / 2, width: w, height: h))
        NSGraphicsContext.restoreGraphicsState()
        return c.makeImage().map { NSImage(cgImage: $0, size: NSSize(width: side / 2, height: side / 2)) } ?? image
    }
}

struct Thumb: View {
    let url: URL
    @ViewState private var image: NSImage?
    init(url: URL) { self.url = url; _image = ViewState(initialValue: Thumbs.cached(url)) }
    var body: some View {
        ZStack {
            if let image { Image(nsImage: image).resizable().scaledToFit().clipShape(RoundedRectangle(cornerRadius: 5)) }
            else { RoundedRectangle(cornerRadius: 6).fill(.white.opacity(0.08)) }
        }.task(id: url) { if image == nil { image = await Thumbs.load(url) } }
    }
}

// MARK: - Files

struct FilesView: View {
    @ObservedObject private var shelf = ShelfStore.shared
    var body: some View {
        VStack(spacing: 8) {
            HStack(spacing: 6) {
                Text("Fayllar").font(.system(size: 13, weight: .semibold))
                Spacer()
                Pill(title: "Qo'shish", icon: "plus", action: shelf.pick)
                if !shelf.items.isEmpty {
                    Pill(title: "AirDrop", icon: "dot.radiowaves.left.and.right", action: shelf.airDrop)
                    Pill(title: "Nusxalash", icon: "doc.on.doc", action: shelf.copyAll)
                    Pill(title: "Tozalash", icon: "xmark", action: shelf.clear)
                }
            }
            ZStack {
                RoundedRectangle(cornerRadius: 16, style: .continuous).fill(.white.opacity(shelf.targeted ? 0.14 : 0.05))
                RoundedRectangle(cornerRadius: 16, style: .continuous)
                    .strokeBorder(shelf.targeted ? Color.blue : .white.opacity(0.2), style: StrokeStyle(lineWidth: 1.5, dash: [6, 5]))
                if shelf.items.isEmpty {
                    Empty(icon: "tray.and.arrow.down", title: "Fayllarni shu yerga tashlang", hint: "Keyin istalgan joyga sudrab olib chiqasiz")
                } else {
                    ScrollView(.horizontal, showsIndicators: false) {
                        HStack(spacing: 6) { ForEach(shelf.items) { ShelfCell(item: $0) } }.padding(.horizontal, 10)
                    }
                }
            }
        }
    }
}

struct ShelfCell: View {
    let item: ShelfItem
    @ViewState private var hover = false
    var body: some View {
        VStack(spacing: 4) {
            Thumb(url: item.url).frame(width: 56, height: 50)
            Text(item.url.lastPathComponent).font(.system(size: 10)).lineLimit(2).multilineTextAlignment(.center)
                .truncationMode(.middle).frame(height: 26, alignment: .top)
        }
        .padding(5).frame(width: 82)
        .background(RoundedRectangle(cornerRadius: 10).fill(.white.opacity(hover ? 0.12 : 0)))
        .overlay {
            DragSource(writers: { [item.url as NSURL] }, image: { Thumbs.cached(item.url) },
                       click: { if $0 == 2 { NSWorkspace.shared.open(item.url) } })
        }
        .overlay(alignment: .topTrailing) {
            if hover {
                HStack(spacing: 3) {
                    mini("magnifyingglass", "Finderda ko'rsatish") { NSWorkspace.shared.activateFileViewerSelecting([item.url]) }
                    mini("xmark", "Ro'yxatdan olib tashlash") { ShelfStore.shared.remove(item) }
                }.padding(3)
            }
        }
        .onHover { hover = $0 }.help(item.url.path)
    }
}

func mini(_ icon: String, _ label: String, on: Bool = false, _ act: @escaping () -> Void) -> some View {
    Button(action: act) {
        Image(systemName: icon).font(.system(size: 9, weight: .bold)).frame(width: 19, height: 19)
            .background(Circle().fill(Color(white: 0.28))).foregroundStyle(on ? .yellow : .white)
    }.buttonStyle(PressStyle()).help(label).accessibilityLabel(label)
}

// MARK: - Clipboard

struct ClipboardView: View {
    let state: NotchState
    let controller: WeakController
    @ObservedObject private var store = ClipboardStore.shared
    @ObservedObject private var settings = Settings.shared
    @ViewState private var query = ""
    @ViewState private var kind: ClipItem.Kind?
    @ViewState private var copied: UUID?
    @FocusState private var focused: Bool

    private var shown: [ClipItem] {
        store.items.filter { i in
            (kind == nil || i.kind == kind) &&
            (query.isEmpty || i.text.localizedCaseInsensitiveContains(query) || i.app.localizedCaseInsensitiveContains(query)
             || i.paths.contains { $0.localizedCaseInsensitiveContains(query) })
        }.sorted { $0.pinned && !$1.pinned }
    }

    var body: some View {
        let list = shown
        VStack(spacing: 8) {
            HStack(spacing: 6) {
                HStack(spacing: 5) {
                    Image(systemName: "magnifyingglass").font(.system(size: 11)).foregroundStyle(.white.opacity(0.5))
                    TextField("Qidirish", text: $query).textFieldStyle(.plain).font(.system(size: 12)).focused($focused)
                        .onSubmit { if let f = list.first { use(f) } }
                }
                .padding(.horizontal, 9).frame(height: 24).background(Capsule().fill(.white.opacity(0.1)))
                Pill(title: "Hammasi", on: kind == nil) { kind = nil }
                Pill(title: "Matn", on: kind == .text) { kind = .text }
                Pill(title: "Rasm", on: kind == .image) { kind = .image }
                Pill(title: "Fayl", on: kind == .files) { kind = .files }
                Pill(title: "Tozalash", icon: "trash", action: store.clear).help("Qadalganlardan tashqari hammasini o'chirish")
            }
            if list.isEmpty {
                Empty(icon: "clipboard", title: query.isEmpty ? "Hozircha bo'sh" : "Topilmadi",
                      hint: !settings.recordClipboard ? "Yozib borish sozlamalarda o'chirilgan"
                        : store.denied ? "Tizim sozlamalari › Maxfiylik bo'limida NotchHub'ga clipboardni o'qishga ruxsat bering"
                        : "Nusxalangan matn, rasm va fayllar shu yerda chiqadi")
            } else {
                ScrollView(showsIndicators: false) {
                    LazyVGrid(columns: [GridItem(.flexible(), spacing: 8), GridItem(.flexible())], spacing: 8) {
                        ForEach(list) { i in ClipCell(item: i, copied: copied == i.id) { use(i) } }
                    }
                }.clipShape(RoundedRectangle(cornerRadius: 12))
            }
        }
        .onAppear { if state.viaKeyboard { DispatchQueue.main.asyncAfter(deadline: .now() + 0.1) { focused = true } } }
    }

    private func use(_ i: ClipItem) {
        store.copy(i)
        copied = i.id
        DispatchQueue.main.asyncAfter(deadline: .now() + 0.35) { controller.close() }
    }
}

struct ClipCell: View {
    let item: ClipItem
    let copied: Bool
    let use: () -> Void
    @ViewState private var hover = false

    var body: some View {
        HStack(spacing: 9) {
            icon.frame(width: 36, height: 36)
            VStack(alignment: .leading, spacing: 2) {
                Text(item.preview).font(.system(size: 11.5)).lineLimit(2).multilineTextAlignment(.leading)
                HStack(spacing: 4) {
                    if item.pinned { Image(systemName: "pin.fill").font(.system(size: 8)).foregroundStyle(.yellow) }
                    Text(copied ? "Nusxalandi" : [item.app, item.date.formatted(date: .omitted, time: .shortened)].filter { !$0.isEmpty }.joined(separator: " · "))
                        .font(.system(size: 9.5)).foregroundStyle(copied ? .green : .white.opacity(0.45)).lineLimit(1)
                }
            }
            Spacer(minLength: 0)
        }
        .padding(.horizontal, 8).frame(height: 56)
        .background(RoundedRectangle(cornerRadius: 12, style: .continuous).fill(.white.opacity(hover ? 0.16 : 0.08)))
        .overlay { DragSource(writers: writers, image: picture, click: { if $0 == 1 { use() } }) }
        .overlay(alignment: .topTrailing) {
            if hover {
                HStack(spacing: 3) {
                    if item.kind == .files { mini("tray.and.arrow.down", "Fayllar bo'limiga qo'shish") { ShelfStore.shared.add(item.urls) } }
                    mini(item.pinned ? "pin.slash" : "pin", item.pinned ? "Qadashni bekor qilish" : "Qadab qo'yish", on: item.pinned) { ClipboardStore.shared.togglePin(item) }
                    mini("xmark", "O'chirish") { ClipboardStore.shared.remove(item) }
                }.padding(4)
            }
        }
        .onHover { hover = $0 }
        .accessibilityElement(children: .contain)
    }

    @ViewBuilder private var icon: some View {
        if let u = item.imageURL ?? item.urls.first { Thumb(url: u) }
        else {
            Image(systemName: item.isLink ? "link" : "text.alignleft").font(.system(size: 14)).foregroundStyle(.white.opacity(0.7))
                .frame(width: 34, height: 34).background(RoundedRectangle(cornerRadius: 8).fill(.white.opacity(0.1)))
        }
    }
    private func picture() -> NSImage? { (item.imageURL ?? item.urls.first).flatMap(Thumbs.cached) }
    private func writers() -> [NSPasteboardWriting] {
        switch item.kind {
        case .text: return [item.text as NSString]
        case .image: return item.imageURL.map { [$0 as NSURL] } ?? []
        case .files: return item.urls.map { $0 as NSURL }
        }
    }
}

// MARK: - Calendar

struct CalendarView: View {
    @ObservedObject private var model = CalendarModel.shared
    @ViewState private var month = Date()
    private let cal: Calendar = { var c = Calendar(identifier: .gregorian); c.firstWeekday = 2; return c }()
    static let months = ["Yanvar", "Fevral", "Mart", "Aprel", "May", "Iyun", "Iyul", "Avgust", "Sentabr", "Oktabr", "Noyabr", "Dekabr"]

    private var cells: [Date] {
        let first = cal.date(from: cal.dateComponents([.year, .month], from: month))!
        let lead = (cal.component(.weekday, from: first) + 5) % 7
        return (0..<42).map { cal.date(byAdding: .day, value: $0 - lead, to: first)! }
    }

    var body: some View {
        HStack(alignment: .top, spacing: 20) {
            VStack(spacing: 4) {
                HStack {
                    Text("\(Self.months[cal.component(.month, from: month) - 1]) \(String(cal.component(.year, from: month)))").font(.system(size: 13, weight: .semibold))
                    Spacer()
                    mini("chevron.left", "Oldingi oy") { shift(-1) }
                    mini("circle.fill", "Bugun") { month = Date(); model.day = cal.startOfDay(for: Date()) }
                    mini("chevron.right", "Keyingi oy") { shift(1) }
                }
                LazyVGrid(columns: Array(repeating: GridItem(.flexible(), spacing: 0), count: 7), spacing: 1) {
                    ForEach(["Du", "Se", "Cho", "Pay", "Ju", "Sha", "Yak"], id: \.self) { Text($0).font(.system(size: 9, weight: .medium)).foregroundStyle(.white.opacity(0.45)) }
                    ForEach(cells, id: \.self, content: dayCell)
                }
            }.frame(width: 250)
            VStack(alignment: .leading, spacing: 6) {
                Text("\(cal.component(.day, from: model.day)) \(Self.months[cal.component(.month, from: model.day) - 1].lowercased())").font(.system(size: 13, weight: .semibold))
                if model.status != .fullAccess {
                    VStack(spacing: 8) {
                        Text("Uchrashuvlarni ko'rish uchun kalendarga ruxsat kerak").font(.system(size: 11)).foregroundStyle(.white.opacity(0.6)).multilineTextAlignment(.center)
                        Pill(title: "Ruxsat berish", icon: "calendar", action: model.requestAccess)
                    }.frame(maxWidth: .infinity, maxHeight: .infinity)
                } else if model.events.isEmpty {
                    Empty(icon: "calendar", title: "Tadbir yo'q", hint: "Bu kun bo'sh")
                } else {
                    ScrollView(showsIndicators: false) {
                        VStack(alignment: .leading, spacing: 6) {
                            ForEach(Array(model.events.enumerated()), id: \.offset) { _, e in
                                HStack(spacing: 8) {
                                    Capsule().fill(Color(nsColor: e.calendar?.color ?? .systemBlue)).frame(width: 3, height: 26)
                                    VStack(alignment: .leading, spacing: 1) {
                                        Text(e.title ?? "").font(.system(size: 12, weight: .medium)).lineLimit(1)
                                        Text(e.isAllDay ? "Kun bo'yi" : "\(e.startDate.formatted(date: .omitted, time: .shortened)) – \(e.endDate.formatted(date: .omitted, time: .shortened))")
                                            .font(.system(size: 10)).foregroundStyle(.white.opacity(0.55))
                                    }
                                }
                            }
                        }.frame(maxWidth: .infinity, alignment: .leading)
                    }
                }
            }.frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .topLeading)
        }.onAppear { model.reload() }
    }

    private func shift(_ n: Int) { month = cal.date(byAdding: .month, value: n, to: month)! }
    private func dayCell(_ d: Date) -> some View {
        let today = cal.isDateInToday(d), picked = cal.isDate(d, inSameDayAs: model.day), same = cal.isDate(d, equalTo: month, toGranularity: .month)
        return Button { model.day = cal.startOfDay(for: d) } label: {
            Text("\(cal.component(.day, from: d))").font(.system(size: 11, weight: today ? .bold : .regular).monospacedDigit())
                .frame(width: 28, height: 21)
                .background(Capsule().fill(today ? Color.pink : (picked ? .white.opacity(0.22) : .clear)))
                .foregroundStyle(.white.opacity(same ? 1 : 0.3)).contentShape(Rectangle())
        }.buttonStyle(PressStyle())
    }
}

// MARK: - Timer

struct TimerView: View {
    @ObservedObject private var timer = TimerModel.shared
    var body: some View {
        VStack(spacing: 10) {
            HStack(spacing: 6) {
                Pill(title: "Taymer", icon: "hourglass", on: timer.mode == .countdown) { timer.mode = .countdown }
                Pill(title: "Sekundomer", icon: "stopwatch", on: timer.mode == .stopwatch) { timer.mode = .stopwatch }
                Spacer()
                if timer.mode == .countdown {
                    ForEach([1, 5, 10, 15, 25, 45], id: \.self) { m in
                        Pill(title: "\(m) daq", on: timer.total == Double(m) * 60) { timer.set(minutes: Double(m)) }
                    }
                }
            }
            HStack(spacing: 18) {
                TimelineView(.animation(minimumInterval: timer.mode == .stopwatch ? 0.05 : 0.25, paused: !(timer.mode == .stopwatch ? timer.watchRunning : timer.running))) { _ in
                    if timer.mode == .countdown {
                        HStack(spacing: 16) {
                            ZStack {
                                Circle().stroke(.white.opacity(0.15), lineWidth: 6)
                                Circle().trim(from: 0, to: timer.remaining / max(timer.total, 1))
                                    .stroke(Color.orange, style: StrokeStyle(lineWidth: 6, lineCap: .round)).rotationEffect(.degrees(-90))
                            }.frame(width: 70, height: 70)
                            VStack(alignment: .leading, spacing: 0) {
                                Text(TimerModel.format(timer.remaining)).font(.system(size: 42, weight: .light).monospacedDigit())
                                if timer.finished { Text("Vaqt tugadi!").font(.system(size: 12, weight: .semibold)).foregroundStyle(.orange) }
                            }
                        }
                    } else {
                        let w = timer.watch
                        Text(TimerModel.format(w, up: false) + String(format: ",%02d", Int(w * 100) % 100)).font(.system(size: 42, weight: .light).monospacedDigit())
                    }
                }
                Spacer()
                if timer.mode == .countdown {
                    round("minus", "Bir daqiqa kamaytirish", .white.opacity(0.14)) { timer.set(minutes: timer.total / 60 - 1) }
                    round("plus", "Bir daqiqa qo'shish", .white.opacity(0.14)) { timer.set(minutes: timer.total / 60 + 1) }
                }
                round("arrow.counterclockwise", "Qaytadan", .white.opacity(0.14)) { timer.mode == .countdown ? timer.reset() : timer.resetWatch() }
                let on = timer.mode == .countdown ? timer.running : timer.watchRunning
                round(on ? "pause.fill" : "play.fill", on ? "Pauza" : "Boshlash", .orange) { timer.mode == .countdown ? timer.toggle() : timer.toggleWatch() }
            }.frame(maxHeight: .infinity)
        }
    }
    private func round(_ icon: String, _ label: String, _ c: Color, _ act: @escaping () -> Void) -> some View {
        Button(action: act) { Image(systemName: icon).font(.system(size: 15, weight: .semibold)).frame(width: 42, height: 42).background(Circle().fill(c)) }
            .buttonStyle(PressStyle()).help(label).accessibilityLabel(label)
    }
}

// MARK: - Weather

struct WeatherView: View {
    @ObservedObject private var w = WeatherModel.shared
    var body: some View {
        if let t = w.temp {
            VStack(spacing: 12) {
                HStack(spacing: 12) {
                    Image(systemName: w.symbol).symbolRenderingMode(.multicolor).font(.system(size: 32)).frame(width: 46)
                    Text("\(t)°").font(.system(size: 42, weight: .light))
                    VStack(alignment: .leading, spacing: 2) {
                        Text(w.city.name).font(.system(size: 14, weight: .semibold))
                        Text("\(w.summary) · ↑\(w.high)° ↓\(w.low)°").font(.system(size: 11)).foregroundStyle(.white.opacity(0.65))
                    }
                    Spacer()
                    fact("thermometer.medium", "\(w.feels)°", "Seziladi")
                    fact("humidity", "\(w.humidity)%", "Namlik")
                    fact("wind", "\(w.wind) m/s", "Shamol")
                }.frame(height: 50)
                HStack(spacing: 0) {
                    ForEach(w.hours.prefix(6)) { slot($0) }
                    Rectangle().fill(.white.opacity(0.15)).frame(width: 1, height: 70).padding(.horizontal, 6)
                    ForEach(w.days) { slot($0) }
                }.padding(.vertical, 8).background(RoundedRectangle(cornerRadius: 16).fill(.white.opacity(0.07)))
            }
        } else {
            VStack { Empty(icon: "cloud", title: w.failed ? "Ob-havo yuklanmadi" : "Yuklanmoqda…", hint: w.failed ? "Internetni tekshiring" : w.city.name); if w.failed { Pill(title: "Qayta urinish", action: w.refresh) } }
        }
    }
    private func fact(_ i: String, _ v: String, _ l: String) -> some View {
        VStack(spacing: 2) { Image(systemName: i).font(.system(size: 12)); Text(v).font(.system(size: 12, weight: .semibold)); Text(l).font(.system(size: 9)).foregroundStyle(.white.opacity(0.5)) }.frame(width: 54)
    }
    private func slot(_ s: WeatherModel.Slot) -> some View {
        VStack(spacing: 5) {
            Text(s.label).font(.system(size: 10)).foregroundStyle(.white.opacity(0.6)).lineLimit(1).minimumScaleFactor(0.8)
            Image(systemName: s.symbol).symbolRenderingMode(.multicolor).font(.system(size: 14)).frame(height: 18)
            Text("\(s.high)°").font(.system(size: 11, weight: .semibold))
            if let l = s.low { Text("\(l)°").font(.system(size: 10)).foregroundStyle(.white.opacity(0.5)) } else { Text(" ").font(.system(size: 10)) }
        }.frame(maxWidth: .infinity)
    }
}

// MARK: - Notes

struct NotesView: View {
    @AppStorage("note") private var note = ""
    var body: some View {
        TextEditor(text: $note).font(.system(size: 13)).scrollContentBackground(.hidden).padding(10)
            .background(RoundedRectangle(cornerRadius: 16, style: .continuous).fill(.white.opacity(0.08)))
            .overlay(alignment: .topLeading) {
                if note.isEmpty { Text("Tez eslatma yozing. O'zi saqlanadi.").font(.system(size: 13)).foregroundStyle(.white.opacity(0.4)).padding(.leading, 15).padding(.top, 10).allowsHitTesting(false) }
            }
    }
}

// MARK: - System

struct SystemView: View {
    @ObservedObject private var s = SystemModel.shared
    private let tick = Timer.publish(every: 2, on: .main, in: .common).autoconnect()
    var body: some View {
        VStack(spacing: 12) {
            HStack(spacing: 10) {
                gauge("CPU", "cpu", s.cpu, .cyan)
                gauge("Xotira", "memorychip", s.memory, .green)
                gauge("Disk", "internaldrive", s.disk, .purple)
                if let b = s.battery { gauge("Batareya", s.charging ? "battery.100percent.bolt" : "battery.75percent", Double(b) / 100, b < 20 ? .red : .yellow) }
            }
            HStack(spacing: 10) {
                Button(action: s.toggleMute) {
                    Image(systemName: s.muted || s.volume == 0 ? "speaker.slash.fill" : "speaker.wave.2.fill").font(.system(size: 13)).frame(width: 26, height: 26)
                }.buttonStyle(PressStyle()).accessibilityLabel("Ovozni o'chirish")
                if let v = s.volume {
                    Slider(value: Binding(get: { Double(v) }, set: { s.setVolume(Float($0)) })).controlSize(.small)
                    Text("\(Int((v * 100).rounded()))%").font(.system(size: 11).monospacedDigit()).frame(width: 36, alignment: .trailing)
                } else {
                    Text("Bu qurilma ovozi kompyuterdan boshqarilmaydi").font(.system(size: 11)).foregroundStyle(.white.opacity(0.55)); Spacer()
                }
                Pill(title: "Uxlamasin", icon: "cup.and.saucer.fill", on: s.awake, action: s.toggleAwake).help("Ekran o'chib qolmasin")
            }
            ScrollView(.horizontal, showsIndicators: false) {
                HStack(spacing: 6) { ForEach(s.outputs) { o in Pill(title: o.name, icon: "hifispeaker", on: o.id == s.current) { s.select(o) } } }
            }
        }
        .onAppear { s.refresh() }.onReceive(tick) { _ in s.refresh() }
    }
    private func gauge(_ n: String, _ icon: String, _ v: Double, _ c: Color) -> some View {
        VStack(alignment: .leading, spacing: 6) {
            HStack(spacing: 5) { Image(systemName: icon).foregroundStyle(c); Text(n).foregroundStyle(.white.opacity(0.7)); Spacer(minLength: 0) }.font(.system(size: 11)).lineLimit(1)
            Text("\(Int((v * 100).rounded()))%").font(.system(size: 20, weight: .semibold).monospacedDigit())
            GeometryReader { g in ZStack(alignment: .leading) { Capsule().fill(.white.opacity(0.15)); Capsule().fill(c).frame(width: g.size.width * min(max(v, 0), 1)) } }.frame(height: 4)
        }.padding(10).background(RoundedRectangle(cornerRadius: 14).fill(.white.opacity(0.07)))
    }
}

// MARK: - Settings

struct SettingsView: View {
    @ObservedObject private var s = Settings.shared
    @ObservedObject private var w = WeatherModel.shared
    @ViewState private var city = ""
    var body: some View {
        HStack(alignment: .top, spacing: 24) {
            VStack(spacing: 9) {
                row("Sichqoncha borganda ochilsin", $s.openOnHover)
                row("Yopiq holatda musiqa va taymer", $s.liveActivity)
                row("Barcha ekranlarda ko'rsatish", $s.allScreens)
                row("Trackpad tebranishi", $s.haptics)
                row("Clipboardni yozib borish", $s.recordClipboard)
                row("Clipboard tarixini diskda saqlash", $s.persistClipboard)
                row("Mac yoqilganda ishga tushsin", Binding(get: { s.loginEnabled }, set: { s.setLogin($0) }))
            }.frame(width: 290)
            VStack(alignment: .leading, spacing: 7) {
                Text("Ob-havo shahri: \(w.city.name)").font(.system(size: 12, weight: .semibold))
                TextField("Shahar nomi (masalan, Samarkand)", text: $city).textFieldStyle(.plain).font(.system(size: 12))
                    .padding(.horizontal, 10).frame(height: 24).background(Capsule().fill(.white.opacity(0.1)))
                    .onSubmit { w.search(city) }
                ForEach(Array(w.results.enumerated()), id: \.offset) { _, c in
                    Pill(title: "\(c.name), \(c.region)", icon: "mappin") { w.choose(c); city = "" }
                }
                if let e = s.loginError { Text(e).font(.system(size: 10)).foregroundStyle(.orange).lineLimit(2) }
                Spacer(minLength: 0)
                Text("⌃⌥V  clipboard     ⌃⌥N  panel     Esc  yopish").font(.system(size: 10)).foregroundStyle(.white.opacity(0.5))
                Pill(title: "Ilovadan chiqish", icon: "power") { NSApp.terminate(nil) }
            }.frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .topLeading)
        }
    }
    private func row(_ t: String, _ b: Binding<Bool>) -> some View {
        Toggle(isOn: b) { Text(t).font(.system(size: 12)).frame(maxWidth: .infinity, alignment: .leading) }.toggleStyle(MiniSwitch())
    }
}
