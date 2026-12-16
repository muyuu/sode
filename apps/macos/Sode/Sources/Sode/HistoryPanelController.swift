import AppKit
import SodeKit

/// 履歴の一覧のパネル。検索欄と、絞り込んだ項目の一覧を出す。
@MainActor
final class HistoryPanelController: NSObject {
    private let picker: HistoryPicker
    private let onConfirm: () -> Void

    private let panel = HistoryPanel(
        contentRect: NSRect(x: 0, y: 0, width: 600, height: 400),
        styleMask: [.borderless, .nonactivatingPanel], backing: .buffered, defer: true)
    private let searchField = NSTextField()
    private let tableView = NSTableView()
    private let emptyLabel = NSTextField(wrappingLabelWithString: "")

    private var outsideClickMonitor: Any?

    /// `onConfirm` は、項目が確定してクリップボードに入り、パネルが閉じた後に呼ばれる。
    init(picker: HistoryPicker, onConfirm: @escaping () -> Void) {
        self.picker = picker
        self.onConfirm = onConfirm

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

    /// 今の履歴の一覧を、検索語が空の状態で出す。前面のアプリは前面のままにする。
    func show() {
        picker.open()
        searchField.stringValue = ""
        render()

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
        guard picker.confirm() != nil else { return }

        close()
        onConfirm()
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

        searchField.placeholderString = "履歴を検索"
        searchField.font = .systemFont(ofSize: 18)
        searchField.isBordered = false
        searchField.drawsBackground = false
        searchField.focusRingType = .none
        searchField.usesSingleLineMode = true
        searchField.lineBreakMode = .byTruncatingTail
        searchField.delegate = self

        let separator = NSBox()
        separator.boxType = .separator

        let column = NSTableColumn(identifier: NSUserInterfaceItemIdentifier("entry"))
        column.resizingMask = .autoresizingMask
        tableView.addTableColumn(column)
        tableView.headerView = nil
        tableView.style = .inset
        tableView.rowHeight = 30
        tableView.backgroundColor = .clear
        tableView.allowsEmptySelection = true
        tableView.allowsMultipleSelection = false
        // 入力は常に検索欄で受ける。一覧にフォーカスが移ると、打った文字で絞り込めなくなる。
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

        for view in [searchField, separator, scrollView, emptyLabel] {
            view.translatesAutoresizingMaskIntoConstraints = false
            background.addSubview(view)
        }
        NSLayoutConstraint.activate([
            searchField.topAnchor.constraint(equalTo: background.topAnchor, constant: 14),
            searchField.leadingAnchor.constraint(equalTo: background.leadingAnchor, constant: 18),
            searchField.trailingAnchor.constraint(equalTo: background.trailingAnchor, constant: -18),

            separator.topAnchor.constraint(equalTo: searchField.bottomAnchor, constant: 12),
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

    /// 一覧と空の表示を、`picker` の今の状態に合わせる。
    private func render() {
        tableView.reloadData()

        if let selectedIndex = picker.selectedIndex {
            tableView.selectRowIndexes([selectedIndex], byExtendingSelection: false)
            tableView.scrollRowToVisible(selectedIndex)
        }

        emptyLabel.stringValue =
            switch picker.emptyReason {
            case .noHistory: "履歴はまだありません\nテキストをコピーすると、ここに並びます"
            case .noMatch: "一致する項目はありません"
            case nil: ""
            }
        emptyLabel.isHidden = picker.emptyReason == nil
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

        picker.select(at: tableView.clickedRow)
        confirm()
    }
}

extension HistoryPanelController: NSWindowDelegate {
    func windowDidResignKey(_ notification: Notification) {
        close()
    }
}

extension HistoryPanelController: NSTextFieldDelegate {
    func controlTextDidChange(_ notification: Notification) {
        picker.setQuery(searchField.stringValue)
        render()
    }

    // 変換中の Enter や上下は、入力メソッドが受けてここには来ない。
    func control(
        _ control: NSControl, textView: NSTextView, doCommandBy commandSelector: Selector
    ) -> Bool {
        switch commandSelector {
        case #selector(NSResponder.moveDown(_:)):
            picker.selectNext()
            render()
        case #selector(NSResponder.moveUp(_:)):
            picker.selectPrevious()
            render()
        case #selector(NSResponder.insertNewline(_:)):
            confirm()
        case #selector(NSResponder.cancelOperation(_:)):
            close()
        default:
            return false
        }

        return true
    }
}

extension HistoryPanelController: NSTableViewDataSource, NSTableViewDelegate {
    func numberOfRows(in tableView: NSTableView) -> Int {
        picker.entries.count
    }

    func tableView(_ tableView: NSTableView, viewFor tableColumn: NSTableColumn?, row: Int)
        -> NSView?
    {
        let cell =
            tableView.makeView(withIdentifier: EntryCellView.identifier, owner: nil)
            as? EntryCellView ?? EntryCellView()
        cell.show(EntrySummary(of: picker.entries[row].text))

        return cell
    }

    func tableView(_ tableView: NSTableView, rowViewForRow row: Int) -> NSTableRowView? {
        FocusedRowView()
    }

    // 選択は picker が持つ。クリックは rowClicked で受ける。
    func tableView(_ tableView: NSTableView, shouldSelectRow row: Int) -> Bool {
        false
    }
}

/// 前面でないアプリのパネルでも、キー入力を受ける。
private final class HistoryPanel: NSPanel {
    override var canBecomeKey: Bool { true }
}

/// フォーカスは検索欄にあるが、上下キーで動かす選択なので、フォーカスがある色で見せる。
private final class FocusedRowView: NSTableRowView {
    override var isEmphasized: Bool {
        get { true }
        set {}
    }
}

/// 1 項目を 1 行で見せる。複数行のテキストには行数を添える。
private final class EntryCellView: NSTableCellView {
    static let identifier = NSUserInterfaceItemIdentifier("EntryCellView")

    private let lineLabel = NSTextField(labelWithString: "")
    private let lineCountLabel = NSTextField(labelWithString: "")

    private var isBlank = false

    init() {
        super.init(frame: .zero)
        identifier = Self.identifier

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

    @available(*, unavailable)
    required init?(coder: NSCoder) {
        fatalError("コードで作る")
    }

    func show(_ summary: EntrySummary) {
        isBlank = summary.line.isEmpty
        lineLabel.stringValue = isBlank ? "（空白だけ）" : summary.line

        lineCountLabel.stringValue = summary.lineCount > 1 ? "\(summary.lineCount) 行" : ""

        updateColors()
    }

    override var backgroundStyle: NSView.BackgroundStyle {
        didSet { updateColors() }
    }

    private func updateColors() {
        let isSelected = backgroundStyle == .emphasized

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
