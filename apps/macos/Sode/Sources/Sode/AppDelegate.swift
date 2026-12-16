import AppKit
import SodeCore
import SodeKit
import os

@MainActor
final class AppDelegate: NSObject, NSApplicationDelegate {
    private let logger = Logger(subsystem: "io.github.muyuu.sode", category: "history")

    private var statusItem: NSStatusItem?
    private var monitor: ClipboardMonitor?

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

        statusItem = makeStatusItem()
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
