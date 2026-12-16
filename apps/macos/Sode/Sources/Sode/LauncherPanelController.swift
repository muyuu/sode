import AppKit
import SodeCore
import SodeKit

/// ランチャーのパネル。入力欄と、今の状態の一覧を出す。
@MainActor
final class LauncherPanelController: NSObject {
    private let launcher: Launcher
    private let onFinish: (Launcher.Action) -> Void

    private let panel = LauncherPanel(
        contentRect: NSRect(x: 0, y: 0, width: 600, height: 400),
        styleMask: [.borderless, .nonactivatingPanel], backing: .buffered, defer: true)
    private let modeBadge = Badge(style: .accent)
    private let searchField = NSTextField()
    private let tableView = NSTableView()
    private let emptyLabel = NSTextField(wrappingLabelWithString: "")

    private var outsideClickMonitor: Any?

    /// `onFinish` は、確定したものがパネルを閉じて行うことを伴うときに、パネルが閉じた後に呼ばれる。
    init(launcher: Launcher, onFinish: @escaping (Launcher.Action) -> Void) {
        self.launcher = launcher
        self.onFinish = onFinish

        super.init()

        setUpPanel()
        setUpContent()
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
        launcher.open()
        searchField.stringValue = ""
        render()

        // 設定のウインドウを閉じた後や、貼り付けた後は、アプリが隠れていることがある。
        if NSApp.isHidden {
            NSApp.unhideWithoutActivation()
        }

        placeOnScreenWithPointer()
        panel.makeKeyAndOrderFront(nil)
        panel.makeFirstResponder(searchField)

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

        guard panel.isVisible else { return }
        panel.orderOut(nil)
    }

    private func confirm() {
        switch launcher.confirm() {
        case .nothing:
            break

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

    private func setUpPanel() {
        panel.delegate = self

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

        let column = NSTableColumn(identifier: NSUserInterfaceItemIdentifier("row"))
        column.resizingMask = .autoresizingMask
        tableView.addTableColumn(column)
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

        emptyLabel.alignment = .center
        emptyLabel.textColor = .secondaryLabelColor
        emptyLabel.font = .systemFont(ofSize: 14)

        for view in [inputRow, separator, scrollView, emptyLabel] {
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
            scrollView.bottomAnchor.constraint(equalTo: background.bottomAnchor, constant: -6),

            emptyLabel.centerYAnchor.constraint(equalTo: scrollView.centerYAnchor),
            emptyLabel.leadingAnchor.constraint(equalTo: background.leadingAnchor, constant: 24),
            emptyLabel.trailingAnchor.constraint(equalTo: background.trailingAnchor, constant: -24),
        ])
    }

    /// 状態の印、一覧、空の表示を、`launcher` の今の状態に合わせる。
    private func render() {
        let mode = launcher.mode

        modeBadge.text = Self.title(of: mode)
        modeBadge.isHidden = mode == .root
        searchField.placeholderString =
            switch mode {
            case .root: "アプリの名前、キーワード、または式"
            case .history: "履歴を検索（空のときに ⌫ で戻る）"
            case .snippets: "スニペットを検索（空のときに ⌫ で戻る）"
            }

        tableView.reloadData()

        if let selectedIndex = launcher.selectedIndex {
            tableView.selectRowIndexes([selectedIndex], byExtendingSelection: false)
            tableView.scrollRowToVisible(selectedIndex)
        }

        emptyLabel.stringValue =
            switch (mode, launcher.emptyReason) {
            case (_, nil): ""
            case (.root, _): "一致するアプリはありません"
            case (.history, .noItems): "履歴はまだありません\nテキストをコピーすると、ここに並びます"
            case (.history, _): "一致する項目はありません"
            case (.snippets, .unavailable):
                "スニペットを開けませんでした\nメニューバーの「スニペット…」を選ぶと、理由が出ます"
            case (.snippets, _): "一致するスニペットはありません"
            }
        emptyLabel.isHidden = launcher.emptyReason == nil
    }

    /// 状態の印と、その状態に入るキーワードの行に出す名前。
    private static func title(of mode: Launcher.Mode) -> String {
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
        guard tableView.clickedRow >= 0 else { return }

        launcher.select(at: tableView.clickedRow)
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
        launcher.setQuery(searchField.stringValue)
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
        launcher.rows.count
    }

    func tableView(_ tableView: NSTableView, viewFor tableColumn: NSTableColumn?, row: Int)
        -> NSView?
    {
        switch launcher.rows[row] {
        case .keyword(let keyword):
            let cell: KeywordCellView = reusableCell(in: tableView)
            cell.show(keyword, title: Self.title(of: keyword.mode))
            return cell

        case .application(let application):
            let cell: ApplicationCellView = reusableCell(in: tableView)
            cell.show(application)
            return cell

        case .entry(let entry):
            let cell: EntryCellView = reusableCell(in: tableView)
            cell.show(EntrySummary(of: entry.text))
            return cell

        case .snippet(let snippet):
            let cell: SnippetCellView = reusableCell(in: tableView)
            cell.show(name: snippet.name, body: EntrySummary(of: snippet.body))
            return cell

        case .snippetManager:
            let cell: SnippetCellView = reusableCell(in: tableView)
            cell.show(message: "スニペットはまだありません", detail: "スニペットの管理を開いて、追加する")
            return cell

        case .calculation(let calculation):
            let cell: CalculationCellView = reusableCell(in: tableView)
            cell.show(expression: launcher.query, result: calculation)
            return cell

        case .calculationFailure(let failure):
            let cell: CalculationCellView = reusableCell(in: tableView)
            cell.show(expression: launcher.query, failure: Self.message(of: failure))
            return cell
        }
    }

    private static func message(of failure: Launcher.CalculationFailure) -> String {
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
    override var canBecomeKey: Bool { true }
}

/// フォーカスは入力欄にあるが、上下キーで動かす選択なので、フォーカスがある色で見せる。
private final class FocusedRowView: NSTableRowView {
    override var isEmphasized: Bool {
        get { true }
        set {}
    }
}

/// 角の丸い地に載せた、短い語。
private final class Badge: NSBox {
    enum Style {
        /// 今の状態を示す、目立つ色。
        case accent

        /// 打つ語を示す、控えめな色。
        case quiet
    }

    private let label = NSTextField(labelWithString: "")

    var text: String {
        get { label.stringValue }
        set { label.stringValue = newValue }
    }

    init(style: Style) {
        super.init(frame: .zero)

        boxType = .custom
        titlePosition = .noTitle
        borderWidth = 0
        cornerRadius = 5
        contentViewMargins = .zero

        switch style {
        case .accent:
            fillColor = .controlAccentColor
            label.textColor = .white
            label.font = .systemFont(ofSize: 12, weight: .medium)
        case .quiet:
            fillColor = .quaternaryLabelColor
            label.textColor = .labelColor
            label.font = .monospacedSystemFont(ofSize: 12, weight: .medium)
        }

        label.translatesAutoresizingMaskIntoConstraints = false
        addSubview(label)
        NSLayoutConstraint.activate([
            label.leadingAnchor.constraint(equalTo: leadingAnchor, constant: 7),
            label.trailingAnchor.constraint(equalTo: trailingAnchor, constant: -7),
            label.topAnchor.constraint(equalTo: topAnchor, constant: 3),
            label.bottomAnchor.constraint(equalTo: bottomAnchor, constant: -3),
        ])
    }

    @available(*, unavailable)
    required init?(coder: NSCoder) {
        fatalError("コードで作る")
    }
}

/// 一覧の 1 行の中身。行の種類ごとに作る。
private class RowCellView: NSTableCellView {
    class var reuseIdentifier: NSUserInterfaceItemIdentifier {
        NSUserInterfaceItemIdentifier(String(describing: self))
    }

    required init() {
        super.init(frame: .zero)
        identifier = Self.reuseIdentifier
    }

    @available(*, unavailable)
    required init?(coder: NSCoder) {
        fatalError("コードで作る")
    }

    override var backgroundStyle: NSView.BackgroundStyle {
        didSet { updateColors() }
    }

    var isSelected: Bool { backgroundStyle == .emphasized }

    /// 選ばれているかどうかに、文字の色を合わせる。
    func updateColors() {}
}

/// 打って確定すると他の状態に入る語と、その状態の名前。
private final class KeywordCellView: RowCellView {
    private let wordBadge = Badge(style: .quiet)
    private let titleLabel = NSTextField(labelWithString: "")

    required init() {
        super.init()

        titleLabel.font = .systemFont(ofSize: 13)
        titleLabel.lineBreakMode = .byTruncatingTail
        titleLabel.setContentCompressionResistancePriority(.defaultLow, for: .horizontal)
        wordBadge.setContentHuggingPriority(.required, for: .horizontal)

        for view in [wordBadge, titleLabel] {
            view.translatesAutoresizingMaskIntoConstraints = false
            addSubview(view)
        }
        NSLayoutConstraint.activate([
            wordBadge.leadingAnchor.constraint(equalTo: leadingAnchor, constant: 4),
            wordBadge.centerYAnchor.constraint(equalTo: centerYAnchor),

            titleLabel.leadingAnchor.constraint(equalTo: wordBadge.trailingAnchor, constant: 8),
            titleLabel.trailingAnchor.constraint(lessThanOrEqualTo: trailingAnchor, constant: -4),
            titleLabel.centerYAnchor.constraint(equalTo: centerYAnchor),
        ])
    }

    func show(_ keyword: Launcher.Keyword, title: String) {
        wordBadge.text = keyword.word
        titleLabel.stringValue = title

        updateColors()
    }

    override func updateColors() {
        titleLabel.textColor = isSelected ? .alternateSelectedControlTextColor : .labelColor
    }
}

/// アプリのアイコンと名前。
private final class ApplicationCellView: RowCellView {
    private let iconView = NSImageView()
    private let nameLabel = NSTextField(labelWithString: "")

    required init() {
        super.init()

        iconView.imageScaling = .scaleProportionallyUpOrDown

        nameLabel.font = .systemFont(ofSize: 13)
        nameLabel.lineBreakMode = .byTruncatingTail
        nameLabel.setContentCompressionResistancePriority(.defaultLow, for: .horizontal)

        for view in [iconView, nameLabel] {
            view.translatesAutoresizingMaskIntoConstraints = false
            addSubview(view)
        }
        NSLayoutConstraint.activate([
            iconView.leadingAnchor.constraint(equalTo: leadingAnchor, constant: 4),
            iconView.centerYAnchor.constraint(equalTo: centerYAnchor),
            iconView.widthAnchor.constraint(equalToConstant: 22),
            iconView.heightAnchor.constraint(equalToConstant: 22),

            nameLabel.leadingAnchor.constraint(equalTo: iconView.trailingAnchor, constant: 8),
            nameLabel.trailingAnchor.constraint(lessThanOrEqualTo: trailingAnchor, constant: -4),
            nameLabel.centerYAnchor.constraint(equalTo: centerYAnchor),
        ])
    }

    func show(_ application: Application) {
        iconView.image = NSWorkspace.shared.icon(
            forFile: application.url.path(percentEncoded: false))
        nameLabel.stringValue = application.name

        updateColors()
    }

    override func updateColors() {
        nameLabel.textColor = isSelected ? .alternateSelectedControlTextColor : .labelColor
    }
}

/// 式と、その結果か、結果を出せない理由。
private final class CalculationCellView: RowCellView {
    private let iconView = NSImageView()
    private let expressionLabel = NSTextField(labelWithString: "")
    private let resultLabel = NSTextField(labelWithString: "")

    private var isFailure = false

    required init() {
        super.init()

        iconView.image = NSImage(
            systemSymbolName: "plus.forwardslash.minus", accessibilityDescription: "計算")
        iconView.symbolConfiguration = NSImage.SymbolConfiguration(pointSize: 15, weight: .regular)

        expressionLabel.font = .systemFont(ofSize: 13)
        expressionLabel.lineBreakMode = .byTruncatingMiddle
        expressionLabel.setContentCompressionResistancePriority(.defaultLow, for: .horizontal)

        // 幅が足りないときは、式を省いて、結果を残す。
        resultLabel.setContentCompressionResistancePriority(.required, for: .horizontal)
        resultLabel.setContentHuggingPriority(.required, for: .horizontal)

        for view in [iconView, expressionLabel, resultLabel] {
            view.translatesAutoresizingMaskIntoConstraints = false
            addSubview(view)
        }
        NSLayoutConstraint.activate([
            iconView.leadingAnchor.constraint(equalTo: leadingAnchor, constant: 4),
            iconView.centerYAnchor.constraint(equalTo: centerYAnchor),
            iconView.widthAnchor.constraint(equalToConstant: 22),
            iconView.heightAnchor.constraint(equalToConstant: 22),

            expressionLabel.leadingAnchor.constraint(equalTo: iconView.trailingAnchor, constant: 8),
            expressionLabel.centerYAnchor.constraint(equalTo: centerYAnchor),

            resultLabel.leadingAnchor.constraint(
                equalTo: expressionLabel.trailingAnchor, constant: 6),
            resultLabel.trailingAnchor.constraint(lessThanOrEqualTo: trailingAnchor, constant: -4),
            resultLabel.centerYAnchor.constraint(equalTo: centerYAnchor),
        ])
    }

    func show(expression: String, result: Calculation) {
        isFailure = false
        expressionLabel.stringValue = expression.trimmingCharacters(in: .whitespaces)

        resultLabel.font = .monospacedDigitSystemFont(ofSize: 13, weight: .semibold)
        resultLabel.stringValue = "\(result.isRounded ? "≈" : "=") \(result.display)"

        updateColors()
    }

    func show(expression: String, failure: String) {
        isFailure = true
        expressionLabel.stringValue = expression.trimmingCharacters(in: .whitespaces)

        resultLabel.font = .systemFont(ofSize: 13)
        resultLabel.stringValue = failure

        updateColors()
    }

    override func updateColors() {
        let quiet: NSColor = isSelected ? .alternateSelectedControlTextColor : .secondaryLabelColor

        iconView.contentTintColor = quiet
        expressionLabel.textColor = quiet
        resultLabel.textColor =
            if isSelected {
                .alternateSelectedControlTextColor
            } else if isFailure {
                .secondaryLabelColor
            } else {
                .labelColor
            }
    }
}

/// スニペットの名前と、本文の先頭。複数行の本文には行数を添える。
private final class SnippetCellView: RowCellView {
    private let nameLabel = NSTextField(labelWithString: "")
    private let bodyLabel = NSTextField(labelWithString: "")
    private let lineCountLabel = NSTextField(labelWithString: "")

    required init() {
        super.init()

        nameLabel.font = .systemFont(ofSize: 13, weight: .medium)
        nameLabel.lineBreakMode = .byTruncatingTail
        nameLabel.setContentHuggingPriority(.required, for: .horizontal)

        bodyLabel.font = .systemFont(ofSize: 13)
        bodyLabel.lineBreakMode = .byTruncatingTail
        bodyLabel.setContentCompressionResistancePriority(.defaultLow, for: .horizontal)

        lineCountLabel.font = .systemFont(ofSize: 11)
        lineCountLabel.setContentHuggingPriority(.required, for: .horizontal)
        lineCountLabel.setContentCompressionResistancePriority(.required, for: .horizontal)

        for view in [nameLabel, bodyLabel, lineCountLabel] {
            view.translatesAutoresizingMaskIntoConstraints = false
            addSubview(view)
        }
        NSLayoutConstraint.activate([
            nameLabel.leadingAnchor.constraint(equalTo: leadingAnchor, constant: 4),
            nameLabel.centerYAnchor.constraint(equalTo: centerYAnchor),
            // 長い名前が、本文の先頭を押し出さないようにする。
            nameLabel.widthAnchor.constraint(lessThanOrEqualTo: widthAnchor, multiplier: 0.45),

            bodyLabel.leadingAnchor.constraint(equalTo: nameLabel.trailingAnchor, constant: 10),
            bodyLabel.centerYAnchor.constraint(equalTo: centerYAnchor),

            lineCountLabel.leadingAnchor.constraint(equalTo: bodyLabel.trailingAnchor, constant: 8),
            lineCountLabel.trailingAnchor.constraint(equalTo: trailingAnchor, constant: -4),
            lineCountLabel.centerYAnchor.constraint(equalTo: centerYAnchor),
        ])
    }

    func show(name: String, body: EntrySummary) {
        nameLabel.stringValue = name
        bodyLabel.stringValue = body.line.isEmpty ? "（空白だけ）" : body.line
        lineCountLabel.stringValue = body.lineCount > 1 ? "\(body.lineCount) 行" : ""

        updateColors()
    }

    /// スニペットの代わりに並べる行を、同じ並びで見せる。
    func show(message: String, detail: String) {
        nameLabel.stringValue = message
        bodyLabel.stringValue = detail
        lineCountLabel.stringValue = ""

        updateColors()
    }

    override func updateColors() {
        nameLabel.textColor = isSelected ? .alternateSelectedControlTextColor : .labelColor

        let quiet: NSColor = isSelected ? .alternateSelectedControlTextColor : .secondaryLabelColor
        bodyLabel.textColor = quiet
        lineCountLabel.textColor = quiet
    }
}

/// 履歴の 1 項目を 1 行で見せる。複数行のテキストには行数を添える。
private final class EntryCellView: RowCellView {
    private let lineLabel = NSTextField(labelWithString: "")
    private let lineCountLabel = NSTextField(labelWithString: "")

    private var isBlank = false

    required init() {
        super.init()

        lineLabel.lineBreakMode = .byTruncatingTail
        lineLabel.font = .systemFont(ofSize: 13)
        lineLabel.setContentCompressionResistancePriority(.defaultLow, for: .horizontal)

        lineCountLabel.font = .systemFont(ofSize: 11)
        lineCountLabel.setContentHuggingPriority(.required, for: .horizontal)

        for view in [lineLabel, lineCountLabel] {
            view.translatesAutoresizingMaskIntoConstraints = false
            addSubview(view)
        }
        NSLayoutConstraint.activate([
            lineLabel.leadingAnchor.constraint(equalTo: leadingAnchor, constant: 4),
            lineLabel.centerYAnchor.constraint(equalTo: centerYAnchor),

            lineCountLabel.leadingAnchor.constraint(equalTo: lineLabel.trailingAnchor, constant: 8),
            lineCountLabel.trailingAnchor.constraint(equalTo: trailingAnchor, constant: -4),
            lineCountLabel.centerYAnchor.constraint(equalTo: centerYAnchor),
        ])
    }

    func show(_ summary: EntrySummary) {
        isBlank = summary.line.isEmpty
        lineLabel.stringValue = isBlank ? "（空白だけ）" : summary.line

        lineCountLabel.stringValue = summary.lineCount > 1 ? "\(summary.lineCount) 行" : ""

        updateColors()
    }

    override func updateColors() {
        lineLabel.textColor =
            if isSelected {
                .alternateSelectedControlTextColor
            } else if isBlank {
                .secondaryLabelColor
            } else {
                .labelColor
            }
        lineCountLabel.textColor =
            isSelected ? .alternateSelectedControlTextColor : .secondaryLabelColor
    }
}
