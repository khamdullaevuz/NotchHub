#if DEBUG
import AppKit
/// Test builds only: `NotchHub --selftest <folder>` exercises the features on a private pasteboard,
/// writes results.txt plus a picture of every tab, then quits.
enum SelfTest {
    static let active = CommandLine.arguments.contains("--selftest")
    static let manual = active && CommandLine.arguments.contains("--bench")
    static var events = 0
    private static var log: [String] = []

    static func runIfRequested(_ app: AppDelegate) {
        guard active, let dir = CommandLine.arguments.last.map({ URL(fileURLWithPath: $0) }) else { return }
        Task { @MainActor in
            if CommandLine.arguments.contains("--bench") { await bench(app, dir) } else { await run(app, dir) }
            NSApp.terminate(nil)
        }
    }
    private static func check(_ n: String, _ ok: Bool) { log.append((ok ? "OK    " : "FAIL  ") + n) }
    private static func wait(_ s: Double) async { try? await Task.sleep(nanoseconds: UInt64(s * 1e9)) }

    @MainActor private static func run(_ app: AppDelegate, _ dir: URL) async {
        let c = app.controllers[0], clip = ClipboardStore.shared, shelf = ShelfStore.shared, timer = TimerModel.shared, media = MediaModel.shared
        let old = UserDefaults.standard.array(forKey: "shelf")
        clip.items.forEach { if $0.pinned { clip.togglePin($0) } }; clip.clear(); shelf.clear()
        func shoot(_ name: String) {
            guard let v = c.panel.contentView, let r = v.bitmapImageRepForCachingDisplay(in: v.bounds) else { return }
            v.cacheDisplay(in: v.bounds, to: r)
            try? r.representation(using: .png, properties: [:])?.write(to: dir.appendingPathComponent(name + ".png"))
        }
        func put(_ f: () -> Void) async { board.clearContents(); f(); await wait(0.9) }

        pointer = { NSPoint(x: c.screen.frame.midX, y: c.screen.frame.minY + 50) }

        // Clipboard
        let a = dir.appendingPathComponent("Hisobot.txt"), b = dir.appendingPathComponent("Shartnoma.pdf")
        try? "salom".write(to: a, atomically: true, encoding: .utf8); try? "pdf".write(to: b, atomically: true, encoding: .utf8)
        await put { board.setString("Birinchi matn", forType: .string) }
        check("matn yozildi", clip.items.first?.text == "Birinchi matn")
        await put { board.setString("https://example.com/sahifa", forType: .string) }
        check("havola tanildi", clip.items.first?.isLink == true)
        await put { board.writeObjects([a as NSURL, b as NSURL]) }
        check("ikki fayl yozildi", clip.items.first?.kind == .files && clip.items.first?.paths.count == 2)
        let png = NSBitmapImageRep(data: NSImage(size: NSSize(width: 80, height: 60), flipped: false) { NSColor.systemTeal.setFill(); $0.fill(); return true }.tiffRepresentation!)!.representation(using: .png, properties: [:])!
        await put { board.setData(png, forType: .png) }
        check("rasm yozildi", clip.items.first?.kind == .image && clip.items.first?.imageURL.map { FileManager.default.fileExists(atPath: $0.path) } == true)
        await put { board.setString("parol123", forType: .string); board.setData(Data(), forType: .init("org.nspasteboard.ConcealedType")) }
        check("parol yozilmadi", !clip.items.contains { $0.text == "parol123" })
        await put { board.setString("Birinchi matn", forType: .string) }
        check("takror qo'shilmadi, tepaga chiqdi", clip.items.count == 4 && clip.items.first?.text == "Birinchi matn")
        if let f = clip.items.first(where: { $0.kind == .files }) {
            clip.copy(f)
            check("fayllar qayta nusxalandi", (board.readObjects(forClasses: [NSURL.self]) as? [URL])?.count == 2)
            clip.togglePin(f); clip.clear()
            check("tozalash qadalganni saqladi", clip.items.count == 1)
        }
        await put { board.setString("Birinchi matn", forType: .string) }
        await put { board.setString("https://example.com/sahifa", forType: .string) }
        await put { board.setData(png, forType: .png) }
        clip.flush()
        let saved = try? JSONDecoder().decode([ClipItem].self, from: Data(contentsOf: Settings.folder.appendingPathComponent("clipboard.json")))
        check("tarix diskka saqlandi", saved?.count == clip.items.count)

        // Shelf
        _ = shelf.accept([NSItemProvider(contentsOf: a)!, NSItemProvider(contentsOf: b)!])
        await wait(0.4)
        check("tashlangan fayllar qabul qilindi", shelf.items.count == 2)
        shelf.start(); check("fayllar qayta ochilganda tiklandi", shelf.items.count == 2)
        if let i = shelf.items.first { shelf.remove(i); check("asl fayl o'chmadi", FileManager.default.fileExists(atPath: i.url.path)); shelf.add([i.url]) }

        // Opening and closing
        let top = NSPoint(x: c.screen.frame.midX, y: c.screen.frame.maxY), away = NSPoint(x: c.screen.frame.midX, y: c.screen.frame.minY + 50)
        shoot("closed"); pointer = { top }
        await wait(0.4); check("sichqoncha bilan ochildi", c.state.open)
        await wait(0.6)
        let n = c.state.notch.width, edge = c.screen.frame.maxY - 12
        func hits(_ x: CGFloat, _ y: CGFloat) -> Bool { NSWindow.windowNumber(at: NSPoint(x: top.x + x, y: y), belowWindowWithWindowNumber: 0) == c.panel.windowNumber }
        check("ochiq panel menyu qatoridagi bosishlarni to'smaydi", !hits(-n / 2 - 40, edge) && !hits(n / 2 + 40, edge) && !hits(280, edge))
        check("panelning o'zi bosiladi", hits(-200, c.screen.frame.maxY - c.state.neck - 60))
        pointer = { NSPoint(x: top.x + n / 2 + 60, y: edge) }; await wait(0.7)
        check("menyuga o'tilganda panel yopildi", !c.state.open)
        c.open(.home); pointer = { away }; await wait(1.2)
        check("ketganda yopildi", !c.state.open)
        check("yopilganda oyna kichraydi", c.panel.frame.width <= n + 1 && c.panel.frame.height < 45)
        c.fileDragged(NSPoint(x: top.x + 60, y: top.y - 50)); check("fayl yaqinlashganda bo'lim ochildi", c.state.open && c.state.tab == .files)
        c.mouseDown(away); check("tashqariga bosilganda yopildi", !c.state.open)
        c.toggle(.clipboard); await wait(0.6); check("tezkor tugma ochdi", c.state.open && c.state.tab == .clipboard)
        check("qidiruv maydoni fokusda", c.panel.firstResponder is NSTextView)
        c.toggle(.clipboard); check("tezkor tugma yopdi", !c.state.open)

        // Opening frame by frame
        await wait(0.6); c.open(.home, sticky: true)
        for i in 0..<6 { await wait(0.035); shoot("f\(i)") }
        c.close()
        for i in 0..<4 { await wait(0.035); shoot("g\(i)") }
        await wait(0.5)

        // Timer
        timer.set(seconds: 1); timer.toggle(); await wait(0.2)
        check("taymer yopiq holatda ko'rindi", c.state.wings)
        await wait(1.2); check("taymer tugaganda panel ochildi", timer.finished && c.state.open && c.state.tab == .timer)
        timer.set(minutes: 25)

        // Media
        check("musiqa o'qildi", media.title == "Test qo'shiq" && media.artwork != nil)
        media.toggle(); await wait(0.8); check("pauza ishladi", !media.playing)
        media.toggle(); media.next(); await wait(0.5)
        check("ob-havo keldi", WeatherModel.shared.temp != nil)

        for t in Tab.allCases { c.open(t, sticky: true); await wait(0.65); shoot(t.rawValue) }
        log.append("sichqoncha hodisalari: \(events)")
        if #available(macOS 15.4, *) { log.append("clipboard ruxsati: \(NSPasteboard.general.accessBehavior.rawValue)") }
        try? log.joined(separator: "\n").write(to: dir.appendingPathComponent("results.txt"), atomically: true, encoding: .utf8)
        UserDefaults.standard.set(old, forKey: "shelf")
    }

    // MARK: Smoothness: longest main-thread stall and CPU per scenario

    private static func cpu() -> Double {
        var r = rusage(); getrusage(RUSAGE_SELF, &r)
        return Double(r.ru_utime.tv_sec + r.ru_stime.tv_sec) + Double(r.ru_utime.tv_usec + r.ru_stime.tv_usec) / 1e6
    }
    @MainActor private static func measure(_ name: String, _ body: () async -> Void) async {
        var last = CACurrentMediaTime(), worst = 0.0, late = 0
        let t = Timer(timeInterval: 0.004, repeats: true) { _ in
            let n = CACurrentMediaTime(); worst = max(worst, n - last); if n - last > 0.025 { late += 1 }; last = n
        }
        RunLoop.main.add(t, forMode: .common)
        let c0 = cpu(), t0 = CACurrentMediaTime()
        await body()
        t.invalidate()
        log.append(String(format: "%@: eng uzun qotish %.0f ms, 25 ms dan uzun %d marta, CPU %.0f%%", name, worst * 1000, late, (cpu() - c0) / (CACurrentMediaTime() - t0) * 100))
    }
    @MainActor private static func bench(_ app: AppDelegate, _ dir: URL) async {
        let c = app.controllers[0], top = NSPoint(x: c.screen.frame.midX, y: c.screen.frame.maxY)
        pointer = { top }
        // Screenshots-sized pictures, as in real clipboard history.
        for n in 0..<8 {
            let rep = NSBitmapImageRep(bitmapDataPlanes: nil, pixelsWide: 2700, pixelsHigh: 1750, bitsPerSample: 8, samplesPerPixel: 4, hasAlpha: true, isPlanar: false, colorSpaceName: .deviceRGB, bytesPerRow: 0, bitsPerPixel: 0)!
            let d = rep.bitmapData!, count = rep.bytesPerRow * 1750
            for i in stride(from: 0, to: count, by: 1) { d[i] = UInt8(truncatingIfNeeded: (i / 97) &* (n + 3) ^ (i >> 9)) }
            board.clearContents(); board.setData(rep.representation(using: .png, properties: [:])!, forType: .png)
            await wait(0.75)
        }
        await wait(1)
        let c0 = cpu(); await wait(8)
        log.append(String(format: "yopiq turish, faqat ilova: CPU %.2f%%", (cpu() - c0) / 8 * 100))
        await measure("yopiq turish") { await wait(3) }
        await measure("clipboard birinchi ochilish") { c.open(.clipboard, sticky: true); await wait(1) }
        await measure("tizim bo'limi") { c.open(.system, sticky: true); await wait(4) }
        for t in Tab.allCases { await measure("  \(t.rawValue)") { c.open(t, sticky: true); await wait(0.5) } }
        await measure("bo'limlarni almashtirish") { for t in Tab.allCases + Tab.allCases { c.open(t, sticky: true); await wait(0.25) } }
        await measure("ochish va yopish x6") { for _ in 0..<6 { c.open(.home, sticky: true); await wait(0.45); c.close(); await wait(0.45) } }
        await measure("ochiq turish") { c.open(.home, sticky: true); await wait(3) }
        try? log.joined(separator: "\n").write(to: dir.appendingPathComponent("results.txt"), atomically: true, encoding: .utf8)
    }
}
#endif
