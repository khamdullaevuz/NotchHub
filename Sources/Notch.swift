import AppKit
import SwiftUI
import Combine

enum Tab: String, CaseIterable {
    case home, files, clipboard, calendar, timer, weather, notes, system, mirror, settings
    static let left: [Tab] = [.home, .files, .clipboard, .calendar, .timer, .weather, .notes]
    static let right: [Tab] = [.system, .mirror, .settings]

    var icon: String {
        switch self {
        case .home: return "house"
        case .files: return "tray"
        case .clipboard: return "clipboard"
        case .calendar: return "calendar"
        case .timer: return "timer"
        case .weather: return "cloud.sun"
        case .notes: return "square.and.pencil"
        case .system: return "slider.horizontal.3"
        case .mirror: return "web.camera"
        case .settings: return "gearshape"
        }
    }
    var name: String {
        switch self {
        case .home: return "Bosh sahifa"
        case .files: return "Fayllar"
        case .clipboard: return "Clipboard"
        case .calendar: return "Kalendar"
        case .timer: return "Taymer"
        case .weather: return "Ob-havo"
        case .notes: return "Eslatma"
        case .system: return "Tizim"
        case .mirror: return "Ko'zgu"
        case .settings: return "Sozlamalar"
        }
    }
    var height: CGFloat {
        switch self {
        case .home: return 150
        case .files: return 170
        case .clipboard: return 270
        case .calendar: return 206
        case .timer: return 150
        case .weather: return 172
        case .notes: return 190
        case .system: return 178
        case .mirror: return 250
        case .settings: return 236
        }
    }
}

/// Where the mouse is. The self-test replaces this.
var pointer: () -> NSPoint = { NSEvent.mouseLocation }

final class NotchState: ObservableObject {
    @Published var open = false
    @Published var tab: Tab = .home
    @Published var wings = false
    var viaKeyboard = false
    let notch: CGSize
    /// Height of the menu bar. The open panel hangs below it, joined to the notch by a neck.
    let neck: CGFloat
    init(notch: CGSize, menuBar: CGFloat = 0) { self.notch = notch; neck = max(notch.height, menuBar) }

    static let width: CGFloat = 640
    /// Progress line under the closed notch while music or a timer runs.
    static let strip: CGFloat = 5
    let header: CGFloat = 38

    struct Layout: Equatable { var open: Bool; var tab: Tab; var wings: Bool }
    var layout: Layout {
        get { Layout(open: open, tab: tab, wings: wings) }
        set {
            if open != newValue.open { open = newValue.open }
            if tab != newValue.tab { tab = newValue.tab }
            if wings != newValue.wings { wings = newValue.wings }
        }
    }
    /// Never wider than the notch at menu bar height: other apps' menus and icons live there,
    /// and macOS does not tell us where they are.
    func body(_ l: Layout) -> CGSize {
        l.open ? CGSize(width: Self.width, height: neck + header + l.tab.height)
               : CGSize(width: notch.width, height: notch.height + (l.wings ? Self.strip : 0))
    }
    var body: CGSize { body(layout) }
}

final class NotchPanel: NSPanel {
    var onCancel: (() -> Void)?
    override var canBecomeKey: Bool { true }
    override func cancelOperation(_ sender: Any?) { onCancel?() }
    // Keep AppKit from pushing the panel below the menu bar.
    override func constrainFrameRect(_ r: NSRect, to screen: NSScreen?) -> NSRect { r }
}

final class FirstMouseHost<V: View>: NSHostingView<V> {
    override func acceptsFirstMouse(for event: NSEvent?) -> Bool { true }
}

final class NotchController {
    let screen: NSScreen
    let state: NotchState
    private(set) var panel: NotchPanel!
    private var bag = Set<AnyCancellable>()
    private var pendingOpen: DispatchWorkItem?
    private var pendingClose: DispatchWorkItem?
    private var pendingShrink: DispatchWorkItem?
    private var watcher: Timer?
    private var sticky = false
    static let spring = Animation.spring(response: 0.32, dampingFraction: 0.95)

    init(screen: NSScreen) {
        self.screen = screen
        if let l = screen.auxiliaryTopLeftArea, let r = screen.auxiliaryTopRightArea, screen.safeAreaInsets.top > 0 {
            state = NotchState(notch: CGSize(width: screen.frame.width - l.width - r.width, height: screen.safeAreaInsets.top),
                               menuBar: screen.frame.maxY - screen.visibleFrame.maxY)
        } else {
            let bar = screen.frame.maxY - screen.visibleFrame.maxY
            state = NotchState(notch: CGSize(width: 170, height: bar > 20 ? bar : 25))
        }
        panel = NotchPanel(contentRect: .zero, styleMask: [.borderless, .nonactivatingPanel], backing: .buffered, defer: false)
        panel.level = NSWindow.Level(rawValue: NSWindow.Level.mainMenu.rawValue + 3)
        panel.collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary, .stationary, .ignoresCycle]
        panel.backgroundColor = .clear
        panel.isOpaque = false
        panel.hasShadow = false
        panel.hidesOnDeactivate = false
        panel.isReleasedWhenClosed = false
        panel.appearance = NSAppearance(named: .darkAqua)
        panel.onCancel = { [weak self] in self?.close() }
        let host = FirstMouseHost(rootView: NotchView(state: state, controller: WeakController(self)))
        host.sizingOptions = []
        panel.contentView = host

        let m = MediaModel.shared, t = TimerModel.shared, s = Settings.shared
        Publishers.CombineLatest4(m.$playing, m.$title, t.$started, s.$liveActivity)
            .map { playing, title, started, live in live && ((playing && !title.isEmpty) || started) }
            .removeDuplicates()
            .receive(on: DispatchQueue.main)
            .sink { [weak self] on in self?.change { $0.wings = on } }
            .store(in: &bag)
        panel.setFrame(frame(for: state.layout), display: false)
        panel.orderFrontRegardless()
    }

    func tearDown() { watcher?.invalidate(); bag.removeAll(); panel.orderOut(nil) }

    // MARK: Geometry

    private func frame(for l: NotchState.Layout) -> NSRect {
        let size = state.body(l)
        let w = size.width, h = size.height
        return NSRect(x: (screen.frame.midX - w / 2).rounded(), y: screen.frame.maxY - h, width: w, height: h)
    }
    /// Whether a screen point is on the visible black shape, neck included, give or take `margin`.
    private func covers(_ p: NSPoint, margin: CGFloat = 0) -> Bool {
        let s = state.body, top = screen.frame.maxY, mid = screen.frame.midX
        func box(_ w: CGFloat, _ from: CGFloat, _ to: CGFloat) -> Bool {
            NSRect(x: mid - w / 2, y: top - to, width: w, height: to - from).insetBy(dx: -margin, dy: -margin).contains(p)
        }
        // One extra point on top: the pointer can sit exactly on the screen edge.
        guard state.open else { return box(s.width, -1, s.height) }
        return box(state.notch.width, -1, state.neck) || box(s.width, state.neck, s.height)
    }

    /// Grow the window at once so the animation has room; shrink it only after the animation ends.
    private func change(_ edit: (inout NotchState.Layout) -> Void) {
        var next = state.layout
        edit(&next)
        guard next != state.layout else { return }
        pendingShrink?.cancel()
        let target = frame(for: next), union = panel.frame.union(target)
        if union != panel.frame {
            panel.setFrame(union, display: false)
            // Settle the new window size now, or SwiftUI animates it too and the panel opens sideways.
            panel.contentView?.layoutSubtreeIfNeeded()
        }
        withAnimation(Self.spring) { state.layout = next }
        guard union != target else { return }
        let w = DispatchWorkItem { [weak self] in self?.panel.setFrame(target, display: false) }
        pendingShrink = w
        DispatchQueue.main.asyncAfter(deadline: .now() + 0.4, execute: w)
    }

    // MARK: Open / close

    func select(_ tab: Tab) { change { $0.tab = tab } }

    func open(_ tab: Tab? = nil, keyboard: Bool = false, sticky: Bool = false) {
        pendingOpen?.cancel(); pendingOpen = nil
        pendingClose?.cancel(); pendingClose = nil
        self.sticky = keyboard || sticky
        state.viaKeyboard = keyboard
        if !state.open && !keyboard && Settings.shared.haptics {
            NSHapticFeedbackManager.defaultPerformer.perform(.alignment, performanceTime: .now)
        }
        change { $0.open = true; if let tab { $0.tab = tab } }
        if keyboard { panel.makeKeyAndOrderFront(nil) }
        watcher?.invalidate()
        let t = Timer(timeInterval: 0.12, repeats: true) { [weak self] _ in self?.checkLeave() }
        RunLoop.main.add(t, forMode: .common)
        watcher = t
    }

    func close() {
        guard state.open else { return }
        watcher?.invalidate(); watcher = nil
        pendingClose?.cancel(); pendingClose = nil
        sticky = false
        change { $0.open = false }
        if panel.isKeyWindow {
            // Hand keyboard focus back to the app the user was in.
            panel.makeFirstResponder(nil)
            panel.orderOut(nil)
            panel.orderFrontRegardless()
        }
    }

    func toggle(_ tab: Tab) {
        if state.open && state.tab == tab { close() } else { open(tab, keyboard: true) }
    }

    private func checkLeave() {
        let inside = covers(pointer(), margin: 8)
        if inside { sticky = false }
        let editing = panel.isKeyWindow && panel.firstResponder is NSTextView
        if inside || sticky || editing || NSEvent.pressedMouseButtons != 0 {
            pendingClose?.cancel(); pendingClose = nil
        } else if pendingClose == nil {
            let w = DispatchWorkItem { [weak self] in self?.close() }
            pendingClose = w
            DispatchQueue.main.asyncAfter(deadline: .now() + 0.3, execute: w)
        }
    }

    /// Called about ten times a second while closed.
    func pointerAt(_ p: NSPoint) {
        guard !state.open else { return }
        if covers(p), Settings.shared.openOnHover {
            guard pendingOpen == nil else { return }
            let w = DispatchWorkItem { [weak self] in
                guard let self else { return }
                self.pendingOpen = nil
                if self.covers(pointer()) { self.open() }
            }
            pendingOpen = w
            DispatchQueue.main.asyncAfter(deadline: .now() + 0.07, execute: w)
        } else { pendingOpen?.cancel(); pendingOpen = nil }
    }

    /// A file is being dragged somewhere on screen: open the shelf when it gets close.
    func fileDragged(_ p: NSPoint) {
        if !state.open, covers(p, margin: 40) { open(.files) }
    }

    func mouseDown(_ p: NSPoint) {
        if state.open { if !covers(p) { close() } } else if covers(p) { open() }
    }
}

/// Lets views call the controller without keeping it alive.
struct WeakController {
    private weak var c: NotchController?
    init(_ c: NotchController?) { self.c = c }
    func select(_ t: Tab) { c?.select(t) }
    func open(_ t: Tab) { c?.open(t) }
    func close() { c?.close() }
}

/// Draws every tab once, off screen and one at a time, soon after launch. Icons and fonts are then
/// already prepared and the first real opening is as quick as the next ones.
enum Warmup {
    static func start(after delay: TimeInterval, notch: CGSize) { step(Tab.allCases[...], delay, notch) }
    private static func step(_ tabs: ArraySlice<Tab>, _ delay: TimeInterval, _ notch: CGSize) {
        guard let tab = tabs.first else { return }
        DispatchQueue.main.asyncAfter(deadline: .now() + delay) {
            let st = NotchState(notch: notch)
            st.layout = .init(open: true, tab: tab, wings: false)
            let host = NSHostingView(rootView: NotchView(state: st, controller: WeakController(nil)))
            host.appearance = NSAppearance(named: .darkAqua)
            host.frame = NSRect(origin: .zero, size: CGSize(width: st.body.width + 20, height: st.body.height))
            host.layoutSubtreeIfNeeded()
            if let rep = host.bitmapImageRepForCachingDisplay(in: host.bounds) { host.cacheDisplay(in: host.bounds, to: rep) }
            step(tabs.dropFirst(), 0.25, notch)
        }
    }
}
