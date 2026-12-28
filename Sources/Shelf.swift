import AppKit
import UniformTypeIdentifiers

struct ShelfItem: Identifiable, Equatable {
    let id = UUID()
    let url: URL
}

/// Holds references to files. Removing an item never touches the original file.
final class ShelfStore: ObservableObject {
    static let shared = ShelfStore()
    private static let dropFolder: URL = {
        let u = Settings.folder.appendingPathComponent("dropped", isDirectory: true)
        try? FileManager.default.createDirectory(at: u, withIntermediateDirectories: true)
        return u
    }()

    @Published private(set) var items: [ShelfItem] = []
    @Published var targeted = false

    func start() {
        let marks = UserDefaults.standard.array(forKey: "shelf") as? [Data] ?? []
        items = marks.compactMap {
            var stale = false
            guard let u = try? URL(resolvingBookmarkData: $0, bookmarkDataIsStale: &stale),
                  FileManager.default.fileExists(atPath: u.path) else { return nil }
            return ShelfItem(url: u)
        }
    }

    func add(_ urls: [URL]) {
        for u in urls.map(\.standardizedFileURL) where !items.contains(where: { $0.url == u }) {
            items.append(ShelfItem(url: u))
        }
        save()
    }

    func remove(_ item: ShelfItem) { items.removeAll { $0.id == item.id }; discardOwned([item]); save() }
    func clear() { discardOwned(items); items = []; save() }

    /// Pictures dropped from a browser exist only in our own folder, so clean those up.
    private func discardOwned(_ list: [ShelfItem]) {
        for i in list where i.url.deletingLastPathComponent().standardizedFileURL == Self.dropFolder.standardizedFileURL {
            try? FileManager.default.removeItem(at: i.url)
        }
    }

    private func save() { UserDefaults.standard.set(items.compactMap { try? $0.url.bookmarkData() }, forKey: "shelf") }

    func copyAll() {
        guard !items.isEmpty else { return }
        board.clearContents()
        board.writeObjects(items.map { $0.url as NSURL })
    }

    func airDrop() {
        let urls = items.map(\.url)
        guard let s = NSSharingService(named: .sendViaAirDrop), s.canPerform(withItems: urls) else { NSSound.beep(); return }
        NSApp.activate(ignoringOtherApps: true)
        s.perform(withItems: urls)
    }

    func pick() {
        let p = NSOpenPanel()
        p.allowsMultipleSelection = true
        p.canChooseDirectories = true
        p.prompt = "Qo'shish"
        NSApp.activate(ignoringOtherApps: true)
        p.begin { if $0 == .OK { self.add(p.urls) } }
    }

    func accept(_ providers: [NSItemProvider]) -> Bool {
        guard !DragSourceView.dragging else { return false }
        for p in providers {
            if p.hasItemConformingToTypeIdentifier(UTType.fileURL.identifier) {
                p.loadDataRepresentation(forTypeIdentifier: UTType.fileURL.identifier) { d, _ in
                    guard let d, let u = URL(dataRepresentation: d, relativeTo: nil), u.isFileURL else { return }
                    DispatchQueue.main.async { self.add([u]) }
                }
            } else if let t = p.registeredTypeIdentifiers.first(where: { UTType($0)?.conforms(to: .image) == true }) {
                p.loadDataRepresentation(forTypeIdentifier: t) { d, _ in
                    guard let d else { return }
                    let f = DateFormatter(); f.dateFormat = "yyyy-MM-dd HH.mm.ss.SSS"
                    let ext = UTType(t)?.preferredFilenameExtension ?? "png"
                    let u = Self.dropFolder.appendingPathComponent("Rasm \(f.string(from: Date())).\(ext)")
                    guard (try? d.write(to: u)) != nil else { return }
                    DispatchQueue.main.async { self.add([u]) }
                }
            } else {
                _ = p.loadObject(ofClass: NSString.self) { s, _ in
                    guard let s = s as? String, !s.isEmpty else { return }
                    DispatchQueue.main.async { ClipboardStore.shared.addText(s) }
                }
            }
        }
        return true
    }
}
