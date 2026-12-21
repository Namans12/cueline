import AppKit
import CoreGraphics
import ImageIO
import PresenterCore
import ScreenCaptureKit

/// Screen Recording permission. The check never asks; the request asks once (a denied app is never asked again, the
/// presenter must allow it in System Settings, Privacy and Security, Screen Recording).
enum ScreenPermission {
    static var granted: Bool { CGPreflightScreenCaptureAccess() }
    @discardableResult static func request() -> Bool { CGRequestScreenCaptureAccess() }
    static let settingsURL = URL(string: "x-apple.systempreferences:com.apple.preference.security?Privacy_ScreenCapture")!
}

/// One picture of the screen for an Ask about the screen: the display under the mouse (else the main display), without
/// any Cueline window, cut to 1600 px on the long side and written as a JPEG. Only the screen key and the developer flag
/// ever reach this; no check calls it.
enum ScreenCapture {
    /// Seconds before a capture that never answers counts as a failure, so an Ask is never stuck waiting for it.
    static let timeoutSeconds = 8.0

    @MainActor static func capture() async -> Result<ScreenShot, ScreenFailure> {
        guard ScreenPermission.granted else { return .failure(.denied) }
        // Read here: the pointer and the screens belong to the main actor. NSScreen.main is the screen of the key window,
        // and the strip can never be key, so "the main display" is the one with the menu bar.
        let mouse = NSEvent.mouseLocation
        let frames = NSScreen.screens.compactMap { s -> (id: UInt32, frame: CGRect)? in
            (s.deviceDescription[NSDeviceDescriptionKey("NSScreenNumber")] as? NSNumber).map { ($0.uint32Value, s.frame) }
        }
        let mainID = CGMainDisplayID()
        // Cueline's own windows on screen now (an NSWindow's number is its CGWindowID, as ScreenCaptureKit lists it).
        let onScreen = NSApp.windows.filter { $0.isVisible && $0.windowNumber > 0 }.map { UInt32($0.windowNumber) }
        return await withCheckedContinuation { continuation in
            let once = Once(continuation)
            Task.detached { once.resume(await grab(mouse: mouse, frames: frames, mainID: mainID, onScreen: onScreen)) }
            Task.detached {
                try? await Task.sleep(for: .seconds(timeoutSeconds))
                once.resume(.failure(.timedOut))
            }
        }
    }

    /// Resumes a continuation at most once: whichever of the capture and the timer comes first.
    private final class Once: @unchecked Sendable {
        private let lock = NSLock()
        private var continuation: CheckedContinuation<Result<ScreenShot, ScreenFailure>, Never>?
        init(_ c: CheckedContinuation<Result<ScreenShot, ScreenFailure>, Never>) { continuation = c }
        func resume(_ value: Result<ScreenShot, ScreenFailure>) {
            let c = lock.withLock { () -> CheckedContinuation<Result<ScreenShot, ScreenFailure>, Never>? in
                defer { continuation = nil }
                return continuation
            }
            c?.resume(returning: value)
        }
    }

    private static func grab(mouse: CGPoint, frames: [(id: UInt32, frame: CGRect)], mainID: UInt32, onScreen: [UInt32]) async -> Result<ScreenShot, ScreenFailure> {
        do {
            // Throws when Screen Recording is not allowed (a stale grant after a rebuild looks allowed and fails here).
            let content = try await SCShareableContent.current
            let wanted = ScreenPick.displayID(mouse: mouse, frames: frames, mainID: mainID)
            guard let display = content.displays.first(where: { $0.displayID == wanted }) ?? content.displays.first else {
                return .failure(.noDisplay)
            }
            // Every Cueline window is left out window by window, every time, as well as by its `sharingType = .none`
            // (see ScreenExclusion): no picture at all if one of Cueline's visible windows is missing from the list.
            let listed = content.windows.map {
                ScreenExclusion.Listed(id: $0.windowID, pid: $0.owningApplication?.processID, bundleID: $0.owningApplication?.bundleIdentifier)
            }
            guard let ids = ScreenExclusion.windows(listed: listed, ownPid: getpid(), ownBundleID: Bundle.main.bundleIdentifier,
                                                    onScreen: onScreen) else {
                return .failure(.ownWindowUnlisted)
            }
            let skip = Set(ids)
            let filter = SCContentFilter(display: display, excludingWindows: content.windows.filter { skip.contains($0.windowID) })
            let scale = Double(filter.pointPixelScale)
            guard let size = ScreenFit.size(width: Int(Double(display.width) * scale), height: Int(Double(display.height) * scale)) else {
                return .failure(.noDisplay)
            }
            let config = SCStreamConfiguration()
            config.width = size.width
            config.height = size.height
            config.showsCursor = false
            config.pixelFormat = kCVPixelFormatType_32BGRA
            config.captureResolution = .best
            let image = try await SCScreenshotManager.captureImage(contentFilter: filter, configuration: config)
            return encode(image)
        } catch {
            return .failure(.denied)
        }
    }

    /// JPEG at quality 0.8; over 3 MB (Claude takes 5 MB), once more at 1200 px and 0.6.
    static func encode(_ image: CGImage) -> Result<ScreenShot, ScreenFailure> {
        for (long, quality) in [(ScreenFit.maxLong, ScreenFit.quality), (ScreenFit.retryLong, ScreenFit.retryQuality)] {
            guard let size = ScreenFit.size(width: image.width, height: image.height, maxLong: long),
                  let flat = opaque(image, width: size.width, height: size.height),
                  let data = jpeg(flat, quality: quality) else { return .failure(.couldNotEncode) }
            if data.count <= ScreenFit.maxBytes {
                return .success(ScreenShot(data: data, mediaType: "image/jpeg", width: size.width, height: size.height))
            }
        }
        return .failure(.couldNotEncode)
    }

    /// The picture on an opaque sRGB canvas of the given size (JPEG has no alpha; this also does the scaling).
    private static func opaque(_ image: CGImage, width: Int, height: Int) -> CGImage? {
        guard let space = CGColorSpace(name: CGColorSpace.sRGB),
              let context = CGContext(data: nil, width: width, height: height, bitsPerComponent: 8, bytesPerRow: 0, space: space,
                                      bitmapInfo: CGImageAlphaInfo.noneSkipFirst.rawValue | CGBitmapInfo.byteOrder32Little.rawValue)
        else { return nil }
        context.interpolationQuality = .high
        context.draw(image, in: CGRect(x: 0, y: 0, width: width, height: height))
        return context.makeImage()
    }

    private static func jpeg(_ image: CGImage, quality: Double) -> Data? {
        let data = NSMutableData()
        guard let destination = CGImageDestinationCreateWithData(data, "public.jpeg" as CFString, 1, nil) else { return nil }
        CGImageDestinationAddImage(destination, image, [kCGImageDestinationLossyCompressionQuality: quality] as CFDictionary)
        return CGImageDestinationFinalize(destination) ? data as Data : nil
    }
}

/// The picture's temp file, for Codex only (it takes a file, not stdin). Mode 0600 in the ask folder, which is 0700; it is
/// deleted when the run ends, and any left by a crash are swept at launch and at quit. Never in /tmp.
enum ScreenTempFile {
    static var folder: String { ClaudeLaunch.askFolderPath(home: NSHomeDirectory()) }

    /// A new file `screen-<uuid>.jpg` (or .png), never over an existing one and never through a link. Nil if it cannot be written.
    static func write(_ shot: ScreenShot, folder: String = ScreenTempFile.folder) -> String? {
        let path = folder + "/screen-\(UUID().uuidString).\(shot.fileExtension)"
        let fd = open(path, O_WRONLY | O_CREAT | O_EXCL | O_NOFOLLOW, 0o600)
        guard fd >= 0 else { return nil }
        defer { close(fd) }
        var written = 0
        let ok = shot.data.withUnsafeBytes { raw -> Bool in
            while written < raw.count {
                let n = Darwin.write(fd, raw.baseAddress! + written, raw.count - written)
                if n < 0 { if errno == EINTR { continue }; return false }
                written += n
            }
            return true
        }
        if !ok { unlink(path); return nil }
        return path
    }

    static func delete(_ path: String) { unlink(path) }

    /// Removes every `screen-*.jpg` and `screen-*.png` in `folder`; the number removed.
    @discardableResult static func sweep(folder: String = ScreenTempFile.folder) -> Int {
        let names = (try? FileManager.default.contentsOfDirectory(atPath: folder)) ?? []
        var removed = 0
        for name in names where name.hasPrefix("screen-") && (name.hasSuffix(".jpg") || name.hasSuffix(".png")) {
            if unlink(folder + "/" + name) == 0 { removed += 1 }
        }
        return removed
    }
}
