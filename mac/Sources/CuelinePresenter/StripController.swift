import AppKit
import WebKit
import PresenterCore

/// Transparent view above the web view that accepts dropped script files.
@MainActor final class DropView: NSView {
    var onDrop: ((URL) -> Void)?
    override init(frame: NSRect) {
        super.init(frame: frame)
        registerForDraggedTypes([.fileURL])
    }
    required init?(coder: NSCoder) { fatalError() }
    override func hitTest(_ point: NSPoint) -> NSView? { nil }  // clicks and drags pass through
    private func fileURL(_ s: NSDraggingInfo) -> URL? {
        s.draggingPasteboard.readObjects(forClasses: [NSURL.self], options: [.urlReadingFileURLsOnly: true])?.first as? URL
    }
    override func draggingEntered(_ sender: NSDraggingInfo) -> NSDragOperation { fileURL(sender) == nil ? [] : .copy }
    override func performDragOperation(_ sender: NSDraggingInfo) -> Bool {
        guard let u = fileURL(sender) else { return false }
        onDrop?(u)
        return true
    }
}

@MainActor final class StripController: NSObject, WKScriptMessageHandler, WKNavigationDelegate {
    let webView: WKWebView
    let dropView = DropView(frame: .zero)
    var onMessage: ([String: Any]) -> Void = { _ in }
    var onScript: (String, String) -> Void = { _, _ in }
    var onDropError: (String) -> Void = { _ in }
    private let webRoot: URL?

    override init() {
        let cfg = WKWebViewConfiguration()
        webView = WKWebView(frame: .zero, configuration: cfg)
        webRoot = Bundle.main.resourceURL?.appendingPathComponent("web", isDirectory: true).standardizedFileURL
        super.init()
        cfg.userContentController.add(self, name: "presenter")
        webView.setValue(false, forKey: "drawsBackground")
        webView.navigationDelegate = self
        webView.allowsBackForwardNavigationGestures = false
        webView.allowsLinkPreview = false
        webView.autoresizingMask = [.width, .height]
        dropView.autoresizingMask = [.width, .height]
        dropView.onDrop = { [weak self] url in self?.loadScript(url) }
    }

    func start() {
        guard let root = webRoot else { return }
        webView.loadFileURL(root.appendingPathComponent("strip.html"), allowingReadAccessTo: root)
    }

    func send(_ fn: String, _ args: Any...) {
        webView.evaluateJavaScript(Bridge.call(fn, args), completionHandler: nil)
    }

    func loadScript(_ url: URL) {
        do {
            let f = try ScriptFile.read(url)
            onScript(f.name, f.text)
            send("load", f.name, f.text)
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
