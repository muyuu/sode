import AppKit

/// メニューバーから開く、普通のウインドウ。閉じても、アプリは常駐したままになる。
@MainActor
final class ResidentWindow: NSObject {
    private let window: NSWindow

    /// ウインドウの大きさは、`content` のレイアウトが決める。
    init(title: String, content: NSView) {
        window = NSWindow(
            contentRect: .zero, styleMask: [.titled, .closable, .miniaturizable],
            backing: .buffered, defer: true)

        super.init()

        window.title = title
        window.contentView = content
        window.setContentSize(content.fittingSize)
        window.center()

        // 閉じた後も、同じウインドウを出し直す。
        window.isReleasedWhenClosed = false
        window.delegate = self
    }

    /// 前面に出して、キー入力を受ける。もう出ているときも、前面に出す。
    func show() {
        // Dock に出ないアプリは、ウインドウを出すだけでは前面にならない。
        NSApp.activate(ignoringOtherApps: true)
        window.makeKeyAndOrderFront(nil)
    }
}

extension ResidentWindow: NSWindowDelegate {
    func windowWillClose(_ notification: Notification) {
        let hasOtherWindow = NSApp.windows.contains {
            $0 !== window && $0.isVisible && $0.canBecomeMain
        }
        guard !hasOtherWindow else { return }

        // ウインドウが無くなっても、このアプリは前面のまま残り、キー入力がどこにも届かなくなる。
        // 隠れると、直前のアプリが前面に戻る。
        DispatchQueue.main.async { NSApp.hide(nil) }
    }
}
