import AppKit
import SodeCore
import SodeKit
import os

@MainActor
final class AppDelegate: NSObject, NSApplicationDelegate {
    private let logger = Logger(subsystem: "io.github.muyuu.sode", category: "app")

    private var statusItem: NSStatusItem?
    private var monitor: ClipboardMonitor?
    private var launcherPanel: LauncherPanelController?
    private var hotKeySetting: HotKeySetting?
    private var settingsWindow: ResidentWindow?
    private var launcherMenuItem: NSMenuItem?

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

        let applications = InstalledApplications()
        // 最初にランチャーを出したときに、もう並べられるようにしておく。
        applications.reload()

        let launcher = Launcher(
            applications: applications, history: history, pasteboard: NSPasteboard.general)
        let launcherPanel = LauncherPanelController(launcher: launcher) { [weak self] action in
            switch action {
            case .openApplication(let application): self?.open(application)
            case .pasteClipboard: self?.pasteToFrontmostApp()
            }
        }
        self.launcherPanel = launcherPanel

        let hotKeySetting = HotKeySetting(
            store: HotKeyStore(storage: UserDefaults.standard),
            systemShortcuts: { SystemShortcuts.enabled() },
            register: { hotKey in try GlobalHotKey(hotKey) { launcherPanel.toggle() } })
        hotKeySetting.onChange = { [weak self] in self?.showHotKeyInMenu() }
        self.hotKeySetting = hotKeySetting

        do {
            try hotKeySetting.activate()
        } catch {
            // ランチャーはメニューからも出せるので、常駐は続ける。設定のウインドウが、効いていないことを伝える。
            logger.error("ホットキーを登録できない: \(String(describing: error), privacy: .public)")
        }

        settingsWindow = ResidentWindow(
            title: "sode の設定",
            content: SettingsView(hotKeySetting: hotKeySetting, layout: CurrentKeyboardLayout()))

        NSApp.mainMenu = makeMainMenu()
        statusItem = makeStatusItem()
        showHotKeyInMenu()
    }

    /// 起動中にもう一度開かれたら、ランチャーを出す。
    func applicationShouldHandleReopen(_ sender: NSApplication, hasVisibleWindows: Bool) -> Bool {
        launcherPanel?.show()

        return false
    }

    @objc private func showLauncher() {
        launcherPanel?.show()
    }

    @objc private func showSettings() {
        settingsWindow?.show()
    }

    /// アプリを起動する。起動済みなら前面に出す。開けないときは、理由を表示する。
    private func open(_ application: Application) {
        NSWorkspace.shared.openApplication(
            at: application.url, configuration: NSWorkspace.OpenConfiguration()
        ) { [weak self] _, error in
            guard let error else { return }

            let reason = error.localizedDescription
            DispatchQueue.main.async {
                self?.showCannotOpen(application, reason: reason)
            }
        }
    }

    /// クリップボードの内容を、前面のアプリに貼り付ける。許可が無いときは、設定へ案内する。
    private func pasteToFrontmostApp() {
        guard PasteKeystroke.isAllowed else {
            // パネルが閉じるのを待たずにモーダルを出すと、閉じる途中のパネルが残って見える。
            DispatchQueue.main.async { PasteKeystroke.showNeedsPermission() }
            return
        }

        // ランチャーは、前面のアプリを前面にしたまま出る。このアプリが前面になっているのは、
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

        let showLauncher = menu.addItem(
            withTitle: "ランチャーを開く", action: #selector(showLauncher), keyEquivalent: "")
        showLauncher.target = self
        launcherMenuItem = showLauncher

        menu.addItem(.separator())
        let showSettings = menu.addItem(
            withTitle: "設定…", action: #selector(showSettings), keyEquivalent: ",")
        showSettings.target = self

        menu.addItem(.separator())
        menu.addItem(
            withTitle: "sode を終了", action: #selector(NSApplication.terminate(_:)),
            keyEquivalent: "q")
        item.menu = menu

        return item
    }

    /// 「ランチャーを開く」のキーの表示を、今のホットキーに合わせる。
    private func showHotKeyInMenu() {
        guard let hotKeySetting, let launcherMenuItem else { return }

        // ここのキーは、メニューが開いている間だけ効く。ホットキーと同じ表示にして、覚えられるようにする。
        // メニューで表せないキーのときは、表示しない。
        let hotKey = hotKeySetting.hotKey
        launcherMenuItem.keyEquivalent =
            hotKey.menuKeyEquivalent(layout: CurrentKeyboardLayout()) ?? ""
        launcherMenuItem.keyEquivalentModifierMask = hotKey.modifiers.eventFlags
    }

    /// Dock に出ないアプリのメニューは画面に出ないが、ウインドウが前面にある間は、キーが効く。
    private func makeMainMenu() -> NSMenu {
        let mainMenu = NSMenu()

        // 先頭の項目は、アプリのメニューとして扱われる。
        mainMenu.addItem(NSMenuItem())

        let windowMenu = NSMenu(title: "ウインドウ")
        windowMenu.addItem(
            withTitle: "閉じる", action: #selector(NSWindow.performClose(_:)), keyEquivalent: "w")
        windowMenu.addItem(
            withTitle: "しまう", action: #selector(NSWindow.performMiniaturize(_:)),
            keyEquivalent: "m")

        let windowItem = NSMenuItem()
        windowItem.submenu = windowMenu
        mainMenu.addItem(windowItem)

        return mainMenu
    }

    private func showCannotOpen(_ application: Application, reason: String) {
        logger.error("アプリを開けない: \(reason, privacy: .public)")

        let alert = NSAlert()
        alert.alertStyle = .warning
        alert.messageText = "「\(application.name)」を開けませんでした"
        alert.informativeText = reason
        alert.addButton(withTitle: "OK")

        NSApp.activate(ignoringOtherApps: true)
        alert.runModal()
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
