import AppKit
import CoreImage
import ScreenCaptureKit
import WebKit

/// Screen sharing for `getDisplayMedia`. WebKit has no public hook for it in a third-party web
/// view, so the page shim calls here instead. The user picks a window or display in macOS's own
/// sharing picker (every time; Wren never remembers "Allow"), ScreenCaptureKit captures it, and
/// downscaled JPEG frames are pushed into a canvas in the page whose `captureStream()` is the
/// MediaStream the site receives. Limits: video only (no audio), ~10 frames per second, capped at
/// 1280 px wide — a deliberate trade for staying on public API.
///
/// Sharing "the current tab" is the other source: it needs no screen-recording permission and no
/// picker. Wren snapshots the tab you are looking at about five times a second and sends those
/// frames the same way. Lower frame rate than a window share, so it suits pages, slides and
/// documents; it follows you when you switch tabs, and skips the call's own tab so the call never
/// shows itself.
@MainActor
final class ScreenShareCoordinator: NSObject, SCContentSharingPickerObserver {
    private var sessions: [ObjectIdentifier: ScreenShareSession] = [:]
    private var pickerContinuation: CheckedContinuation<SCContentFilter?, Never>?

    private enum Source { case currentTab, windowOrScreen, cancel }

    /// `currentTab` is the web view in front, which a tab share follows.
    func start(for webView: WKWebView, host: String, currentTab: @escaping @MainActor () -> WKWebView?) async -> [String: Any] {
        let id = ObjectIdentifier(webView)
        stop(for: webView)
        switch await chooseSource(for: webView, host: host) {
        case .cancel:
            return ["state": "denied"]
        case .currentTab:
            let session = ScreenShareSession(webView: webView) { [weak self] in
                self?.sessions[id] = nil
            }
            session.startTabSharing(currentTab: currentTab)
            sessions[id] = session
            // The canvas takes the size of the first frame; this is only where it starts.
            return ["state": "granted", "width": 1280, "height": 720]
        case .windowOrScreen:
            return await startWindowOrScreen(for: webView, id: id)
        }
    }

    private func chooseSource(for webView: WKWebView, host: String) async -> Source {
        let alert = NSAlert()
        alert.messageText = "Share with \(host)?"
        alert.informativeText = "“Current Tab” shares the tab you are looking at and follows you as you switch tabs. It needs no extra macOS permission and refreshes a few times a second, which is fine for pages and slides. For smooth video, share a window or screen instead. Your call tab is never shown back to the call."
        alert.addButton(withTitle: "Share Current Tab")
        alert.addButton(withTitle: "Window or Screen…")
        alert.addButton(withTitle: "Cancel")
        let response: NSApplication.ModalResponse
        if let window = webView.window {
            response = await withCheckedContinuation { continuation in
                alert.beginSheetModal(for: window) { continuation.resume(returning: $0) }
            }
        } else {
            response = alert.runModal()
        }
        switch response {
        case .alertFirstButtonReturn: return .currentTab
        case .alertSecondButtonReturn: return .windowOrScreen
        default: return .cancel
        }
    }

    private func startWindowOrScreen(for webView: WKWebView, id: ObjectIdentifier) async -> [String: Any] {
        guard let filter = await pick() else { return ["state": "denied"] }
        let size = Self.captureSize(for: filter)
        let session = ScreenShareSession(webView: webView) { [weak self] in
            self?.sessions[id] = nil
        }
        do {
            try await session.start(filter: filter, size: size)
        } catch {
            return ["state": "denied"]
        }
        sessions[id] = session
        return ["state": "granted", "width": Int(size.width), "height": Int(size.height)]
    }

    func stop(for webView: WKWebView) {
        let id = ObjectIdentifier(webView)
        sessions[id]?.stop(notifyPage: true)
        sessions[id] = nil
    }

    private static func captureSize(for filter: SCContentFilter) -> CGSize {
        let scale = CGFloat(filter.pointPixelScale)
        var width = max(filter.contentRect.width * scale, 2)
        var height = max(filter.contentRect.height * scale, 2)
        if width > 1280 {
            height *= 1280 / width
            width = 1280
        }
        return CGSize(width: width.rounded(), height: height.rounded())
    }

    // MARK: Picker

    private func pick() async -> SCContentFilter? {
        let picker = SCContentSharingPicker.shared
        var configuration = SCContentSharingPickerConfiguration()
        configuration.allowedPickerModes = [.singleWindow, .singleDisplay]
        picker.defaultConfiguration = configuration
        picker.add(self)
        picker.isActive = true
        defer {
            picker.isActive = false
            picker.remove(self)
        }
        return await withCheckedContinuation { continuation in
            pickerContinuation = continuation
            picker.present()
        }
    }

    private func finishPicking(_ filter: SCContentFilter?) {
        pickerContinuation?.resume(returning: filter)
        pickerContinuation = nil
    }

    nonisolated func contentSharingPicker(_ picker: SCContentSharingPicker, didUpdateWith filter: SCContentFilter, for stream: SCStream?) {
        Task { @MainActor in self.finishPicking(filter) }
    }

    nonisolated func contentSharingPicker(_ picker: SCContentSharingPicker, didCancelFor stream: SCStream?) {
        Task { @MainActor in self.finishPicking(nil) }
    }

    nonisolated func contentSharingPickerStartDidFailWithError(_ error: Error) {
        Task { @MainActor in self.finishPicking(nil) }
    }
}

/// One running capture, tied to one web view.
@MainActor
final class ScreenShareSession: NSObject, SCStreamOutput, SCStreamDelegate {
    private weak var webView: WKWebView?
    private var stream: SCStream?
    private let onEnd: () -> Void
    private var frameInFlight = false
    private var ended = false
    private nonisolated let context = CIContext()
    private let queue = DispatchQueue(label: "wren.screenshare", qos: .userInitiated)

    init(webView: WKWebView, onEnd: @escaping () -> Void) {
        self.webView = webView
        self.onEnd = onEnd
    }

    func start(filter: SCContentFilter, size: CGSize) async throws {
        let configuration = SCStreamConfiguration()
        configuration.width = Int(size.width)
        configuration.height = Int(size.height)
        configuration.minimumFrameInterval = CMTime(value: 1, timescale: 10)
        configuration.pixelFormat = kCVPixelFormatType_32BGRA
        configuration.showsCursor = true
        let stream = SCStream(filter: filter, configuration: configuration, delegate: self)
        try stream.addStreamOutput(self, type: .screen, sampleHandlerQueue: queue)
        try await stream.startCapture()
        self.stream = stream
    }

    // MARK: Current tab

    private var tabLoop: Task<Void, Never>?

    /// Snapshots whatever tab is in front, about five times a second, one at a time.
    func startTabSharing(currentTab: @escaping @MainActor () -> WKWebView?) {
        tabLoop = Task { @MainActor [weak self] in
            while !Task.isCancelled {
                try? await Task.sleep(for: .milliseconds(200))
                guard let self, !self.ended else { return }
                await self.sendFrame(of: currentTab())
            }
        }
    }

    private func sendFrame(of target: WKWebView?) async {
        // The call's own tab is skipped: showing it would send the call its own picture.
        guard !frameInFlight, let target, target !== webView, target.window != nil else { return }
        let configuration = WKSnapshotConfiguration()
        configuration.snapshotWidth = NSNumber(value: 1280)
        let image: NSImage? = await withCheckedContinuation { continuation in
            target.takeSnapshot(with: configuration) { image, _ in continuation.resume(returning: image) }
        }
        guard let image, let cgImage = image.cgImage(forProposedRect: nil, context: nil, hints: nil),
              let base64 = await Self.jpegBase64(from: cgImage) else { return }
        push(base64)
    }

    /// Encoding takes a few milliseconds, so it runs off the main thread.
    nonisolated private static func jpegBase64(from image: CGImage) async -> String? {
        NSBitmapImageRep(cgImage: image).representation(using: .jpeg, properties: [.compressionFactor: 0.6])?
            .base64EncodedString()
    }

    func stop(notifyPage: Bool) {
        guard !ended else { return }
        ended = true
        tabLoop?.cancel()
        tabLoop = nil
        let stream = stream
        self.stream = nil
        Task { try? await stream?.stopCapture() }
        if notifyPage {
            webView?.evaluateJavaScript("window.__wrenScreenEnded && window.__wrenScreenEnded()",
                                        in: nil, in: .page, completionHandler: nil)
        }
        onEnd()
    }

    // The system "Stop sharing" control, or the shared window going away, ends the stream.
    nonisolated func stream(_ stream: SCStream, didStopWithError error: Error) {
        Task { @MainActor in self.stop(notifyPage: true) }
    }

    nonisolated func stream(_ stream: SCStream, didOutputSampleBuffer sampleBuffer: CMSampleBuffer, of type: SCStreamOutputType) {
        guard type == .screen, sampleBuffer.isValid, let pixels = sampleBuffer.imageBuffer else { return }
        // Skip idle/blank frames: only "complete" frames carry new pixels.
        guard let attachments = CMSampleBufferGetSampleAttachmentsArray(sampleBuffer, createIfNecessary: false) as? [[SCStreamFrameInfo: Any]],
              let raw = attachments.first?[.status] as? Int, SCFrameStatus(rawValue: raw) == .complete else { return }
        let image = CIImage(cvPixelBuffer: pixels)
        let colorSpace = CGColorSpace(name: CGColorSpace.sRGB)!
        let options = [kCGImageDestinationLossyCompressionQuality as CIImageRepresentationOption: 0.6]
        guard let jpeg = context.jpegRepresentation(of: image, colorSpace: colorSpace, options: options) else { return }
        let base64 = jpeg.base64EncodedString()
        Task { @MainActor in self.push(base64) }
    }

    private func push(_ base64: String) {
        // One frame in flight at a time: a slow page drops frames instead of queueing them.
        guard !ended, !frameInFlight, let webView else { return }
        frameInFlight = true
        webView.evaluateJavaScript("window.__wrenScreenFrame && window.__wrenScreenFrame('\(base64)')",
                                   in: nil, in: .page) { [weak self] _ in
            Task { @MainActor in self?.frameInFlight = false }
        }
    }
}
