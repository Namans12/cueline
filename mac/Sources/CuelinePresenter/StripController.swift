import AppKit
import WebKit
import os
import PresenterCore

let dropLog = Logger(subsystem: "app.cueline.presenter", category: "drop")

private func droppedFile(_ s: NSDraggingInfo) -> URL? {
    s.draggingPasteboard.readObjects(forClasses: [NSURL.self], options: [.urlReadingFileURLsOnly: true])?.first as? URL
}

/// The panel's content view and the one drop target. It does not depend on WebKit: the web view inside it
/// never registers for drags, so AppKit walks up from the web view to here.
@MainActor final class StripContainerView: NSView {
    var onDrop: ((URL) -> Void)?
    override init(frame: NSRect) {
        super.init(frame: frame)
        registerForDraggedTypes([.fileURL])
    }
    required init?(coder: NSCoder) { fatalError() }

    override func draggingEntered(_ sender: NSDraggingInfo) -> NSDragOperation {
        let u = droppedFile(sender)
        dropLog.info("draggingEntered file=\(u?.lastPathComponent ?? "none", privacy: .public)")
        return u == nil ? [] : .copy
    }
    override func draggingUpdated(_ sender: NSDraggingInfo) -> NSDragOperation {
        let u = droppedFile(sender)
        dropLog.debug("draggingUpdated file=\(u?.lastPathComponent ?? "none", privacy: .public)")
        return u == nil ? [] : .copy
    }
    override func draggingExited(_ sender: NSDraggingInfo?) { dropLog.info("draggingExited") }
    override func prepareForDragOperation(_ sender: NSDraggingInfo) -> Bool {
        let ok = droppedFile(sender) != nil
        dropLog.info("prepareForDragOperation ok=\(ok)")
        return ok
    }
    override func performDragOperation(_ sender: NSDraggingInfo) -> Bool {
        guard let u = droppedFile(sender) else { dropLog.info("performDragOperation no file"); return false }
        dropLog.info("performDragOperation file=\(u.lastPathComponent, privacy: .public)")
        onDrop?(u)
        return true
    }
    override func concludeDragOperation(_ sender: NSDraggingInfo?) { dropLog.info("concludeDragOperation") }
}

/// The strip's page view. It takes every mouse event itself (the strip has nothing clickable): a drag
/// moves the panel, and the left, right and bottom edges resize it. It is never a drop target.
@MainActor final class StripWebView: WKWebView {
    private let edge: CGFloat = 8

    override func registerForDraggedTypes(_ types: [NSPasteboard.PasteboardType]) {}   // WebKit must not take drops
    func dropAllDragRegistrations() {
        func strip(_ v: NSView) { v.unregisterDraggedTypes(); v.subviews.forEach(strip) }
        strip(self)
    }
    override func viewDidMoveToWindow() { super.viewDidMoveToWindow(); dropAllDragRegistrations() }

    override func hitTest(_ point: NSPoint) -> NSView? { frame.contains(point) ? self : nil }
    override func acceptsFirstMouse(for event: NSEvent?) -> Bool { true }
    override var mouseDownCanMoveWindow: Bool { false }

    override func updateTrackingAreas() {
        super.updateTrackingAreas()
        for t in trackingAreas where t.owner === self { removeTrackingArea(t) }
        addTrackingArea(NSTrackingArea(rect: .zero, options: [.mouseMoved, .mouseEnteredAndExited, .cursorUpdate, .activeAlways, .inVisibleRect],
                                       owner: self, userInfo: nil))
    }

    /// Zones are tested in window coordinates (no flipped-coordinate conversion).
    private func onSideEdge(_ e: NSEvent) -> Bool? {   // true = left edge, false = right edge, nil = neither
        guard let w = window, let c = w.contentView else { return nil }
        let x = e.locationInWindow.x
        if x <= edge { return true }
        if x >= c.bounds.width - edge { return false }
        return nil
    }
    private func updateCursor(_ event: NSEvent) {
        if onSideEdge(event) != nil { NSCursor.resizeLeftRight.set() } else { NSCursor.arrow.set() }
    }
    override func mouseMoved(with event: NSEvent) { updateCursor(event) }
    override func mouseEntered(with event: NSEvent) { updateCursor(event) }
    override func cursorUpdate(with event: NSEvent) { updateCursor(event) }

    override func mouseDown(with event: NSEvent) {
        guard let w = window else { return }
        if let left = onSideEdge(event) { resizeWidth(w, fromLeft: left) } else { w.performDrag(with: event) }
    }

    private func resizeWidth(_ w: NSWindow, fromLeft: Bool) {
        let start = NSEvent.mouseLocation, f = w.frame
        let maxW = w.screen?.visibleFrame.width ?? 10000
        while let e = w.nextEvent(matching: [.leftMouseDragged, .leftMouseUp]) {
            if e.type == .leftMouseUp { break }
            let dx = NSEvent.mouseLocation.x - start.x
            var r = f
            r.size.width = min(maxW, max(360, fromLeft ? f.width - dx : f.width + dx))
            if fromLeft { r.origin.x = f.maxX - r.size.width }
            w.setFrame(r, display: true)
        }
    }
}

/// A small grip in the bottom-right corner. Dragging it changes the width and, snapped to 2 to 5 visible
/// lines, the height; the top edge stays fixed.
@MainActor final class ResizeGripView: NSView {
    var textSize: () -> Double = { 28 }
    var onVisibleLines: (Int) -> Void = { _ in }

    override init(frame: NSRect) {
        super.init(frame: frame)
        toolTip = "Drag to resize"
    }
    required init?(coder: NSCoder) { fatalError() }

    override func acceptsFirstMouse(for event: NSEvent?) -> Bool { true }
    override var mouseDownCanMoveWindow: Bool { false }

    override func draw(_ dirtyRect: NSRect) {
        NSColor(white: 1, alpha: 0.45).setStroke()
        let path = NSBezierPath()
        path.lineWidth = 1.5
        for d in [5.0, 9.0, 13.0] {
            path.move(to: NSPoint(x: bounds.maxX - 2, y: bounds.minY + d))
            path.line(to: NSPoint(x: bounds.maxX - d, y: bounds.minY + 2))
        }
        path.stroke()
    }

    override func mouseDown(with event: NSEvent) {
        guard let w = window else { return }
        let start = NSEvent.mouseLocation, f0 = w.frame
        let maxW = w.screen?.visibleFrame.width ?? 10000
        var last = -1
        while let e = w.nextEvent(matching: [.leftMouseDragged, .leftMouseUp]) {
            if e.type == .leftMouseUp { break }
            let m = NSEvent.mouseLocation
            let n = Geometry.visibleLines(forHeight: Double(f0.height + (start.y - m.y)), textSize: textSize())
            if n != last { last = n; onVisibleLines(n) }   // resizes the height, top edge fixed
            var r = w.frame
            r.size.width = min(maxW, max(360, f0.width + (m.x - start.x)))
            w.setFrame(r, display: true)
        }
    }
}

@MainActor final class StripController: NSObject, WKScriptMessageHandler, WKNavigationDelegate {
    let webView: StripWebView
    let container = StripContainerView(frame: .zero)
    let grip = ResizeGripView(frame: NSRect(x: 0, y: 0, width: 16, height: 16))
    var onMessage: ([String: Any]) -> Void = { _ in }
    var onScript: (String, String) -> Void = { _, _ in }
    var onDropError: (String) -> Void = { _ in }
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
        webView.autoresizingMask = [.width, .height]
        container.onDrop = { [weak self] url in self?.loadScript(url) }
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
                    NSLog("Cueline Presenter: could not install the network block (\(error?.localizedDescription ?? "unknown")); not loading the page")
                    return
                }
                self.webView.configuration.userContentController.add(list)
                self.webView.loadFileURL(root.appendingPathComponent("strip.html"), allowingReadAccessTo: root)
            }
        }
    }

    func send(_ fn: String, _ args: Any...) {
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

    func loadScript(_ url: URL) {
        do {
            let f = try ScriptFile.read(url)
            dropLog.info("script read ok name=\(f.name, privacy: .public)")
            load(name: f.name, text: f.text)
        } catch {
            dropLog.info("script read failed: \(error.localizedDescription, privacy: .public)")
            onDropError(error.localizedDescription)
        }
    }

    func userContentController(_ c: WKUserContentController, didReceive m: WKScriptMessage) {
        if let d = m.body as? [String: Any] { onMessage(d) }
    }

    func webView(_ w: WKWebView, didFinish navigation: WKNavigation!) {
        webView.dropAllDragRegistrations()
        func registered(_ v: NSView, _ depth: Int = 0) -> [String] {
            (v.registeredDraggedTypes.isEmpty ? [] : ["\(type(of: v)):\(v.registeredDraggedTypes.map { $0.rawValue }.joined(separator: "+"))"])
                + v.subviews.flatMap { registered($0, depth + 1) }
        }
        dropLog.info("registered views under the container: \(registered(self.container).joined(separator: " | "), privacy: .public)")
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
