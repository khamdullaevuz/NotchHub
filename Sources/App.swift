import AppKit
import Carbon.HIToolbox
import Combine

final class AppDelegate: NSObject, NSApplicationDelegate {
    private(set) var controllers: [NotchController] = []
    private var bag = Set<AnyCancellable>()
    private var monitors: [Any] = []
    private var dragCount = NSPasteboard(name: .drag).changeCount
    private var rebuild: DispatchWorkItem?

    func applicationDidFinishLaunching(_ n: Notification) {
        installEditMenu()
        ClipboardStore.shared.start()
        ShelfStore.shared.start()
        WeatherModel.shared.start()
        MediaModel.shared.start()
        SystemModel.shared.refresh()   // first CPU sample, so the gauge has something to compare with
        TimerModel.shared.onFinish = { [weak self] in self?.controllers.first?.open(.timer, sticky: true) }
        makeControllers()
        if let c = controllers.first { Warmup.start(after: 2, notch: c.state.notch) }

        NotificationCenter.default.addObserver(forName: NSApplication.didChangeScreenParametersNotification, object: nil, queue: .main) { [weak self] _ in
            self?.rebuild?.cancel()
            let w = DispatchWorkItem { self?.makeControllers() }
            self?.rebuild = w
            DispatchQueue.main.asyncAfter(deadline: .now() + 0.6, execute: w)
        }
        Settings.shared.$allScreens.dropFirst().receive(on: DispatchQueue.main)
            .sink { [weak self] _ in self?.makeControllers() }.store(in: &bag)

        let mask: NSEvent.EventTypeMask = [.leftMouseDown, .leftMouseDragged]
        if let m = NSEvent.addGlobalMonitorForEvents(matching: mask, handler: { [weak self] in self?.handle($0) }) { monitors.append(m) }
        if let m = NSEvent.addLocalMonitorForEvents(matching: mask, handler: { [weak self] e in self?.handle(e); return e }) { monitors.append(m) }
        // Looking at the pointer now and then is far cheaper than receiving every move:
        // a fast mouse sends up to 1000 events a second, and each one would wake this app.
        let look = Timer(timeInterval: 0.1, repeats: true) { [weak self] _ in
            #if DEBUG
            if SelfTest.manual { return }
            #endif
            let p = pointer()
            self?.controllers.forEach { $0.pointerAt(p) }
        }
        look.tolerance = 0.03
        RunLoop.main.add(look, forMode: .common)
        registerHotKeys()
        #if DEBUG
        SelfTest.runIfRequested(self)
        #endif
    }

    func applicationWillTerminate(_ n: Notification) { MediaModel.shared.stop(); ClipboardStore.shared.flush() }

    private func makeControllers() {
        controllers.forEach { $0.tearDown() }
        let all = NSScreen.screens
        var chosen = all
        if !Settings.shared.allScreens {
            let notched = all.filter { $0.safeAreaInsets.top > 0 }
            chosen = notched.isEmpty ? Array(all.prefix(1)) : notched   // lid closed: use the main display
        }
        controllers = chosen.map(NotchController.init)
    }

    private func handle(_ e: NSEvent) {
        #if DEBUG
        SelfTest.events += 1
        if SelfTest.active { return }
        #endif
        let p = NSEvent.mouseLocation
        switch e.type {
        case .leftMouseDown:
            dragCount = NSPasteboard(name: .drag).changeCount
            controllers.forEach { $0.mouseDown(p) }
        case .leftMouseDragged:
            // The drag pasteboard changes only when a real drag starts, not when a window is moved.
            if !DragSourceView.dragging, NSPasteboard(name: .drag).changeCount != dragCount {
                controllers.forEach { $0.fileDragged(p) }
            }
        default: break
        }
    }

    // MARK: Hot keys (no Accessibility permission needed)

    private func registerHotKeys() {
        var spec = EventTypeSpec(eventClass: OSType(kEventClassKeyboard), eventKind: UInt32(kEventHotKeyPressed))
        InstallEventHandler(GetApplicationEventTarget(), { _, event, ctx in
            var id = EventHotKeyID()
            GetEventParameter(event, EventParamName(kEventParamDirectObject), EventParamType(typeEventHotKeyID), nil,
                              MemoryLayout<EventHotKeyID>.size, nil, &id)
            let me = Unmanaged<AppDelegate>.fromOpaque(ctx!).takeUnretainedValue()
            me.hotKey(id.id == 1 ? .clipboard : .home)
            return noErr
        }, 1, &spec, Unmanaged.passUnretained(self).toOpaque(), nil)
        for (n, key) in [(1, kVK_ANSI_V), (2, kVK_ANSI_N)] {
            var ref: EventHotKeyRef?
            RegisterEventHotKey(UInt32(key), UInt32(controlKey | optionKey), EventHotKeyID(signature: 0x4E544348, id: UInt32(n)),
                                GetApplicationEventTarget(), 0, &ref)
        }
    }

    private func hotKey(_ tab: Tab) {
        let p = NSEvent.mouseLocation
        (controllers.first { $0.screen.frame.contains(p) } ?? controllers.first)?.toggle(tab)
    }

    /// Without a main menu, ⌘C/⌘V/⌘A would not work inside our text fields.
    private func installEditMenu() {
        let main = NSMenu(), item = NSMenuItem(), edit = NSMenu(title: "Edit")
        edit.addItem(withTitle: "Undo", action: Selector(("undo:")), keyEquivalent: "z")
        edit.addItem(withTitle: "Cut", action: #selector(NSText.cut(_:)), keyEquivalent: "x")
        edit.addItem(withTitle: "Copy", action: #selector(NSText.copy(_:)), keyEquivalent: "c")
        edit.addItem(withTitle: "Paste", action: #selector(NSText.paste(_:)), keyEquivalent: "v")
        edit.addItem(withTitle: "Select All", action: #selector(NSText.selectAll(_:)), keyEquivalent: "a")
        item.submenu = edit
        main.addItem(item)
        NSApp.mainMenu = main
    }
}

@main
enum Main {
    static let delegate = AppDelegate()
    static func main() {
        let app = NSApplication.shared
        app.setActivationPolicy(.accessory)
        app.delegate = delegate
        app.run()
    }
}
