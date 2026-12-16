import AppKit
import ApplicationServices
import Carbon.HIToolbox

/// 前面のアプリに送る、貼り付けのキー操作（⌘V）。
@MainActor
enum PasteKeystroke {
    /// キー操作を送ることを、ユーザーが許可しているか。
    static var isAllowed: Bool {
        AXIsProcessTrusted()
    }

    /// 前面のアプリに ⌘V を送る。`isAllowed` が `false` の間は、送っても届かない。
    static func send() {
        let source = CGEventSource(stateID: .hidSystemState)

        for keyDown in [true, false] {
            let event = CGEvent(
                keyboardEventSource: source, virtualKey: CGKeyCode(kVK_ANSI_V), keyDown: keyDown)
            event?.flags = .maskCommand
            event?.post(tap: .cgSessionEventTap)
        }
    }

    /// 許可が無いことを伝え、許可する設定へ案内する。
    static func showNeedsPermission() {
        let alert = NSAlert()
        alert.messageText = "貼り付けるには、アクセシビリティの許可が要ります"
        alert.informativeText = """
            選んだ項目はクリップボードに入っているので、⌘V で貼り付けられます。

            選ぶだけで貼り付けられるようにするには、「システム設定」の「プライバシーとセキュリティ」>\
            「アクセシビリティ」で sode を許可してください。
            """
        alert.addButton(withTitle: "システム設定を開く")
        alert.addButton(withTitle: "閉じる")

        NSApp.activate(ignoringOtherApps: true)
        guard alert.runModal() == .alertFirstButtonReturn else { return }

        if let url = URL(
            string: "x-apple.systempreferences:com.apple.preference.security?Privacy_Accessibility")
        {
            NSWorkspace.shared.open(url)
        }
    }
}
