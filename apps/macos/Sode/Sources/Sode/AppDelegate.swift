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
    private let systemControl = SystemControl()

    private var snippetManagerView: SnippetManagerView?
    private var snippetsWindow: ResidentWindow?

    /// スニペットを開けなかった理由。開けたときは `nil`。
    private var snippetsFailure: String?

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

        let recorder = HistoryRecorder(history: history)
        let monitor = ClipboardMonitor(pasteboard: NSPasteboard.general) { content in
            recorder.record(content, copiedAt: Date())
        }
        monitor.start()
        self.monitor = monitor

        let applicationFolders = ApplicationFolders(storage: UserDefaults.standard)
        let applications = InstalledApplications {
            InstalledApplications.standardDirectories + applicationFolders.folders
        }
        let launcher = Launcher(
            history: history, snippets: openSnippets(), appUsage: openAppUsage())
        applications.onChange = { [weak applications] in
            guard let applications else { return }
            launcher.setApplications(
                applications: applications.applications.map(\.launcherApplication))
        }
        // 最初にランチャーを出したときに、もう並べられるようにしておく。
        applications.reload()

        let openFolders = OpenFolders(
            storage: UserDefaults.standard,
            defaults: [URL.downloadsDirectory, URL.desktopDirectory, URL.documentsDirectory])
        openFolders.onChange = { [weak openFolders] in
            guard let openFolders else { return }
            launcher.setFolders(folders: openFolders.launcherFolders)
        }
        launcher.setFolders(folders: openFolders.launcherFolders)

        let launcherPanel = LauncherPanelController(
            launcher: launcher, applications: applications, history: history,
            onFinish: { [weak self] action in
                switch action {
                case .openApplication(let application): self?.open(application)
                case .openFolder(let folder): self?.open(folder)
                case .pasteClipboard: self?.pasteToFrontmostApp()
                case .openSnippetManager: self?.showSnippets()
                case .perform(let command): self?.perform(command)
                // 候補を渡すプラグインがまだ無いので、来ない。
                case .run: break
                }
            },
            onOpenSettings: { [weak self] in self?.showSettings() })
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
            sidebarAndDetail: SettingsViewController { pane in
                switch pane {
                case .general:
                    [
                        HotKeySettingView(
                            hotKeySetting: hotKeySetting, layout: CurrentKeyboardLayout()),
                        LaunchAtLoginView(launchAtLogin: LaunchAtLogin(item: MainAppLoginItem())),
                    ]
                case .applications:
                    [
                        ApplicationFoldersView(
                            folders: applicationFolders, applications: applications)
                    ]
                case .folders:
                    [OpenFoldersView(folders: openFolders)]
                }
            })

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

    @objc private func showSnippets() {
        guard let snippetsWindow else {
            showCannotOpenSnippets()
            return
        }

        snippetsWindow.show()
    }

    /// 保存できない変更が管理のウインドウに残っているときは、終了をやめて、そのウインドウを出す。
    func applicationShouldTerminate(_ sender: NSApplication) -> NSApplication.TerminateReply {
        guard let snippetManagerView, !snippetManagerView.finishEditing() else {
            return .terminateNow
        }

        snippetsWindow?.show()
        return .terminateCancel
    }

    /// スニペットを開いて、管理のウインドウを作る。開けなかったら `nil` を返す。
    ///
    /// 開けないときも、常駐は続ける。履歴の記録と貼り付けは、スニペットが無くても働く。
    /// 理由は、スニペットを使おうとしたときに伝える。
    private func openSnippets() -> Snippets? {
        let path = Self.snippetsPath

        let snippets: Snippets
        do {
            snippets = try Snippets.open(path: path)
        } catch {
            logger.error("スニペットを開けない: \(String(describing: error), privacy: .public)")
            snippetsFailure = "\(path)\n\n\(Self.reason(error))"
            return nil
        }

        let view = SnippetManagerView(manager: SnippetManager(snippets: snippets))
        let window = ResidentWindow(
            title: "スニペット", content: view, resizableFrom: NSSize(width: 720, height: 460))
        window.shouldClose = { view.finishEditing() }

        snippetManagerView = view
        snippetsWindow = window

        return snippets
    }

    /// アプリを開いた記録を開く。開けなかったら `nil` を返す。
    ///
    /// 無くても、アプリは名前で並んで開ける。使う人が困ることは無いので、知らせない。
    private func openAppUsage() -> AppUsage? {
        do {
            return try AppUsage.open(path: Self.storagePath(named: "usage.db"))
        } catch {
            logger.error("アプリを開いた記録を開けない: \(String(describing: error), privacy: .public)")
            return nil
        }
    }

    /// アプリを起動する。起動済みなら前面に出す。開けないときは、理由を表示する。
    private func open(_ application: LauncherApplication) {
        NSWorkspace.shared.openApplication(
            at: URL(filePath: application.id), configuration: NSWorkspace.OpenConfiguration()
        ) { [weak self] _, error in
            guard let error else { return }

            let reason = error.localizedDescription
            DispatchQueue.main.async {
                self?.showCannotOpen(application, reason: reason)
            }
        }
    }

    /// フォルダを Finder で開く。開けないときは、理由を表示する。
    private func open(_ folder: LauncherFolder) {
        do {
            try FolderOpener.open(URL(filePath: folder.path, directoryHint: .isDirectory))
        } catch {
            logger.error("フォルダを開けない: \(String(describing: error), privacy: .public)")

            let alert = NSAlert()
            alert.alertStyle = .warning
            alert.messageText = "「\(folder.name)」を開けませんでした"
            alert.informativeText = "\(folder.path)\n\n\(String(describing: error))"
            alert.addButton(withTitle: "OK")

            NSApp.activate(ignoringOtherApps: true)
            alert.runModal()
        }
    }

    /// OS の操作を行う。行えないときは、理由を表示する。
    private func perform(_ command: SystemCommand) {
        do {
            try systemControl.perform(command)
        } catch {
            logger.error(
                "\(command.name, privacy: .public)を行えない: \(String(describing: error), privacy: .public)"
            )

            let alert = NSAlert()
            alert.alertStyle = .warning
            alert.messageText = "「\(command.name)」を行えませんでした"
            alert.informativeText = String(describing: error)
            alert.addButton(withTitle: "OK")

            NSApp.activate(ignoringOtherApps: true)
            alert.runModal()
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

    private static var historyPath: String { storagePath(named: "history.db") }

    private static var snippetsPath: String { storagePath(named: "snippets.db") }

    private static func storagePath(named name: String) -> String {
        URL.applicationSupportDirectory
            .appending(path: "sode", directoryHint: .isDirectory)
            .appending(path: name, directoryHint: .notDirectory)
            .path(percentEncoded: false)
    }

    private func makeStatusItem() -> NSStatusItem {
        let item = NSStatusBar.system.statusItem(withLength: NSStatusItem.squareLength)
        // バンドルの Resources にある。色は付けず、メニューバーの明るさに合わせて OS が塗る。
        let image = NSImage(named: "StatusIcon")
        image?.isTemplate = true
        image?.accessibilityDescription = "sode"
        item.button?.image = image

        let menu = NSMenu()

        let showLauncher = menu.addItem(
            withTitle: "ランチャーを開く", action: #selector(showLauncher), keyEquivalent: "")
        showLauncher.target = self
        launcherMenuItem = showLauncher

        menu.addItem(.separator())
        let showSnippets = menu.addItem(
            withTitle: "スニペット…", action: #selector(showSnippets), keyEquivalent: "")
        showSnippets.target = self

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

        // 入力欄での取り消しやコピーと貼り付けは、メニューの項目のキーとして届く。
        let editMenu = NSMenu(title: "編集")
        editMenu.addItem(withTitle: "取り消す", action: Selector(("undo:")), keyEquivalent: "z")
        editMenu.addItem(withTitle: "やり直す", action: Selector(("redo:")), keyEquivalent: "Z")
        editMenu.addItem(.separator())
        editMenu.addItem(
            withTitle: "カット", action: #selector(NSText.cut(_:)), keyEquivalent: "x")
        editMenu.addItem(
            withTitle: "コピー", action: #selector(NSText.copy(_:)), keyEquivalent: "c")
        editMenu.addItem(
            withTitle: "ペースト", action: #selector(NSText.paste(_:)), keyEquivalent: "v")
        editMenu.addItem(
            withTitle: "すべてを選択", action: #selector(NSText.selectAll(_:)), keyEquivalent: "a")

        let editItem = NSMenuItem()
        editItem.submenu = editMenu
        mainMenu.addItem(editItem)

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

    private func showCannotOpen(_ application: LauncherApplication, reason: String) {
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
        let alert = NSAlert()
        alert.alertStyle = .critical
        alert.messageText = "履歴を開けないため、sode を終了します"
        alert.informativeText = "\(path)\n\n\(Self.reason(error))"
        alert.addButton(withTitle: "終了")

        NSApp.activate(ignoringOtherApps: true)
        alert.runModal()
    }

    private func showCannotOpenSnippets() {
        let alert = NSAlert()
        alert.alertStyle = .warning
        alert.messageText = "スニペットを開けませんでした"
        alert.informativeText =
            "\(snippetsFailure ?? "")\n\nファイルを直してから、sode を起動し直してください。履歴は、このまま使えます。"
        alert.addButton(withTitle: "OK")

        NSApp.activate(ignoringOtherApps: true)
        alert.runModal()
    }

    /// 保存先を開けなかった理由の、見せるための説明。
    private static func reason(_ error: any Error) -> String {
        switch error {
        case HistoryError.StorageCorrupted(let message),
            SnippetError.StorageCorrupted(let message):
            "ファイルの内容が壊れているか、この版の sode では扱えない形式です。\n\(message)"
        case HistoryError.StorageUnavailable(let message),
            SnippetError.StorageUnavailable(let message):
            "ファイルを開けないか、読めません。\n\(message)"
        default:
            String(describing: error)
        }
    }
}
