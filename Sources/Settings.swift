import AppKit
import ServiceManagement

final class Settings: ObservableObject {
    static let shared = Settings()
    private let d = UserDefaults.standard

    @Published var allScreens: Bool { didSet { d.set(allScreens, forKey: "allScreens") } }
    @Published var openOnHover: Bool { didSet { d.set(openOnHover, forKey: "openOnHover") } }
    @Published var liveActivity: Bool { didSet { d.set(liveActivity, forKey: "liveActivity") } }
    @Published var haptics: Bool { didSet { d.set(haptics, forKey: "haptics") } }
    @Published var recordClipboard: Bool { didSet { d.set(recordClipboard, forKey: "recordClipboard") } }
    @Published var persistClipboard: Bool {
        didSet { d.set(persistClipboard, forKey: "persistClipboard"); ClipboardStore.shared.save() }
    }
    @Published private(set) var loginEnabled = SMAppService.mainApp.status == .enabled
    @Published var loginError: String?

    private init() {
        d.register(defaults: ["openOnHover": true, "liveActivity": true, "haptics": true,
                              "recordClipboard": true, "persistClipboard": true])
        allScreens = d.bool(forKey: "allScreens")
        openOnHover = d.bool(forKey: "openOnHover")
        liveActivity = d.bool(forKey: "liveActivity")
        haptics = d.bool(forKey: "haptics")
        recordClipboard = d.bool(forKey: "recordClipboard")
        persistClipboard = d.bool(forKey: "persistClipboard")
    }

    func setLogin(_ on: Bool) {
        do {
            if on { try SMAppService.mainApp.register() } else { try SMAppService.mainApp.unregister() }
            loginError = nil
        } catch { loginError = error.localizedDescription }
        loginEnabled = SMAppService.mainApp.status == .enabled
    }

    /// ~/Library/Application Support/NotchHub, readable only by the user.
    static let folder: URL = {
        var name = "NotchHub"
        #if DEBUG
        if SelfTest.active { name = "NotchHub-selftest" }
        #endif
        let u = FileManager.default.urls(for: .applicationSupportDirectory, in: .userDomainMask)[0]
            .appendingPathComponent(name, isDirectory: true)
        try? FileManager.default.createDirectory(at: u, withIntermediateDirectories: true,
                                                 attributes: [.posixPermissions: 0o700])
        return u
    }()
}
