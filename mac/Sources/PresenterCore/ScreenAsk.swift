import Foundation

/// One picture of the screen, ready to send: JPEG (or PNG for the developer flag), already cut down to size.
/// It lives in memory for the length of one Ask and is never written to a chat or a file, except the short-lived
/// temp file Codex needs (see `ScreenAttachment`).
public struct ScreenShot: Equatable, Sendable {
    public var data: Data
    /// "image/jpeg" or "image/png".
    public var mediaType: String
    public var width: Int
    public var height: Int

    public init(data: Data, mediaType: String, width: Int, height: Int) {
        self.data = data; self.mediaType = mediaType; self.width = width; self.height = height
    }

    /// The temp file's extension for Codex, which reads the file's own kind from its name.
    public var fileExtension: String { mediaType == "image/png" ? "png" : "jpg" }
}

/// Why no picture could be taken. Every one of them shows the same card (`ScreenAsk.failureText`): the presenter's
/// remedy is the same, and a reason in other words would only confuse in the middle of a call.
public enum ScreenFailure: Error, Equatable, Sendable {
    case denied, noDisplay, couldNotEncode, timedOut
    /// A Cueline window on screen was not in the capture's window list, so it could not be left out for sure:
    /// no picture is taken rather than one that might show the strip.
    case ownWindowUnlisted
}

/// Which windows the screen picture leaves out. Always window by window (one path, used every time), matching
/// Cueline by its process or its bundle id, and checked against the windows Cueline itself has on screen: if one of
/// those is missing from the capture's list, there is no picture (fail closed). The windows' own
/// `sharingType = .none` stays as the second guard.
public enum ScreenExclusion {
    public struct Listed: Equatable, Sendable {
        public var id: UInt32
        public var pid: Int32?
        public var bundleID: String?
        public init(id: UInt32, pid: Int32?, bundleID: String?) { self.id = id; self.pid = pid; self.bundleID = bundleID }
    }

    /// The ids to leave out, or nil when a window in `onScreen` (Cueline's own visible windows) is not in `listed`.
    public static func windows(listed: [Listed], ownPid: Int32, ownBundleID: String?, onScreen: [UInt32]) -> [UInt32]? {
        let ids = Set(listed.map(\.id))
        guard onScreen.allSatisfy({ ids.contains($0) }) else { return nil }
        let own = Set(onScreen)
        var out: [UInt32] = []
        for w in listed where own.contains(w.id) || w.pid == ownPid || (ownBundleID != nil && w.bundleID == ownBundleID) {
            out.append(w.id)
        }
        return out
    }
}

/// How the picture reaches the assistant: Claude takes it inside stdin (nothing on disk), Codex takes a file.
public enum ScreenAttachment: Equatable, Sendable {
    case none, stdin, file(String)
}

/// The size a screen picture is cut down to. Both models shrink big pictures themselves (Claude to about 1568 px on
/// the long side), so more pixels would only cost time and bytes.
public enum ScreenFit {
    public static let maxLong = 1600
    /// JPEG quality, and the 3 MB ceiling (Claude's limit is 5 MB) above which the app tries again smaller.
    public static let quality = 0.8
    public static let maxBytes = 3_000_000
    public static let retryLong = 1200
    public static let retryQuality = 0.6

    /// The pixel size of a `width` x `height` screen cut to `maxLong` on its long side: the ratio is kept, it never
    /// grows, and a size that had to change comes out with even numbers (some encoders want them). Nil for a size
    /// that is zero or negative.
    public static func size(width: Int, height: Int, maxLong: Int = ScreenFit.maxLong) -> (width: Int, height: Int)? {
        guard width > 0, height > 0, maxLong > 0 else { return nil }
        let long = max(width, height)
        guard long > maxLong else { return (width, height) }
        let scale = Double(maxLong) / Double(long)
        func even(_ v: Int) -> Int { max(2, Int((Double(v) * scale / 2).rounded()) * 2) }
        return (even(width), even(height))
    }
}

/// Which screen is photographed: the one under the mouse (a presenter whose slides run on a second display points at
/// it), else the main display, the one with the menu bar.
public enum ScreenPick {
    /// `frames` are the screens' frames in the same global coordinates as the mouse (AppKit's, origin bottom left).
    public static func displayID(mouse: CGPoint, frames: [(id: UInt32, frame: CGRect)], mainID: UInt32) -> UInt32 {
        frames.first { $0.frame.contains(mouse) }?.id ?? mainID
    }
}

/// The rules of an Ask about the screen. Pure, so each is checked.
public enum ScreenAsk {
    /// The error card when no picture could be taken. The Ask is not sent.
    public static let failureText = "Cueline can't see your screen. Allow Screen Recording in System Settings, then try again."
    /// Shown in Settings (and the strip's pill) while the assistant is Antigravity.
    public static let antigravityNote = "Antigravity can't take pictures."
    /// Put before the question on the answer card and in history, so a screen Ask is told apart.
    public static let questionPrefix = "Screen: "

    public enum Use: Equatable, Sendable {
        case use
        /// The picture is not sent; the Ask goes out as an ordinary one and the note says why.
        case drop(String)
    }

    /// Checked when the picture is taken and again at the send: the switch may have been turned off, or the assistant
    /// changed to Antigravity, in between.
    public static func use(enabled: Bool, assistant: Assistant) -> Use {
        guard enabled else { return .drop("No screen picture sent: Ask can include my screen is off.") }
        guard assistant.acceptsImage else { return .drop("No screen picture sent. " + antigravityNote) }
        return .use
    }

    /// Whether a press of an Ask key takes a picture now. `screenKey`: it was the screen key (the plain Ask key never
    /// does). While listening, only the press that ends it, and only when nothing was taken yet and the press was not
    /// the hold that cancels (`held` seconds). From any other state the press starts listening, and takes it.
    public static func capturesOnPress(screenKey: Bool, state: AskFlow.State, hasShot: Bool, held: Double) -> Bool {
        guard screenKey else { return false }
        if case .listening = state { return !hasShot && held < AskFlow.holdToCancel }
        return true
    }

    /// The card's question line for a screen Ask.
    public static func label(_ question: String) -> String { questionPrefix + question }
}

/// The newest exchanges of this call that the chat the next Ask continues never saw. A screen Ask is never in the call's
/// chat (its picture must not be stored), so a later Ask that continues that chat would lose it; those exchanges go into
/// that Ask's prompt as earlier text instead, so "remember the last 5" holds. Pure: the app says when a screen Ask
/// answered (`add`) and when any other Ask answered (`clear`: it carried them, so the chat holds them now).
public struct UnseenExchanges: Sendable, Equatable {
    public private(set) var count = 0

    public init() {}

    /// A screen Ask answered and was recorded in memory.
    public mutating func add() { count += 1 }

    /// A new call, or an Ask that carried them has answered.
    public mutating func clear() { count = 0 }

    /// The earlier exchanges for the next Ask's prompt: all of memory when the chat does not hold the call
    /// (`includeEarlier`), else only the newest ones it never saw.
    public func earlier(_ memory: [AskExchange], includeEarlier: Bool) -> [AskExchange] {
        includeEarlier ? memory : Array(memory.suffix(count))
    }
}
