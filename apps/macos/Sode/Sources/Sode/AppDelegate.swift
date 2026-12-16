import AppKit
import Carbon.HIToolbox
import SodeCore
import SodeKit
import os

@MainActor
final class AppDelegate: NSObject, NSApplicationDelegate {
    private let logger = Logger(subsystem: "io.github.muyuu.sode", category: "history")

    private var statusItem: NSStatusItem?
    private var monitor: ClipboardMonitor?
    private var historyPanel: HistoryPanelController?
    private var hotKey: GlobalHotKey?

    func applicationDidFinishLaunching(_ notification: Notification) {
        let path = Self.historyPath

        let history: History
        do {
            history = try History.open(path: path)
        } catch {
            // 記録できないまま常駐すると、動いているように見えて何も残らない。
            // 保存先には手を加えず、理由を伝えて終わる。
            showCannotOpenHistory(at: path, error: error)
            NSApp.terminate(nil)
            return
        }

        let monitor = ClipboardMonitor(pasteboard: NSPasteboard.general) { [logger] text in
            do {
                try history.add(text: text, copiedAt: Date())
            } catch {
                logger.error("履歴に追加できない: \(String(describing: error), privacy: .public)")
            }
        }
        monitor.start()
        self.monitor = monitor

        let picker = HistoryPicker(history: history, pasteboard: NSPasteboard.general)
        let historyPanel = HistoryPanelController(picker: picker) { [weak self] in
            self?.pasteToFrontmostApp()
        }
        self.historyPanel = historyPanel

        do {
            hotKey = try GlobalHotKey(keyCode: kVK_ANSI_V, modifiers: cmdKey | shiftKey) {
                historyPanel.toggle()
            }
        } catch {
            // 一覧はメニューからも開けるので、常駐は続ける。
            logger.error("ホットキーを登録できない: \(String(describing: error), privacy: .public)")
        }

        statusItem = makeStatusItem()
    }

    /// 起動中にもう一度開かれたら、一覧を出す。
    func applicationShouldHandleReopen(_ sender: NSApplication, hasVisibleWindows: Bool) -> Bool {
        historyPanel?.show()

        return false
    }

    @objc private func showHistory() {
        historyPanel?.show()
    }

    /// クリップボードの内容を、前面のアプリに貼り付ける。許可が無いときは、設定へ案内する。
    private func pasteToFrontmostApp() {
        guard PasteKeystroke.isAllowed else {
            // パネルが閉じるのを待たずにモーダルを出すと、閉じる途中のパネルが残って見える。
            DispatchQueue.main.async { PasteKeystroke.showNeedsPermission() }
            return
        }

        // 一覧は、前面のアプリを前面にしたまま出る。このアプリが前面になっているのは、
        // もう一度開かれたときや、案内を出した後。隠れると、直前のアプリが前面に戻る。
        if NSApp.isActive {
            NSApp.hide(nil)
        }

        // キー入力の先が前面のアプリのウインドウに戻る前に送ると、貼り付けが届かない。
        DispatchQueue.main.asyncAfter(deadline: .now() + 0.1) {
            PasteKeystroke.send()
        }
    }

    private static var historyPath: String {
        URL.applicationSupportDirectory
            .appending(path: "sode", directoryHint: .isDirectory)
            .appending(path: "history.db", directoryHint: .notDirectory)
            .path(percentEncoded: false)
    }

    private func makeStatusItem() -> NSStatusItem {
        let item = NSStatusBar.system.statusItem(withLength: NSStatusItem.squareLength)
        item.button?.image = NSImage(
            systemSymbolName: "doc.on.clipboard", accessibilityDescription: "sode")

        let menu = NSMenu()

        // ここのキーは、メニューが開いている間だけ効く。ホットキーと同じ表示にして、覚えられるようにする。
        let showHistory = menu.addItem(
            withTitle: "履歴を開く", action: #selector(showHistory), keyEquivalent: "v")
        showHistory.keyEquivalentModifierMask = [.command, .shift]
        showHistory.target = self

        menu.addItem(.separator())
        menu.addItem(
            withTitle: "sode を終了", action: #selector(NSApplication.terminate(_:)),
            keyEquivalent: "q")
        item.menu = menu

        return item
    }

    private func showCannotOpenHistory(at path: String, error: any Error) {
        let reason =
            switch error {
            case HistoryError.StorageCorrupted(let message):
                "ファイルの内容が壊れているか、この版の sode では扱えない形式です。\n\(message)"
            case HistoryError.StorageUnavailable(let message):
                "ファイルを開けないか、読めません。\n\(message)"
            default:
                String(describing: error)
            }

        let alert = NSAlert()
        alert.alertStyle = .critical
        alert.messageText = "履歴を開けないため、sode を終了します"
        alert.informativeText = "\(path)\n\n\(reason)"
        alert.addButton(withTitle: "終了")

        NSApp.activate(ignoringOtherApps: true)
        alert.runModal()
    }
}
