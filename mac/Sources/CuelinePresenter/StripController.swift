import AppKit
import WebKit
import PresenterCore

/// The strip's page view. It takes every mouse and drag event itself (the strip has nothing clickable), so
/// dropping a file loads it instead of letting WebKit navigate, and a drag anywhere moves the panel.
@MainActor final class StripWebView: WKWebView {
    var onDrop: ((URL) -> Void)?
    private let edge: CGFloat = 8

    override init(frame: NSRect, configuration: WKWebViewConfiguration) {
        super.init(frame: frame, configuration: configuration)
        registerForDraggedTypes([.fileURL])
    }
    required init?(coder: NSCoder) { fatalError() }

    override func hitTest(_ point: NSPoint) -> NSView? { frame.contains(point) ? self : nil }
    override func acceptsFirstMouse(for event: NSEvent?) -> Bool { true }
    override var mouseDownCanMoveWindow: Bool { false }

    override func mouseDown(with event: NSEvent) {
        guard let w = window else { return }
        let x = convert(event.locationInWindow, from: nil).x
        if x <= edge || x >= bounds.width - edge { resize(w, fromLeft: x <= edge) } else { w.performDrag(with: event) }
    }

    /// Width-only resize from the left or right edge, minimum 360.
    private func resize(_ w: NSWindow, fromLeft: Bool) {
        let start = NSEvent.mouseLocation, f = w.frame
        while let e = w.nextEvent(matching: [.leftMouseDragged, .leftMouseUp]) {
            if e.type == .leftMouseUp { break }
            let dx = NSEvent.mouseLocation.x - start.x
            var r = f
            if fromLeft { r.size.width = max(360, f.width - dx); r.origin.x = f.maxX - r.size.width }
            else { r.size.width = max(360, f.width + dx) }
            w.setFrame(r, display: true)
        }
    }

    private func fileURL(_ s: NSDraggingInfo) -> URL? {
        s.draggingPasteboard.readObjects(forClasses: [NSURL.self], options: [.urlReadingFileURLsOnly: true])?.first as? URL
    }
    override func draggingEntered(_ sender: NSDraggingInfo) -> NSDragOperation { fileURL(sender) == nil ? [] : .copy }
    override func draggingUpdated(_ sender: NSDraggingInfo) -> NSDragOperation { fileURL(sender) == nil ? [] : .copy }
    override func prepareForDragOperation(_ sender: NSDraggingInfo) -> Bool { fileURL(sender) != nil }
    override func performDragOperation(_ sender: NSDraggingInfo) -> Bool {
        guard let u = fileURL(sender) else { return false }
        onDrop?(u)
        return true
    }
    override func draggingExited(_ sender: NSDraggingInfo?) {}
    override func draggingEnded(_ sender: NSDraggingInfo) {}
    override func concludeDragOperation(_ sender: NSDraggingInfo?) {}
}

@MainActor final class StripController: NSObject, WKScriptMessageHandler, WKNavigationDelegate {
    let webView: StripWebView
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
        webView.onDrop = { [weak self] url in self?.loadScript(url) }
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
            load(name: f.name, text: f.text)
        } catch {
            onDropError(error.localizedDescription)
        }
    }

    func userContentController(_ c: WKUserContentController, didReceive m: WKScriptMessage) {
        if let d = m.body as? [String: Any] { onMessage(d) }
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
