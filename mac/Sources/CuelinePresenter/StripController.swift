import AppKit
import WebKit
import os
import PresenterCore

let dropLog = Logger(subsystem: "app.cueline.presenter", category: "drop")

/// The strip's page view. It takes every mouse event itself, so the page never sees one: a drag moves the panel,
/// a click (released within 3 pt) is passed to the page as `onClick` in page pixels, the left and right edges
/// resize its width, and the grip the page draws in the bottom-right corner resizes width and height freely with
/// the top edge fixed. File drops are left to WebKit and the page.
@MainActor final class StripWebView: WKWebView {
    private let edge: CGFloat = 8
    private let grip: CGFloat = 24   // bottom-right square around the page's grip (strip.css .grip: 13 pt, 7 pt in)
    var textSize: () -> Double = { 28 }
    var onResizeEnded: () -> Void = {}
    var onClick: (CGPoint) -> Void = { _ in }
    private(set) var isResizing = false

    private enum Zone { case left, right, grip, body }

    override func hitTest(_ point: NSPoint) -> NSView? { frame.contains(point) ? self : nil }
    override func acceptsFirstMouse(for event: NSEvent?) -> Bool { true }
    override var mouseDownCanMoveWindow: Bool { false }

    override func updateTrackingAreas() {
        super.updateTrackingAreas()
        for t in trackingAreas where t.owner === self { removeTrackingArea(t) }
        addTrackingArea(NSTrackingArea(rect: .zero, options: [.mouseMoved, .mouseEnteredAndExited, .cursorUpdate, .activeAlways, .inVisibleRect],
                                       owner: self, userInfo: nil))
    }

    /// Zones are tested in window coordinates (origin bottom-left, no flipped-coordinate conversion).
    private func zone(_ e: NSEvent) -> Zone {
        guard let c = window?.contentView else { return .body }
        let p = e.locationInWindow, w = c.bounds.width
        if p.x >= w - grip && p.y <= grip { return .grip }
        if p.x <= edge { return .left }
        if p.x >= w - edge { return .right }
        return .body
    }
    private func updateCursor(_ event: NSEvent) {
        switch zone(event) {
        case .left, .right: NSCursor.resizeLeftRight.set()
        case .grip:
            if #available(macOS 15.0, *) { NSCursor.frameResize(position: .bottomRight, directions: .all).set() }
            else { NSCursor.crosshair.set() }
        case .body: NSCursor.arrow.set()
        }
    }
    override func mouseMoved(with event: NSEvent) { updateCursor(event) }
    override func mouseEntered(with event: NSEvent) { updateCursor(event) }
    override func cursorUpdate(with event: NSEvent) { updateCursor(event) }
    override func mouseExited(with event: NSEvent) { NSCursor.arrow.set() }

    // Diagnostics only: log whether AppKit routes a drag to the web view at all, then let WebKit handle it.
    override func draggingEntered(_ sender: NSDraggingInfo) -> NSDragOperation {
        let op = super.draggingEntered(sender)
        let types = sender.draggingPasteboard.types?.map { $0.rawValue }.joined(separator: ",") ?? ""
        dropLog.info("native draggingEntered op=\(op.rawValue) types=\(types, privacy: .public)")
        return op
    }
    override func performDragOperation(_ sender: NSDraggingInfo) -> Bool {
        let ok = super.performDragOperation(sender)
        dropLog.info("native performDragOperation result=\(ok)")
        return ok
    }

    override func mouseDown(with event: NSEvent) {
        guard let w = window else { return }
        let z = zone(event)
        guard z == .body else { resize(w, z); return }
        switch clickOrDrag(w, event) {
        case .click(let p): onClick(p)
        case .drag(let e): w.performDrag(with: e)
        case .done: break
        }
    }

    private enum Press { case click(CGPoint), drag(NSEvent), done }

    /// Follows the press without activating anything. Released within 3 pt of where it went down (and within
    /// 0.6 s) it is a click, reported in page pixels (origin top-left). Moved further, or held, it moves the panel.
    private func clickOrDrag(_ w: NSWindow, _ down: NSEvent) -> Press {
        let start = down.locationInWindow, slop: CGFloat = 3
        let deadline = Date(timeIntervalSinceNow: 0.6)
        while let e = NSApp.nextEvent(matching: [.leftMouseDragged, .leftMouseUp], until: deadline, inMode: .eventTracking, dequeue: true) {
            let dx = e.locationInWindow.x - start.x, dy = e.locationInWindow.y - start.y
            let far = hypot(dx, dy) > slop
            if e.type == .leftMouseUp {
                if !far {
                    let p = convert(start, from: nil)
                    return .click(CGPoint(x: p.x, y: isFlipped ? p.y : bounds.height - p.y))
                }
                // A flick released before the drag began: move by what it moved.
                w.setFrameOrigin(NSPoint(x: w.frame.minX + dx, y: w.frame.minY + dy))
                return .done
            }
            if far { return .drag(e) }
        }
        return .drag(down)   // held still: a drag that has not moved yet
    }

    /// Follows the mouse until it is released. Width: 360 pt to the screen's width. Height (grip only): from
    /// the minimum for the text size to the screen's height, top edge fixed. The owner saves the frame at the end.
    private func resize(_ w: NSWindow, _ z: Zone) {
        let start = NSEvent.mouseLocation, f = w.frame
        let vis = w.screen?.visibleFrame ?? NSRect(x: 0, y: 0, width: 10000, height: 10000)
        let minW = min(360, vis.width), maxW = max(minW, vis.width)
        let minH = min(CGFloat(Geometry.minHeight(textSize: textSize())), vis.height), maxH = max(minH, vis.height)
        isResizing = true
        defer { isResizing = false; onResizeEnded() }
        while let e = w.nextEvent(matching: [.leftMouseDragged, .leftMouseUp]) {
            if e.type == .leftMouseUp { break }
            let m = NSEvent.mouseLocation
            let dx = m.x - start.x, dy = m.y - start.y
            var r = f
            switch z {
            case .left:
                r.size.width = min(maxW, max(minW, f.width - dx))
                r.origin.x = f.maxX - r.width
            case .right:
                r.size.width = min(maxW, max(minW, f.width + dx))
            case .grip:
                r.size.width = min(maxW, max(minW, f.width + dx))
                r.size.height = min(maxH, max(minH, f.height - dy))
                r.origin.y = f.maxY - r.height
            case .body: return
            }
            w.setFrame(r, display: true)
        }
    }
}

/// Real blur for the Glass look: shown behind the clear web view, rounded like the page's card.
@MainActor func makeGlassView() -> NSVisualEffectView {
    let v = NSVisualEffectView()
    v.material = .hudWindow
    v.blendingMode = .behindWindow
    v.state = .active
    v.appearance = NSAppearance(named: .darkAqua)
    let radius: CGFloat = 18   // strip.css: Glass --radius
    let mask = NSImage(size: NSSize(width: radius * 2 + 1, height: radius * 2 + 1), flipped: false) { r in
        NSColor.black.setFill()
        NSBezierPath(roundedRect: r, xRadius: radius, yRadius: radius).fill()
        return true
    }
    mask.capInsets = NSEdgeInsets(top: radius, left: radius, bottom: radius, right: radius)
    mask.resizingMode = .stretch
    v.maskImage = mask
    v.isHidden = true
    return v
}

@MainActor final class StripController: NSObject, WKScriptMessageHandler, WKNavigationDelegate {
    let webView: StripWebView
    let container = NSView(frame: .zero)
    let glass = makeGlassView()
    var onMessage: ([String: Any]) -> Void = { _ in }
    var onScript: (String, String) -> Void = { _, _ in }
    var onReadError: (String) -> Void = { _ in }
    private let webRoot: URL?

    override init() {
        let cfg = WKWebViewConfiguration()
        webView = StripWebView(frame: .zero, configuration: cfg)
        webRoot = Bundle.main.resourceURL?.appendingPathComponent("web", isDirectory: true).standardizedFileURL
        super.init()
        cfg.userContentController.add(self, name: "presenter")
        webView.setValue(false, forKey: "drawsBackground")
        webView.navigationDelegate = self
        webView.allowsBackForwardNavigationGestures = false
        webView.allowsLinkPreview = false
        webView.isInspectable = true   // Safari's Web Inspector can attach (Develop menu) for diagnostics
        webView.autoresizingMask = [.width, .height]
        glass.autoresizingMask = [.width, .height]
        container.addSubview(glass)
        container.addSubview(webView)   // above the glass
        webView.onClick = { [weak self] p in self?.send("clickAt", Double(p.x), Double(p.y)) }
    }

    /// Blocks every URL that does not start with file: (about:blank stays allowed). The navigation policy below
    /// does not see subresource loads, so this closes that gap. Compiled before the page is loaded; if it fails
    /// the page is not loaded at all.
    private static let blockRules = """
    [{"trigger":{"url-filter":".*"},"action":{"type":"block"}},
     {"trigger":{"url-filter":"^file:"},"action":{"type":"ignore-previous-rules"}},
     {"trigger":{"url-filter":"^about:blank"},"action":{"type":"ignore-previous-rules"}}]
    """

    func start() {
        guard let root = webRoot else { return }
        WKContentRuleListStore.default().compileContentRuleList(
            forIdentifier: "cueline-no-network", encodedContentRuleList: Self.blockRules) { [weak self] list, error in
            MainActor.assumeIsolated {
                guard let self, let list else {
                    NSLog("Cueline: could not install the network block (\(error?.localizedDescription ?? "unknown")); not loading the page")
                    return
                }
                self.webView.configuration.userContentController.add(list)
                self.webView.loadFileURL(root.appendingPathComponent("strip.html"), allowingReadAccessTo: root)
            }
        }
    }

    private var statusClear: DispatchWorkItem?

    /// The one way to set the strip's status line. Every call cancels a pending timed clear, so a clear can never
    /// wipe a newer status; `clearAfter` schedules clearing this message.
    func setStatus(_ text: String, clearAfter: TimeInterval? = nil) {
        statusClear?.cancel()
        statusClear = nil
        send("setStatus", text)
        guard let t = clearAfter else { return }
        let clear = DispatchWorkItem { [weak self] in self?.send("setStatus", ""); self?.statusClear = nil }
        statusClear = clear
        DispatchQueue.main.asyncAfter(deadline: .now() + t, execute: clear)
    }

    func send(_ fn: String, _ args: Any...) {
        if fn == "setStatus" { dropLog.info("setStatus from Swift: \(String(describing: args.first ?? ""), privacy: .public)") }
        webView.evaluateJavaScript(Bridge.call(fn, args), completionHandler: nil)
    }

    /// Like `send`, but runs `done` after the page has executed the call.
    func send(then done: @escaping @MainActor () -> Void, _ fn: String, _ args: Any...) {
        webView.evaluateJavaScript(Bridge.call(fn, args)) { _, _ in MainActor.assumeIsolated { done() } }
    }

    /// Loads a script into the page and tells the owner what was loaded.
    func load(name: String, text: String) {
        onScript(name, text)
        send("load", name, text)
    }

    /// Open's path: read the file, load it into the page; `onScript` then records it once the page has loaded it.
    func loadScript(_ url: URL) {
        do {
            let f = try ScriptFile.read(url)
            dropLog.info("script read ok name=\(f.name, privacy: .public) chars=\(f.text.count)")
            load(name: f.name, text: f.text)
        } catch {
            dropLog.info("script read failed name=\(url.lastPathComponent, privacy: .public): \(error.localizedDescription, privacy: .public)")
            onReadError(error.localizedDescription)
        }
    }

    static let dropUnreadable = "Could not read the dropped file. Use Open Script in the menu."

    /// The page took a drop (it cannot read the file's bytes itself): read the file named on the drag pasteboard.
    func loadDropped(pageName: String) {
        let urls = NSPasteboard(name: .drag).readObjects(forClasses: [NSURL.self],
                                                         options: [.urlReadingFileURLsOnly: true]) as? [URL] ?? []
        dropLog.info("dropRequest page name=\(pageName, privacy: .public) drag pasteboard files=\(urls.map { $0.lastPathComponent }.joined(separator: " | "), privacy: .public)")
        guard let url = urls.first else {
            dropLog.info("dropRequest: no file URL on the drag pasteboard")
            onReadError(Self.dropUnreadable)
            return
        }
        if !pageName.isEmpty, url.lastPathComponent != pageName {
            dropLog.info("dropRequest: pasteboard file \(url.lastPathComponent, privacy: .public) differs from the page's \(pageName, privacy: .public)")
        }
        loadScript(url)
    }

    func userContentController(_ c: WKUserContentController, didReceive m: WKScriptMessage) {
        if let d = m.body as? [String: Any] { onMessage(d) }
    }

    func webView(_ w: WKWebView, didFinish navigation: WKNavigation!) {
        dropLog.info("page loaded; web view registeredDraggedTypes=\(self.webView.registeredDraggedTypes.map { $0.rawValue }.joined(separator: ","), privacy: .public)")
    }

    func webView(_ w: WKWebView, decidePolicyFor action: WKNavigationAction,
                 decisionHandler: @escaping @MainActor @Sendable (WKNavigationActionPolicy) -> Void) {
        guard let url = action.request.url else { decisionHandler(.cancel); return }
        if url.absoluteString == "about:blank" { decisionHandler(.allow); return }
        if url.isFileURL, let root = webRoot {
            let path = url.standardizedFileURL.path
            if path == root.path || path.hasPrefix(root.path + "/") { decisionHandler(.allow); return }
        }
        decisionHandler(.cancel)
    }
}
