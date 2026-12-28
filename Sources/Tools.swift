import AppKit
import CoreAudio
import AudioToolbox
import EventKit
import IOKit.ps
import IOKit.pwr_mgt

// MARK: - Timer & stopwatch

final class TimerModel: ObservableObject {
    static let shared = TimerModel()
    enum Mode { case countdown, stopwatch }

    @Published var mode: Mode = .countdown
    @Published private(set) var total: TimeInterval = 25 * 60
    @Published private(set) var running = false
    @Published private(set) var started = false
    @Published private(set) var finished = false
    @Published private(set) var watchRunning = false
    private var left: TimeInterval = 25 * 60
    private var end = Date()
    private var watchBase: TimeInterval = 0
    private var watchStart = Date()
    private var fire: Timer?
    var onFinish: (() -> Void)?

    var remaining: TimeInterval { running ? max(0, end.timeIntervalSinceNow) : left }
    var watch: TimeInterval { watchBase + (watchRunning ? Date().timeIntervalSince(watchStart) : 0) }

    func set(minutes: Double) { set(seconds: min(max(minutes, 1), 600) * 60) }
    func set(seconds: TimeInterval) { reset(); total = seconds; left = total }
    func toggle() { running ? pause() : resume() }

    private func resume() {
        if left <= 0 { left = total }
        finished = false; started = true
        end = Date().addingTimeInterval(left)
        running = true
        let t = Timer(fire: end, interval: 0, repeats: false) { [weak self] _ in self?.finish() }
        RunLoop.main.add(t, forMode: .common)
        fire = t
    }
    private func pause() { left = remaining; running = false; fire?.invalidate() }
    func reset() { fire?.invalidate(); running = false; started = false; finished = false; left = total }

    private func finish() {
        running = false; started = false; finished = true; left = total
        for i in 0..<3 {
            DispatchQueue.main.asyncAfter(deadline: .now() + Double(i) * 0.9) { NSSound(named: "Glass")?.play() }
        }
        onFinish?()
    }

    func toggleWatch() {
        if watchRunning { watchBase = watch; watchRunning = false } else { watchStart = Date(); watchRunning = true }
    }
    func resetWatch() { watchRunning = false; watchBase = 0; objectWillChange.send() }

    static func format(_ t: TimeInterval, up: Bool = true) -> String {
        let s = Int(up ? t.rounded(.up) : t)
        return s >= 3600 ? String(format: "%d:%02d:%02d", s / 3600, s / 60 % 60, s % 60) : String(format: "%d:%02d", s / 60, s % 60)
    }
}

// MARK: - Weather (Open-Meteo, no key needed)

final class WeatherModel: ObservableObject {
    static let shared = WeatherModel()
    struct City: Codable, Equatable { var name: String; var region: String; var lat: Double; var lon: Double }
    struct Slot: Identifiable { let id: Int; let label: String; let symbol: String; let high: Int; let low: Int? }

    @Published private(set) var city = City(name: "Toshkent", region: "O'zbekiston", lat: 41.2995, lon: 69.2401)
    @Published private(set) var temp: Int?
    @Published private(set) var feels = 0
    @Published private(set) var humidity = 0
    @Published private(set) var wind = 0
    @Published private(set) var symbol = "cloud"
    @Published private(set) var summary = ""
    @Published private(set) var high = 0
    @Published private(set) var low = 0
    @Published private(set) var hours: [Slot] = []
    @Published private(set) var days: [Slot] = []
    @Published private(set) var failed = false
    @Published var results: [City] = []
    private var timer: Timer?

    func start() {
        if let d = UserDefaults.standard.data(forKey: "city"), let c = try? JSONDecoder().decode(City.self, from: d) { city = c }
        refresh()
        timer = Timer.scheduledTimer(withTimeInterval: 1200, repeats: true) { [weak self] _ in self?.refresh() }
        timer?.tolerance = 60
        NSWorkspace.shared.notificationCenter.addObserver(forName: NSWorkspace.didWakeNotification, object: nil, queue: .main) { [weak self] _ in
            DispatchQueue.main.asyncAfter(deadline: .now() + 8) { self?.refresh() }
        }
    }

    func choose(_ c: City) {
        city = c; results = []; temp = nil
        UserDefaults.standard.set(try? JSONEncoder().encode(c), forKey: "city")
        refresh()
    }

    private struct Reply: Decodable {
        struct Current: Decodable {
            let time: String, temperature_2m, apparent_temperature, relative_humidity_2m, wind_speed_10m: Double
            let weather_code, is_day: Int
        }
        struct Hourly: Decodable { let time: [String]; let temperature_2m: [Double?]; let weather_code, is_day: [Int?] }
        struct Daily: Decodable { let time: [String]; let weather_code: [Int?]; let temperature_2m_max, temperature_2m_min: [Double?] }
        let current: Current, hourly: Hourly, daily: Daily
    }

    func refresh() {
        let c = city
        var u = URLComponents(string: "https://api.open-meteo.com/v1/forecast")!
        u.queryItems = [
            .init(name: "latitude", value: "\(c.lat)"), .init(name: "longitude", value: "\(c.lon)"),
            .init(name: "current", value: "temperature_2m,apparent_temperature,relative_humidity_2m,wind_speed_10m,weather_code,is_day"),
            .init(name: "hourly", value: "temperature_2m,weather_code,is_day"),
            .init(name: "daily", value: "weather_code,temperature_2m_max,temperature_2m_min"),
            .init(name: "wind_speed_unit", value: "ms"), .init(name: "timezone", value: "auto"), .init(name: "forecast_days", value: "6"),
        ]
        URLSession.shared.dataTask(with: u.url!) { d, _, _ in
            let r = d.flatMap { try? JSONDecoder().decode(Reply.self, from: $0) }
            DispatchQueue.main.async {
                guard c == self.city else { return }
                guard let r else { self.failed = true; return }
                self.failed = false
                self.apply(r)
            }
        }.resume()
    }

    private func apply(_ r: Reply) {
        func i(_ v: Double?) -> Int { Int((v ?? 0).rounded()) }
        temp = i(r.current.temperature_2m); feels = i(r.current.apparent_temperature)
        humidity = i(r.current.relative_humidity_2m); wind = i(r.current.wind_speed_10m)
        (symbol, summary) = Self.describe(r.current.weather_code, day: r.current.is_day == 1)
        high = i(r.daily.temperature_2m_max.first ?? nil); low = i(r.daily.temperature_2m_min.first ?? nil)

        // ISO local times compare correctly as strings.
        let from = r.hourly.time.firstIndex { $0 > r.current.time } ?? 0
        hours = stride(from: from, to: min(from + 16, r.hourly.time.count), by: 2).map { k in
            Slot(id: k, label: String(r.hourly.time[k].suffix(5)),
                 symbol: Self.describe(r.hourly.weather_code[k] ?? 0, day: r.hourly.is_day[k] == 1).0,
                 high: i(r.hourly.temperature_2m[k]), low: nil)
        }
        let p = DateFormatter(); p.dateFormat = "yyyy-MM-dd"; p.locale = Locale(identifier: "en_US_POSIX")
        let names = ["Yak", "Du", "Se", "Cho", "Pay", "Ju", "Sha"]
        days = r.daily.time.indices.map { k in
            let wd = p.date(from: r.daily.time[k]).map { Calendar.current.component(.weekday, from: $0) } ?? 1
            return Slot(id: k, label: k == 0 ? "Bugun" : names[wd - 1],
                        symbol: Self.describe(r.daily.weather_code[k] ?? 0, day: true).0,
                        high: i(r.daily.temperature_2m_max[k]), low: i(r.daily.temperature_2m_min[k]))
        }
    }

    func search(_ q: String) {
        guard q.count > 1 else { results = []; return }
        var u = URLComponents(string: "https://geocoding-api.open-meteo.com/v1/search")!
        u.queryItems = [.init(name: "name", value: q), .init(name: "count", value: "3"), .init(name: "language", value: "en")]
        struct R: Decodable { struct P: Decodable { let name: String; let country, admin1: String?; let latitude, longitude: Double }; let results: [P]? }
        URLSession.shared.dataTask(with: u.url!) { d, _, _ in
            let r = d.flatMap { try? JSONDecoder().decode(R.self, from: $0) }
            DispatchQueue.main.async {
                self.results = (r?.results ?? []).map { City(name: $0.name, region: $0.country ?? $0.admin1 ?? "", lat: $0.latitude, lon: $0.longitude) }
            }
        }.resume()
    }

    static func describe(_ code: Int, day: Bool) -> (String, String) {
        switch code {
        case 0: return (day ? "sun.max.fill" : "moon.stars.fill", "Ochiq havo")
        case 1, 2: return (day ? "cloud.sun.fill" : "cloud.moon.fill", "Biroz bulutli")
        case 3: return ("cloud.fill", "Bulutli")
        case 45, 48: return ("cloud.fog.fill", "Tuman")
        case 51...57: return ("cloud.drizzle.fill", "Mayda yomg'ir")
        case 61...67, 80...82: return ("cloud.rain.fill", "Yomg'ir")
        case 71...77, 85, 86: return ("cloud.snow.fill", "Qor")
        case 95...99: return ("cloud.bolt.rain.fill", "Momaqaldiroq")
        default: return ("cloud.fill", "Bulutli")
        }
    }
}

// MARK: - Calendar

final class CalendarModel: ObservableObject {
    static let shared = CalendarModel()
    // Creating the store and asking for its status both wait on a system service, so only `queue` touches them.
    private lazy var store = EKEventStore()
    @Published private(set) var status = EKAuthorizationStatus.notDetermined
    @Published private(set) var events: [EKEvent] = []
    @Published var day = Calendar.current.startOfDay(for: Date()) { didSet { reload() } }

    init() {
        NotificationCenter.default.addObserver(forName: .EKEventStoreChanged, object: nil, queue: .main) { [weak self] _ in self?.reload() }
    }

    func requestAccess() {
        if status == .denied || status == .restricted {
            NSWorkspace.shared.open(URL(string: "x-apple.systempreferences:com.apple.preference.security?Privacy_Calendars")!)
            return
        }
        NSApp.activate(ignoringOtherApps: true)
        queue.async { self.store.requestFullAccessToEvents { _, _ in DispatchQueue.main.async { self.reload() } } }
    }

    private let queue = DispatchQueue(label: "calendar", qos: .userInitiated)
    func reload() {
        let day = day
        queue.async {
            let store = self.store
            let st = EKEventStore.authorizationStatus(for: .event)
            var found: [EKEvent] = []
            if st == .fullAccess {
                let end = Calendar.current.date(byAdding: .day, value: 1, to: day)!
                found = store.events(matching: store.predicateForEvents(withStart: day, end: end, calendars: nil))
                    .sorted { $0.startDate < $1.startDate }
            }
            DispatchQueue.main.async { if self.day == day { self.status = st; self.events = found } }
        }
    }
}

// MARK: - System

final class SystemModel: ObservableObject {
    static let shared = SystemModel()
    struct Output: Identifiable, Equatable { let id: AudioDeviceID; let name: String }

    @Published private(set) var volume: Float?
    @Published private(set) var muted = false
    @Published private(set) var outputs: [Output] = []
    @Published private(set) var current: AudioDeviceID = 0
    @Published private(set) var cpu = 0.0
    @Published private(set) var memory = 0.0
    @Published private(set) var disk = 0.0
    @Published private(set) var battery: Int?
    @Published private(set) var charging = false
    @Published private(set) var awake = false
    private var assertion: IOPMAssertionID = 0
    private var ticks: (busy: UInt64, all: UInt64)?

    private struct Reading {
        var volume: Float?, muted = false, outputs: [Output] = [], current: AudioDeviceID = 0
        var cpu: Double?, memory: Double?, disk: Double?, battery: Int?, charging = false
    }
    private let queue = DispatchQueue(label: "system", qos: .userInitiated)
    private var busy = false
    private var lastDisk = Date.distantPast   // used only on `queue`

    func refresh() {
        guard !busy else { return }
        busy = true
        queue.async {
            var r = Reading()
            self.readAudio(&r); r.cpu = self.readCPU(); r.memory = self.readMemory(); self.readBattery(&r)
            // This query can take 50 ms and the answer hardly moves.
            if Date().timeIntervalSince(self.lastDisk) > 60,
               let v = try? URL(fileURLWithPath: "/").resourceValues(forKeys: [.volumeTotalCapacityKey, .volumeAvailableCapacityForImportantUsageKey]),
               let t = v.volumeTotalCapacity, let f = v.volumeAvailableCapacityForImportantUsage, t > 0 {
                r.disk = 1 - Double(f) / Double(t); self.lastDisk = Date()
            }
            DispatchQueue.main.async { self.busy = false; self.apply(r) }
        }
    }
    private func apply(_ r: Reading) {
        volume = r.volume; muted = r.muted; current = r.current; battery = r.battery; charging = r.charging
        if outputs != r.outputs { outputs = r.outputs }
        if let v = r.cpu { cpu = v }
        if let v = r.memory { memory = v }
        if let v = r.disk { disk = v }
    }

    // Audio
    private func address(_ s: AudioObjectPropertySelector, _ scope: AudioObjectPropertyScope = kAudioObjectPropertyScopeGlobal) -> AudioObjectPropertyAddress {
        AudioObjectPropertyAddress(mSelector: s, mScope: scope, mElement: kAudioObjectPropertyElementMain)
    }
    private func read<T>(_ id: AudioObjectID, _ a: AudioObjectPropertyAddress, _ initial: T) -> T? {
        var a = a, v = initial, size = UInt32(MemoryLayout<T>.size)
        guard AudioObjectHasProperty(id, &a) else { return nil }
        return withUnsafeMutablePointer(to: &v) { AudioObjectGetPropertyData(id, &a, 0, nil, &size, $0) } == noErr ? v : nil
    }
    private let volumeSelector = kAudioHardwareServiceDeviceProperty_VirtualMainVolume

    private func readAudio(_ r: inout Reading) {
        let system = AudioObjectID(kAudioObjectSystemObject)
        r.current = read(system, address(kAudioHardwarePropertyDefaultOutputDevice), AudioDeviceID(0)) ?? 0
        r.volume = read(r.current, address(volumeSelector, kAudioDevicePropertyScopeOutput), Float32(0))
        r.muted = (read(r.current, address(kAudioDevicePropertyMute, kAudioDevicePropertyScopeOutput), UInt32(0)) ?? 0) == 1

        var a = address(kAudioHardwarePropertyDevices), size: UInt32 = 0
        guard AudioObjectGetPropertyDataSize(system, &a, 0, nil, &size) == noErr, size > 0 else { return }
        var ids = [AudioDeviceID](repeating: 0, count: Int(size) / MemoryLayout<AudioDeviceID>.size)
        guard AudioObjectGetPropertyData(system, &a, 0, nil, &size, &ids) == noErr else { return }
        let found: [Output] = ids.compactMap { id in
            var s = address(kAudioDevicePropertyStreams, kAudioDevicePropertyScopeOutput), n: UInt32 = 0
            guard AudioObjectGetPropertyDataSize(id, &s, 0, nil, &n) == noErr, n > 0 else { return nil }
            var na = address(kAudioObjectPropertyName), ns = UInt32(MemoryLayout<Unmanaged<CFString>?>.size)
            var name: Unmanaged<CFString>?
            guard AudioObjectGetPropertyData(id, &na, 0, nil, &ns, &name) == noErr, let name else { return nil }
            return Output(id: id, name: name.takeRetainedValue() as String)
        }
        r.outputs = found
    }

    func setVolume(_ v: Float) {
        var a = address(volumeSelector, kAudioDevicePropertyScopeOutput), x = Float32(min(max(v, 0), 1))
        AudioObjectSetPropertyData(current, &a, 0, nil, UInt32(MemoryLayout<Float32>.size), &x)
        volume = x
        if muted && x > 0 { toggleMute() }
    }
    func toggleMute() {
        var a = address(kAudioDevicePropertyMute, kAudioDevicePropertyScopeOutput), x: UInt32 = muted ? 0 : 1
        if AudioObjectSetPropertyData(current, &a, 0, nil, UInt32(MemoryLayout<UInt32>.size), &x) == noErr { muted.toggle() }
    }
    func select(_ o: Output) {
        var a = address(kAudioHardwarePropertyDefaultOutputDevice), x = o.id
        AudioObjectSetPropertyData(AudioObjectID(kAudioObjectSystemObject), &a, 0, nil, UInt32(MemoryLayout<AudioDeviceID>.size), &x)
        current = o.id
        refresh()
    }

    // Load
    private let host = mach_host_self()
    private func readCPU() -> Double? {
        var info = host_cpu_load_info(), n = mach_msg_type_number_t(MemoryLayout<host_cpu_load_info>.stride / MemoryLayout<integer_t>.stride)
        let r = withUnsafeMutablePointer(to: &info) {
            $0.withMemoryRebound(to: integer_t.self, capacity: Int(n)) { host_statistics(host, HOST_CPU_LOAD_INFO, $0, &n) }
        }
        guard r == KERN_SUCCESS else { return nil }
        let t = info.cpu_ticks
        let busy = UInt64(t.0) + UInt64(t.1) + UInt64(t.3), all = busy + UInt64(t.2)
        defer { ticks = (busy, all) }
        guard let old = ticks, all > old.all, busy >= old.busy else { return nil }
        return Double(busy - old.busy) / Double(all - old.all)
    }
    private func readMemory() -> Double? {
        var s = vm_statistics64(), n = mach_msg_type_number_t(MemoryLayout<vm_statistics64>.stride / MemoryLayout<integer_t>.stride)
        let r = withUnsafeMutablePointer(to: &s) {
            $0.withMemoryRebound(to: integer_t.self, capacity: Int(n)) { host_statistics64(host, HOST_VM_INFO64, $0, &n) }
        }
        guard r == KERN_SUCCESS else { return nil }
        let app = Double(s.internal_page_count) - Double(s.purgeable_count)
        let used = (app + Double(s.wire_count) + Double(s.compressor_page_count)) * Double(getpagesize())
        return min(max(used / Double(ProcessInfo.processInfo.physicalMemory), 0), 1)
    }
    private func readBattery(_ r: inout Reading) {
        let blob = IOPSCopyPowerSourcesInfo().takeRetainedValue()
        let list = IOPSCopyPowerSourcesList(blob).takeRetainedValue() as [CFTypeRef]
        guard let s = list.first, let d = IOPSGetPowerSourceDescription(blob, s)?.takeUnretainedValue() as? [String: Any] else { return }
        r.battery = d[kIOPSCurrentCapacityKey] as? Int
        r.charging = d[kIOPSPowerSourceStateKey] as? String == kIOPSACPowerValue
    }

    func toggleAwake() {
        if awake { IOPMAssertionRelease(assertion); awake = false } else {
            awake = IOPMAssertionCreateWithName(kIOPMAssertionTypePreventUserIdleDisplaySleep as CFString,
                                                IOPMAssertionLevel(kIOPMAssertionLevelOn), "NotchHub" as CFString, &assertion) == kIOReturnSuccess
        }
    }
}
