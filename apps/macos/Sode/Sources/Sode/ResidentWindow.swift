import AppKit

/// メニューバーから開く、普通のウインドウ。閉じても、アプリは常駐したままになる。
@MainActor
final class ResidentWindow: NSObject {
    private let window: NSWindow

    /// 閉じようとしたときに呼ばれ、閉じてよいかを返す。入れていなければ、いつでも閉じる。
    var shouldClose: (() -> Bool)?

    /// ウインドウの大きさは、`content` のレイアウトが決める。
    ///
    /// `resizableFrom` を渡すと、その大きさで出して、大きさを変えられるようにする。
    /// `content` のレイアウトが収まる大きさより小さくはならない。
    init(title: String, content: NSView, resizableFrom initialSize: NSSize? = nil) {
        var styleMask: NSWindow.StyleMask = [.titled, .closable, .miniaturizable]
        if initialSize != nil {
            styleMask.insert(.resizable)
        }

        window = NSWindow(
            contentRect: .zero, styleMask: styleMask, backing: .buffered, defer: true)

        super.init()

        window.title = title
        window.contentView = content
        window.setContentSize(initialSize ?? content.fittingSize)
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
    func windowShouldClose(_ sender: NSWindow) -> Bool {
        shouldClose?() ?? true
    }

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
