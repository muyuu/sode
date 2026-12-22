import AppKit
import SodeCore
import SodeKit

/// ランチャーのパネル。入力欄と、今の状態の一覧を出す。
@MainActor
final class LauncherPanelController: NSObject {
    private let launcher: Launcher
    private let plugins: PluginRegistry
    private let thumbnails: ImageThumbnails
    private let onFinish: (LauncherAction) -> Void
    private let onOpenSettings: () -> Void

    /// 最後に描いた `launcher` の状態。
    private var state: LauncherState

    private let panel = LauncherPanel(
        contentRect: NSRect(x: 0, y: 0, width: 600, height: 400),
        styleMask: [.borderless, .nonactivatingPanel], backing: .buffered, defer: true)
    private let modeBadge = Badge(style: .accent)
    private let searchField = NSTextField()
    private let tableView = NSTableView()
    private let keyColumn = NSTableColumn(identifier: NSUserInterfaceItemIdentifier("key"))
    private let rowColumn = NSTableColumn(identifier: NSUserInterfaceItemIdentifier("row"))
    private let emptyLabel = NSTextField(wrappingLabelWithString: "")

    private let noticeLabel = NSTextField(labelWithString: "")
    private var noticeRow: NSStackView?
    private var constraintsWithNotice: [NSLayoutConstraint] = []
    private var constraintsWithoutNotice: [NSLayoutConstraint] = []

    private var outsideClickMonitor: Any?
    private let asciiInput = ASCIIInput()

    /// 出すたびに、その前に `plugins` に伝える。
    ///
    /// 履歴の画像の項目には、`history` から読んだ縮小した画像を見せる。
    ///
    /// `onFinish` は、確定したものがパネルを閉じて行うことを伴うときに、パネルが閉じた後に呼ばれる。
    ///
    /// `onOpenSettings` は、⌘, が押されたときに、パネルが閉じた後に呼ばれる。
    init(
        launcher: Launcher, plugins: PluginRegistry, history: History,
        onFinish: @escaping (LauncherAction) -> Void, onOpenSettings: @escaping () -> Void
    ) {
        self.launcher = launcher
        self.plugins = plugins
        self.thumbnails = ImageThumbnails(
            history: history, fittingPixels: ImageCellView.thumbnailPixels)
        self.onFinish = onFinish
        self.onOpenSettings = onOpenSettings
        self.state = launcher.state()

        super.init()

        setUpPanel()
        setUpContent()

        thumbnails.onLoad = { [weak self] id in self?.showLoadedThumbnail(of: id) }
    }

    /// 閉じていれば出し、出ていれば何もせずに閉じる。
    func toggle() {
        if panel.isVisible {
            close()
        } else {
            show()
        }
    }

    /// 最初の状態で出す。前面のアプリは前面のままにする。
    func show() {
        plugins.launcherWillOpen()
        launcher.open()
        searchField.stringValue = launcher.state().query
        render()

        // 設定のウインドウを閉じた後や、貼り付けた後は、アプリが隠れていることがある。
        if NSApp.isHidden {
            NSApp.unhideWithoutActivation()
        }

        placeOnScreenWithPointer()
        asciiInput.begin()
        panel.makeKeyAndOrderFront(nil)
        panel.makeFirstResponder(searchField)

        // 前回の入力が残っているときは、打つと全体が置き換わるようにする。
        searchField.selectText(nil)

        // メニューバーなど、クリックしてもキーウインドウが変わらない場所では
        // windowDidResignKey が来ない。
        if outsideClickMonitor == nil {
            outsideClickMonitor = NSEvent.addGlobalMonitorForEvents(
                matching: [.leftMouseDown, .rightMouseDown, .otherMouseDown]
            ) { [weak self] _ in
                MainActor.assumeIsolated { self?.close() }
            }
        }
    }

    /// 何もせずに閉じる。閉じているときは何も起きない。
    func close() {
        if let outsideClickMonitor {
            NSEvent.removeMonitor(outsideClickMonitor)
            self.outsideClickMonitor = nil
        }

        thumbnails.load([])

        guard panel.isVisible else { return }

        // 日本語の入力ソースは、選んだ後にキーウインドウが変わるまで、実際の入力に効かないことがある。
        asciiInput.end()
        panel.orderOut(nil)
    }

    private func confirm() {
        switch launcher.confirm(writingTo: NSPasteboard.general) {
        case .nothing, .writeClipboard:
            render()

        case .enteredMode:
            searchField.stringValue = ""
            render()

        case .finished(let action):
            close()
            if let action {
                onFinish(action)
            }
        }
    }

    private func openSettings() {
        close()
        onOpenSettings()
    }

    private func setUpPanel() {
        panel.delegate = self
        panel.onOpenSettings = { [weak self] in self?.openSettings() }
        panel.onRowKey = { [weak self] index in self?.confirmRow(at: index) }

        panel.level = .floating
        panel.collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary]

        // このアプリは前面にならないまま、パネルを出す。
        panel.hidesOnDeactivate = false

        panel.isOpaque = false
        panel.backgroundColor = .clear
        panel.hasShadow = true
        panel.isMovableByWindowBackground = true
        panel.animationBehavior = .none
    }

    private func setUpContent() {
        let background = NSVisualEffectView()
        background.material = .menu
        background.state = .active
        background.wantsLayer = true
        background.layer?.cornerRadius = 12
        background.layer?.masksToBounds = true
        panel.contentView = background

        searchField.font = .systemFont(ofSize: 18)
        searchField.isBordered = false
        searchField.drawsBackground = false
        searchField.focusRingType = .none
        searchField.usesSingleLineMode = true
        searchField.lineBreakMode = .byTruncatingTail
        searchField.delegate = self

        modeBadge.setContentHuggingPriority(.required, for: .horizontal)
        modeBadge.setContentCompressionResistancePriority(.required, for: .horizontal)

        // 隠した印の分は、入力欄が詰めて使う。
        let inputRow = NSStackView(views: [modeBadge, searchField])
        inputRow.orientation = .horizontal
        inputRow.alignment = .centerY
        inputRow.spacing = 10

        let separator = NSBox()
        separator.boxType = .separator

        keyColumn.width = RowKeyCellView.width
        keyColumn.resizingMask = []
        rowColumn.resizingMask = .autoresizingMask
        tableView.addTableColumn(keyColumn)
        tableView.addTableColumn(rowColumn)
        tableView.intercellSpacing.width = 0
        tableView.headerView = nil
        tableView.style = .inset
        tableView.rowHeight = 30
        tableView.backgroundColor = .clear
        tableView.allowsEmptySelection = true
        tableView.allowsMultipleSelection = false
        // 入力は常に入力欄で受ける。一覧にフォーカスが移ると、打った文字で絞り込めなくなる。
        tableView.refusesFirstResponder = true
        tableView.dataSource = self
        tableView.delegate = self
        tableView.target = self
        tableView.action = #selector(rowClicked)

        let scrollView = NSScrollView()
        scrollView.documentView = tableView
        scrollView.hasVerticalScroller = true
        scrollView.drawsBackground = false

        scrollView.contentView.postsBoundsChangedNotifications = true
        NotificationCenter.default.addObserver(
            self, selector: #selector(listScrolled),
            name: NSView.boundsDidChangeNotification, object: scrollView.contentView)

        emptyLabel.alignment = .center
        emptyLabel.textColor = .secondaryLabelColor
        emptyLabel.font = .systemFont(ofSize: 14)

        let noticeIcon = NSImageView()
        noticeIcon.image = NSImage(
            systemSymbolName: "exclamationmark.triangle.fill", accessibilityDescription: "注意")
        noticeIcon.contentTintColor = .systemOrange
        noticeIcon.setContentHuggingPriority(.required, for: .horizontal)

        noticeLabel.font = .systemFont(ofSize: 12)
        noticeLabel.lineBreakMode = .byTruncatingMiddle
        noticeLabel.setContentCompressionResistancePriority(.defaultLow, for: .horizontal)

        let noticeRow = NSStackView(views: [noticeIcon, noticeLabel])
        noticeRow.orientation = .horizontal
        noticeRow.alignment = .centerY
        noticeRow.spacing = 6
        noticeRow.isHidden = true
        self.noticeRow = noticeRow

        for view in [inputRow, separator, scrollView, emptyLabel, noticeRow] {
            view.translatesAutoresizingMaskIntoConstraints = false
            background.addSubview(view)
        }
        NSLayoutConstraint.activate([
            inputRow.topAnchor.constraint(equalTo: background.topAnchor, constant: 14),
            inputRow.leadingAnchor.constraint(equalTo: background.leadingAnchor, constant: 18),
            inputRow.trailingAnchor.constraint(equalTo: background.trailingAnchor, constant: -18),

            separator.topAnchor.constraint(equalTo: inputRow.bottomAnchor, constant: 12),
            separator.leadingAnchor.constraint(equalTo: background.leadingAnchor),
            separator.trailingAnchor.constraint(equalTo: background.trailingAnchor),

            scrollView.topAnchor.constraint(equalTo: separator.bottomAnchor, constant: 6),
            scrollView.leadingAnchor.constraint(equalTo: background.leadingAnchor),
            scrollView.trailingAnchor.constraint(equalTo: background.trailingAnchor),

            noticeRow.leadingAnchor.constraint(equalTo: background.leadingAnchor, constant: 18),
            noticeRow.trailingAnchor.constraint(
                lessThanOrEqualTo: background.trailingAnchor, constant: -18),
            noticeRow.bottomAnchor.constraint(equalTo: background.bottomAnchor, constant: -10),

            emptyLabel.centerYAnchor.constraint(equalTo: scrollView.centerYAnchor),
            emptyLabel.leadingAnchor.constraint(equalTo: background.leadingAnchor, constant: 24),
            emptyLabel.trailingAnchor.constraint(equalTo: background.trailingAnchor, constant: -24),
        ])

        constraintsWithNotice = [
            scrollView.bottomAnchor.constraint(equalTo: noticeRow.topAnchor, constant: -8)
        ]
        constraintsWithoutNotice = [
            scrollView.bottomAnchor.constraint(equalTo: background.bottomAnchor, constant: -6)
        ]
        NSLayoutConstraint.activate(constraintsWithoutNotice)
    }

    /// 状態の印、一覧、空の表示、確定できない理由を、`launcher` の今の状態に合わせる。
    private func render() {
        state = launcher.state()
        let mode = state.mode

        modeBadge.text = Self.title(of: mode)
        modeBadge.isHidden = mode == .root
        searchField.placeholderString =
            switch mode {
            case .root: "アプリの名前、キーワード、または式"
            case .history: "履歴を検索（空のときに ⌫ で戻る）"
            case .snippets: "スニペットを検索（空のときに ⌫ で戻る）"
            }

        showNotice(state.confirmationFailure.map(Self.message))

        tableView.reloadData()

        // 一覧の高さと行の位置が決まってからでないと、選んだ行を見える位置まで動かせず、
        // 見えている行も分からない。
        panel.contentView?.layoutSubtreeIfNeeded()

        if let selectedIndex = state.selectedIndex.map(Int.init) {
            tableView.selectRowIndexes([selectedIndex], byExtendingSelection: false)
            tableView.scrollRowToVisible(selectedIndex)
        }

        emptyLabel.stringValue =
            switch (mode, state.emptyReason) {
            case (_, nil): ""
            case (.root, _): "一致するアプリはありません"
            case (.history, .noItems): "履歴はまだありません\nコピーすると、ここに並びます"
            case (.history, _): "一致する項目はありません"
            case (.snippets, .unavailable):
                "スニペットを開けませんでした\nメニューバーの「スニペット…」を選ぶと、理由が出ます"
            case (.snippets, _): "一致するスニペットはありません"
            }
        emptyLabel.isHidden = state.emptyReason == nil

        loadVisibleThumbnails()
    }

    /// 一覧の下に `message` を出す。`nil` のときは、出ているものを消す。
    private func showNotice(_ message: String?) {
        guard message != nil || noticeRow?.isHidden == false else { return }

        noticeLabel.stringValue = message ?? ""
        noticeRow?.isHidden = message == nil

        NSLayoutConstraint.deactivate(
            message == nil ? constraintsWithNotice : constraintsWithoutNotice)
        NSLayoutConstraint.activate(
            message == nil ? constraintsWithoutNotice : constraintsWithNotice)
    }

    private static func message(of failure: LauncherConfirmationFailure) -> String {
        switch failure {
        case .imageUnreadable:
            return "画像を読めないため、貼り付けられません"

        case .filesNotFound(let missing, let total):
            let name = FilesSummary(of: Array(missing.prefix(1))).line
            if total == 1 {
                return "「\(name)」が見つからないため、貼り付けられません"
            }

            let names = missing.count == 1 ? "「\(name)」" : "「\(name)」など"
            return "\(total) 件のうち \(missing.count) 件（\(names)）が見つからないため、貼り付けられません"
        }
    }

    @objc private func listScrolled() {
        loadVisibleThumbnails()
    }

    private func loadVisibleThumbnails() {
        guard state.mode == .history,
            let visible = Range(tableView.rows(in: tableView.visibleRect))
        else {
            thumbnails.load([])
            return
        }

        let rows = state.rows[visible.clamped(to: state.rows.indices)]
        thumbnails.load(
            rows.compactMap { row in
                guard case .historyEntry(let entry) = row, case .image = entry.content else {
                    return nil
                }
                return entry.id
            })
    }

    private func showLoadedThumbnail(of id: EntryId) {
        let column = tableView.column(withIdentifier: rowColumn.identifier)
        tableView.enumerateAvailableRowViews { rowView, _ in
            guard let cell = rowView.view(atColumn: column) as? ImageCellView, cell.entryID == id
            else { return }

            cell.showThumbnail(thumbnails.thumbnail(for: id))
        }
    }

    /// 状態の印と、その状態に入るキーワードの行に出す名前。
    private static func title(of mode: LauncherMode) -> String {
        switch mode {
        case .root: ""
        case .history: "クリップボード履歴"
        case .snippets: "スニペット"
        }
    }

    private func placeOnScreenWithPointer() {
        let pointer = NSEvent.mouseLocation
        let screen =
            NSScreen.screens.first { NSMouseInRect(pointer, $0.frame, false) } ?? NSScreen.main
        guard let area = screen?.visibleFrame else { return }

        let size = panel.frame.size
        let origin = NSPoint(
            x: area.midX - size.width / 2,
            y: area.minY + (area.height - size.height) * 0.65)
        panel.setFrameOrigin(origin)
    }

    @objc private func rowClicked() {
        confirmRow(at: tableView.clickedRow)
    }

    /// `index` の位置の行を選んで確定する。行が無いときは何もしない。
    private func confirmRow(at index: Int) {
        guard state.rows.indices.contains(index) else { return }

        launcher.select(index: UInt32(index))
        confirm()
    }
}

extension LauncherPanelController: NSWindowDelegate {
    func windowDidResignKey(_ notification: Notification) {
        close()
    }
}

extension LauncherPanelController: NSTextFieldDelegate {
    func controlTextDidChange(_ notification: Notification) {
        launcher.setQuery(query: searchField.stringValue)
        render()
    }

    // 変換中の Enter や上下、Backspace は、入力メソッドが受けてここには来ない。
    func control(
        _ control: NSControl, textView: NSTextView, doCommandBy commandSelector: Selector
    ) -> Bool {
        switch commandSelector {
        case #selector(NSResponder.moveDown(_:)):
            launcher.selectNext()
            render()
        case #selector(NSResponder.moveUp(_:)):
            launcher.selectPrevious()
            render()
        case #selector(NSResponder.insertNewline(_:)):
            confirm()
        case #selector(NSResponder.cancelOperation(_:)):
            close()
        case #selector(NSResponder.deleteBackward(_:)):
            // 戻らなかったときは、入力欄に 1 文字消させる。
            guard launcher.leaveMode() else { return false }
            render()
        default:
            return false
        }

        return true
    }
}

extension LauncherPanelController: NSTableViewDataSource, NSTableViewDelegate {
    func numberOfRows(in tableView: NSTableView) -> Int {
        state.rows.count
    }

    func tableView(_ tableView: NSTableView, viewFor tableColumn: NSTableColumn?, row: Int)
        -> NSView?
    {
        if tableColumn === keyColumn {
            let cell: RowKeyCellView = reusableCell(in: tableView)
            cell.show(LauncherRowKey.label(forRowAt: row))
            return cell
        }

        switch state.rows[row] {
        case .keyword(let keyword):
            let cell: KeywordCellView = reusableCell(in: tableView)
            cell.show(keyword, title: Self.title(of: keyword.mode))
            return cell

        case .item(_, let item):
            let cell: ItemCellView = reusableCell(in: tableView)
            cell.show(item)
            return cell

        case .historyEntry(let entry):
            switch entry.content {
            case .text(let text):
                let cell: EntryCellView = reusableCell(in: tableView)
                cell.show(EntrySummary(of: text))
                return cell

            case .image(let width, let height, _):
                let cell: ImageCellView = reusableCell(in: tableView)
                cell.show(
                    entry.id, width: width, height: height,
                    thumbnail: thumbnails.thumbnail(for: entry.id))
                return cell

            case .files(let paths):
                let cell: FilesCellView = reusableCell(in: tableView)
                cell.show(FilesSummary(of: paths))
                return cell
            }

        case .snippetEntry(let snippet):
            let cell: SnippetCellView = reusableCell(in: tableView)
            cell.show(name: snippet.name, body: EntrySummary(of: snippet.body))
            return cell

        case .openSnippetManager:
            let cell: SnippetCellView = reusableCell(in: tableView)
            cell.show(message: "スニペットはまだありません", detail: "スニペットの管理を開いて、追加する")
            return cell

        case .calculationResult(let calculation):
            let cell: CalculationCellView = reusableCell(in: tableView)
            cell.show(expression: state.query, result: calculation)
            return cell

        case .calculationFailure(let problem):
            let cell: CalculationCellView = reusableCell(in: tableView)
            cell.show(expression: state.query, failure: Self.message(of: problem))
            return cell
        }
    }

    func tableView(_ tableView: NSTableView, heightOfRow row: Int) -> CGFloat {
        if case .historyEntry(let entry) = state.rows[row], case .image = entry.content {
            return ImageCellView.height
        }

        return tableView.rowHeight
    }

    private static func message(of failure: CalculationProblem) -> String {
        switch failure {
        case .divisionByZero: "0 では割れません"
        case .outOfRange: "桁が多すぎて計算できません"
        }
    }

    private func reusableCell<Cell: RowCellView>(in tableView: NSTableView) -> Cell {
        tableView.makeView(withIdentifier: Cell.reuseIdentifier, owner: nil) as? Cell ?? Cell()
    }

    func tableView(_ tableView: NSTableView, rowViewForRow row: Int) -> NSTableRowView? {
        FocusedRowView()
    }

    // 選択は launcher が持つ。クリックは rowClicked で受ける。
    func tableView(_ tableView: NSTableView, shouldSelectRow row: Int) -> Bool {
        false
    }
}

/// 前面でないアプリのパネルでも、キー入力を受ける。
private final class LauncherPanel: NSPanel {
    var onOpenSettings: (() -> Void)?
    var onRowKey: ((_ index: Int) -> Void)?

    override var canBecomeKey: Bool { true }

    // ⌘ を伴うキーは、入力欄の doCommandBy には来ない。このアプリは前面にならないので、
    // メニューバーの項目の「設定…」のキーも効かない。
    override func performKeyEquivalent(with event: NSEvent) -> Bool {
        let modifiers = event.modifierFlags.intersection([.command, .option, .control, .shift])
        if modifiers == .command, event.charactersIgnoringModifiers == "," {
            onOpenSettings?()
            return true
        }

        if let index = LauncherRowKey.rowIndex(for: event), !isComposing {
            onRowKey?(index)
            return true
        }

        return super.performKeyEquivalent(with: event)
    }

    /// 入力欄で変換中か。
    private var isComposing: Bool {
        (firstResponder as? NSTextView)?.hasMarkedText() ?? false
    }
}

/// フォーカスは入力欄にあるが、上下キーで動かす選択なので、フォーカスがある色で見せる。
private final class FocusedRowView: NSTableRowView {
    override var isEmphasized: Bool {
        get { true }
        set {}
    }
}
