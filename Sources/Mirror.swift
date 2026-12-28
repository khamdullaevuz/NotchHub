import AVFoundation
import SwiftUI

final class MirrorModel: ObservableObject {
    static let shared = MirrorModel()
    let session = AVCaptureSession()
    private let queue = DispatchQueue(label: "mirror")
    private var wanted = false
    @Published private(set) var on = false
    @Published private(set) var problem: String?

    func start() {
        wanted = true
        problem = nil
        if AVCaptureDevice.authorizationStatus(for: .video) == .notDetermined { NSApp.activate(ignoringOtherApps: true) }
        AVCaptureDevice.requestAccess(for: .video) { ok in
            DispatchQueue.main.async {
                guard self.wanted else { return }
                guard ok else { self.problem = "Kameraga ruxsat yo'q. Tizim sozlamalari › Maxfiylik › Kamera"; return }
                self.queue.async {
                    if self.session.inputs.isEmpty {
                        guard let d = AVCaptureDevice.default(for: .video), let i = try? AVCaptureDeviceInput(device: d), self.session.canAddInput(i) else {
                            DispatchQueue.main.async { self.problem = "Kamera topilmadi" }; return
                        }
                        self.session.addInput(i)
                    }
                    self.session.startRunning()
                    DispatchQueue.main.async { if self.wanted { self.on = true } else { self.stop() } }
                }
            }
        }
    }
    func stop() { wanted = false; on = false; queue.async { if self.session.isRunning { self.session.stopRunning() } } }
}

private struct Preview: NSViewRepresentable {
    func makeNSView(context: Context) -> NSView {
        let v = NSView(), l = AVCaptureVideoPreviewLayer(session: MirrorModel.shared.session)
        l.videoGravity = .resizeAspectFill
        if let c = l.connection, c.isVideoMirroringSupported { c.automaticallyAdjustsVideoMirroring = false; c.isVideoMirrored = true }
        v.layer = l; v.wantsLayer = true
        return v
    }
    func updateNSView(_ v: NSView, context: Context) {}
}

struct MirrorView: View {
    @ObservedObject private var m = MirrorModel.shared
    var body: some View {
        ZStack {
            RoundedRectangle(cornerRadius: 18).fill(.white.opacity(0.07))
            if m.on { Preview() } else {
                VStack(spacing: 10) {
                    Text(m.problem ?? "Kamera faqat shu bo'lim ochiq paytda ishlaydi").font(.system(size: 12)).foregroundStyle(.white.opacity(0.65))
                    Pill(title: "Kamerani yoqish", icon: "web.camera", action: m.start)
                }
            }
        }
        .clipShape(RoundedRectangle(cornerRadius: 18, style: .continuous))
        .onDisappear { m.stop() }
    }
}
