// macOS 14+. A private, short-lived system WebKit view for one tested exit.
// Input and output use anonymous pipes. No profile, password or subscription is passed here.
import AppKit
import Foundation
import Network
import WebKit

struct Query: Decodable {
    let port: UInt16
    let address: String
    let allowPrompt: Bool
    let remainingMilliseconds: Int
}

struct Reply: Encodable {
    let status: String
    let text: String
}

func finish(_ status: String, _ text: String = "") -> Never {
    if let data = try? JSONEncoder().encode(Reply(status: status, text: text)) {
        FileHandle.standardOutput.write(data)
    }
    exit(0)
}

guard let line = readLine(), line.utf8.count < 512,
      let query = try? JSONDecoder().decode(Query.self, from: Data(line.utf8)),
      query.port != 0,
      (1...3_600_000).contains(query.remainingMilliseconds),
      query.address.isEmpty || IPv4Address(query.address) != nil || IPv6Address(query.address) != nil,
      !query.address.contains("%") else { finish("error") }
let parent = getppid()
let application = NSApplication.shared
application.setActivationPolicy(.accessory)

final class Reader: NSObject, WKNavigationDelegate, NSWindowDelegate {
    let web: WKWebView
    let window: NSWindow
    let start = ProcessInfo.processInfo.systemUptime
    var prompted = false
    var evaluating = false
    var challenge = false
    var retry = false
    var didSeeResult = false
    let deadline: TimeInterval
    var remaining: TimeInterval { deadline - (ProcessInfo.processInfo.systemUptime - start) }
    let target: URL

    let query: Query

    init(query: Query) {
        self.query = query
        deadline = TimeInterval(query.remainingMilliseconds) / 1000.0
        let path = query.address.isEmpty ? "/" : "/ip/" + query.address
        target = URL(string: "https://ping0.cc" + path)!
        let session = WKWebsiteDataStore.nonPersistent()
        var proxy = ProxyConfiguration(socksv5Proxy: .hostPort(
            host: "127.0.0.1", port: NWEndpoint.Port(rawValue: query.port)!))
        // Never fall back to a direct connection if the temporary SOCKS port goes away.
        proxy.allowFailover = false
        session.proxyConfigurations = [proxy]
        let config = WKWebViewConfiguration()
        config.websiteDataStore = session
        config.preferences.javaScriptCanOpenWindowsAutomatically = false
        config.mediaTypesRequiringUserActionForPlayback = .all
        let bounds = NSRect(x: 0, y: 0, width: 910, height: 645)
        window = NSWindow(contentRect: bounds, styleMask: [.titled, .closable, .resizable, .miniaturizable],
                          backing: .buffered, defer: false)
        web = WKWebView(frame: bounds, configuration: config)
        super.init()
        window.isReleasedWhenClosed = false
        window.delegate = self
        window.title = "v2rayN  ·  Ping0 网站验证"
        window.subtitle = "请在 ping0.cc 完成验证。结果会自动填入列表，关闭窗口可跳过。"
        window.contentView = web
        window.center()
        web.navigationDelegate = self
    }

    func loadPage() {
        let seconds = remaining
        guard seconds > 0 else { finish("timeout") }
        web.load(URLRequest(url: target, cachePolicy: .reloadIgnoringLocalCacheData, timeoutInterval: seconds))
    }

    func run() {
        loadPage()
        DispatchQueue.main.asyncAfter(deadline: .now() + max(0, remaining)) {
            finish("timeout")
        }
        Timer.scheduledTimer(withTimeInterval: 0.45, repeats: true) { [weak self] _ in self?.readPage() }
    }

    func windowWillClose(_ notification: Notification) {
        finish("verify")
    }

    func webView(_ webView: WKWebView, decidePolicyFor action: WKNavigationAction,
                 decisionHandler: @escaping (WKNavigationActionPolicy) -> Void) {
        guard let frame = action.targetFrame else { decisionHandler(.cancel); return }
        if frame.isMainFrame {
            guard let url = action.request.url, url.scheme == "https", url.host == "ping0.cc",
                  url.port == nil || url.port == 443 else { decisionHandler(.cancel); return }
        }
        decisionHandler(.allow)
    }

    func webView(_ webView: WKWebView, decidePolicyFor response: WKNavigationResponse,
                 decisionHandler: @escaping (WKNavigationResponsePolicy) -> Void) {
        if response.isForMainFrame, let http = response.response as? HTTPURLResponse {
            if http.statusCode == 429 { decisionHandler(.cancel); finish("limited") }
            if http.statusCode >= 500 { decisionHandler(.cancel); finish("error") }
        }
        decisionHandler(.allow)
    }

    func webView(_ webView: WKWebView, didFailProvisionalNavigation navigation: WKNavigation!,
                 withError error: Error) {
        let reason = (error as NSError).code
        if reason == NSURLErrorCancelled { return }
        if !retry, !challenge, [NSURLErrorNetworkConnectionLost, NSURLErrorCannotConnectToHost,
                                 NSURLErrorSecureConnectionFailed].contains(reason) {
            retry = true
            DispatchQueue.main.asyncAfter(deadline: .now() + 0.8) { [weak self] in
                guard let self else { return }
                self.loadPage()
            }
            return
        }
        finish(reason == NSURLErrorTimedOut ? "timeout" : "error")
    }

    func webViewWebContentProcessDidTerminate(_ webView: WKWebView) { finish("error") }

    // Read rendered labels only. WebKit runs the site normally. Verification, if necessary, is the user's.
    func readPage() {
        if getppid() != parent || getppid() <= 1 { exit(0) }
        let elapsed = ProcessInfo.processInfo.systemUptime - start
        if elapsed >= deadline { finish("timeout") }
        guard !evaluating, let url = web.url, url.host == "ping0.cc", url.scheme == "https" else { return }
        evaluating = true
        let script = #"""
        (() => {
          if (!document.body) return ['',''];
          let text = document.body.innerText.slice(0, 7000);
          const check = !!document.querySelector('iframe[src*="challenges.cloudflare.com"],.cf-turnstile,script[src*="turnstile"],[id*="captcha"]')
                     || /人机验证|安全验证|verify you are human/i.test(text);
          if (/查询过于频繁|请求过于频繁|查询次数已达|Too many requests/i.test(text)) return ['limited',''];
          const title = text.search(/(?:^|[\n\t])\s*IP\s*(?:地址|Address)\s*[：:]?\s*[\da-f.:]+/im);
          if (title >= 0 && /IP\s*(?:类型|Type)|风控值|共享人数|risk\s*(?:score|level)/i.test(text.slice(title))) {
            text = text.slice(title).split(/适用场景|绑定域名|ASN 历史|ASN History|Usage Scenarios/i)[0].slice(0, 4096);
            return ['ok',text];
          }
          return [check ? 'verify' : 'loading',''];
        })()
        """#
        web.evaluateJavaScript(script) { [weak self] output, _ in
            guard let self else { return }
            self.evaluating = false
            guard let pair = output as? [String], pair.count == 2 else { return }
            switch pair[0] {
            case "ok":
                if self.didSeeResult || pair[1].contains("共享人数") {
                    finish("ok", pair[1])
                }
                self.didSeeResult = true
            case "limited":
                finish("limited")
            case "verify":
                self.challenge = true
                // Give the page time to finish loading. A challenge the batch cannot
                // interact with should still be indicated as such in the results.
                if !self.query.allowPrompt, self.remaining <= min(1.5, self.deadline / 3) {
                    finish("verify")
                }
                if self.query.allowPrompt, !self.prompted, elapsed >= min(10, self.deadline / 5) {
                    self.prompted = true
                    self.window.makeKeyAndOrderFront(nil)
                    NSApp.activate(ignoringOtherApps: true)
                }
            default: break
            }
        }
    }
}

let reader = Reader(query: query)
reader.run()
application.run()
