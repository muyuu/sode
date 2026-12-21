import AppKit
import SodeCore

/// スニペットの管理のウインドウの中身。左に一覧、右に選んだスニペットの名前と本文を出す。
@MainActor
final class SnippetManagerView: NSView {
    private let manager: SnippetManager

    private let tableView = NSTableView()
    private let addButton = NSButton()
    private let removeButton = NSButton()

    private let editor = NSStackView()
    private let nameField = NSTextField()
    private let bodyScrollView = NSTextView.scrollableTextView()
    private let messageLabel = NSTextField(wrappingLabelWithString: "")
    private let revertButton = NSButton(title: "変更を取り消す", target: nil, action: nil)
    private let saveButton = NSButton(title: "保存", target: nil, action: nil)
    private let emptyLabel = NSTextField(
        wrappingLabelWithString: "スニペットはまだありません\n左下の ＋ を押すと、追加できます")

    /// 一覧と入力欄を `manager` に合わせている間は、それで起きる変化を `manager` に書き戻さない。
    private var isRendering = false

    /// 最後に描いたときの状態。一覧の行を描くためにだけ使い、次に描くときに取り直す。
    private var shown: SnippetManagerState

    /// 入力欄に出しているもの。変わったら、取り消しの履歴を捨てる。
    private var shownEditing: SnippetEditing?

    private var bodyView: NSTextView {
        // scrollableTextView() が作るスクロールビューの中身は、NSTextView。
        bodyScrollView.documentView as! NSTextView
    }

    init(manager: SnippetManager) {
        self.manager = manager
        shown = manager.state()

        super.init(frame: .zero)

        setUpContent()
        render()
    }

    @available(*, unavailable)
    required init?(coder: NSCoder) {
        fatalError("コードで作る")
    }

    /// 未保存の変更を保存して、編集を終える。ウインドウを閉じる前に呼ぶ。
    /// 保存できなければ、理由を見せて `false` を返す。
    func finishEditing() -> Bool {
        let isFinished = manager.finishEditing()
        render()

        return isFinished
    }

    private func setUpContent() {
        let list = makeList()
        let listBar = makeListBar()
        setUpEditor()

        emptyLabel.alignment = .center
        emptyLabel.textColor = .secondaryLabelColor

        let separator = NSBox()
        separator.boxType = .separator

        for view in [list, listBar, separator, editor, emptyLabel] {
            view.translatesAutoresizingMaskIntoConstraints = false
            addSubview(view)
        }
        NSLayoutConstraint.activate([
            list.topAnchor.constraint(equalTo: topAnchor),
            list.leadingAnchor.constraint(equalTo: leadingAnchor),
            list.widthAnchor.constraint(equalToConstant: 200),

            listBar.topAnchor.constraint(equalTo: list.bottomAnchor, constant: 6),
            listBar.leadingAnchor.constraint(equalTo: leadingAnchor, constant: 8),
            listBar.bottomAnchor.constraint(equalTo: bottomAnchor, constant: -8),

            separator.topAnchor.constraint(equalTo: topAnchor),
            separator.bottomAnchor.constraint(equalTo: bottomAnchor),
            separator.leadingAnchor.constraint(equalTo: list.trailingAnchor),
            separator.widthAnchor.constraint(equalToConstant: 1),

            editor.topAnchor.constraint(equalTo: topAnchor, constant: 16),
            editor.leadingAnchor.constraint(equalTo: separator.trailingAnchor, constant: 16),
            editor.trailingAnchor.constraint(equalTo: trailingAnchor, constant: -16),
            editor.bottomAnchor.constraint(equalTo: bottomAnchor, constant: -16),

            emptyLabel.centerYAnchor.constraint(equalTo: centerYAnchor),
            emptyLabel.leadingAnchor.constraint(equalTo: editor.leadingAnchor),
            emptyLabel.trailingAnchor.constraint(equalTo: editor.trailingAnchor),

            widthAnchor.constraint(greaterThanOrEqualToConstant: 560),
            heightAnchor.constraint(greaterThanOrEqualToConstant: 320),
        ])
    }

    private func makeList() -> NSView {
        let column = NSTableColumn(identifier: NSUserInterfaceItemIdentifier("name"))
        column.resizingMask = .autoresizingMask
        tableView.addTableColumn(column)
        tableView.headerView = nil
        tableView.style = .sourceList
        tableView.rowHeight = 24
        tableView.allowsEmptySelection = false
        tableView.allowsMultipleSelection = false
        tableView.dataSource = self
        tableView.delegate = self

        let scrollView = NSScrollView()
        scrollView.documentView = tableView
        scrollView.hasVerticalScroller = true
        scrollView.drawsBackground = false

        return scrollView
    }

    private func makeListBar() -> NSView {
        addButton.image = NSImage(systemSymbolName: "plus", accessibilityDescription: "追加")
        addButton.toolTip = "スニペットを追加"
        addButton.action = #selector(add)

        removeButton.image = NSImage(systemSymbolName: "minus", accessibilityDescription: "削除")
        removeButton.toolTip = "選んだスニペットを削除"
        removeButton.action = #selector(remove)

        for button in [addButton, removeButton] {
            button.bezelStyle = .texturedRounded
            button.target = self
        }

        let bar = NSStackView(views: [addButton, removeButton])
        bar.orientation = .horizontal
        bar.spacing = 4

        return bar
    }

    private func setUpEditor() {
        let nameLabel = NSTextField(labelWithString: "名前")
        nameField.placeholderString = "一覧で見分けるための名前"
        nameField.delegate = self

        let bodyLabel = NSTextField(labelWithString: "本文")

        let bodyView = bodyView
        bodyView.delegate = self
        bodyView.allowsUndo = true
        bodyView.textContainerInset = NSSize(width: 4, height: 6)

        // 本文は、書いたとおりに貼り付けられるもの。字下げや桁が見えるよう等幅にし、
        // 引用符やダッシュを置き換える入力の補助は切る。
        bodyView.isRichText = false
        bodyView.font = .monospacedSystemFont(ofSize: 12, weight: .regular)
        bodyView.isAutomaticQuoteSubstitutionEnabled = false
        bodyView.isAutomaticDashSubstitutionEnabled = false
        bodyView.isAutomaticTextReplacementEnabled = false
        bodyView.isAutomaticSpellingCorrectionEnabled = false
        bodyView.isAutomaticTextCompletionEnabled = false
        bodyView.isAutomaticLinkDetectionEnabled = false

        bodyScrollView.borderType = .bezelBorder

        messageLabel.font = .systemFont(ofSize: NSFont.smallSystemFontSize)
        messageLabel.textColor = .systemRed
        messageLabel.setContentCompressionResistancePriority(.defaultLow, for: .horizontal)

        revertButton.bezelStyle = .rounded
        revertButton.target = self
        revertButton.action = #selector(revert)

        saveButton.bezelStyle = .rounded
        saveButton.keyEquivalent = "s"
        saveButton.keyEquivalentModifierMask = .command
        saveButton.toolTip = "保存（⌘S）"
        saveButton.target = self
        saveButton.action = #selector(save)

        let buttons = NSStackView(views: [messageLabel, revertButton, saveButton])
        buttons.orientation = .horizontal
        buttons.alignment = .centerY
        buttons.spacing = 8

        for view in [nameLabel, nameField, bodyLabel, bodyScrollView, buttons] {
            editor.addArrangedSubview(view)
        }
        editor.orientation = .vertical
        editor.alignment = .leading
        editor.spacing = 6
        editor.setCustomSpacing(14, after: nameField)
        editor.setCustomSpacing(10, after: bodyScrollView)

        NSLayoutConstraint.activate([
            nameField.widthAnchor.constraint(equalTo: editor.widthAnchor),
            bodyScrollView.widthAnchor.constraint(equalTo: editor.widthAnchor),
            buttons.widthAnchor.constraint(equalTo: editor.widthAnchor),

            // メッセージが出たり消えたりしても、本文の欄の高さを変えない。
            messageLabel.heightAnchor.constraint(greaterThanOrEqualToConstant: 30),
        ])
    }

    /// 一覧と入力欄を、`manager` の今の状態に合わせる。
    private func render() {
        isRendering = true
        defer { isRendering = false }

        let state = manager.state()
        shown = state

        tableView.reloadData()
        if let row = editingRow(in: state) {
            tableView.selectRowIndexes([row], byExtendingSelection: false)
            tableView.scrollRowToVisible(row)
        }

        // 同じ内容を入れ直すと、入力の位置と変換中の文字が失われる。
        if nameField.stringValue != state.name {
            nameField.stringValue = state.name
        }
        if bodyView.string != state.body {
            bodyView.string = state.body
        }
        if shownEditing != state.editing {
            shownEditing = state.editing
            bodyView.undoManager?.removeAllActions()
        }

        editor.isHidden = state.editing == nil
        emptyLabel.isHidden = state.editing != nil

        renderControls(state)
    }

    private func renderControls(_ state: SnippetManagerState) {
        let canSave = state.hasUnsavedChanges || state.editing == .new
        saveButton.isEnabled = canSave
        revertButton.isEnabled = canSave
        removeButton.isEnabled = state.editing != nil

        messageLabel.stringValue =
            switch state.problem {
            case nil: ""
            case .emptyName: "名前を入れてください。"
            case .emptyBody: "本文を入れてください。"
            case .storage(let message): "スニペットの保存先に書き込めませんでした。\(message)"
            }
    }

    private func editingRow(in state: SnippetManagerState) -> Int? {
        switch state.editing {
        case .existing(let id): state.snippets.firstIndex { $0.id == id }
        case .new: state.snippets.count
        case nil: nil
        }
    }

    @objc private func add() {
        if manager.startNew() {
            render()
            window?.makeFirstResponder(nameField)
        } else {
            render()
        }
    }

    @objc private func remove() {
        manager.requestDeletion()
        render()

        guard let candidate = manager.state().deletionCandidate, let window else { return }

        let alert = NSAlert()
        alert.alertStyle = .warning
        alert.messageText = "「\(candidate.name)」を削除しますか？"
        alert.informativeText = "削除したスニペットは、元に戻せません。"
        alert.addButton(withTitle: "削除").hasDestructiveAction = true
        alert.addButton(withTitle: "キャンセル")

        alert.beginSheetModal(for: window) { [weak self] response in
            guard let self else { return }

            if response == .alertFirstButtonReturn {
                _ = manager.confirmDeletion()
            } else {
                manager.cancelDeletion()
            }
            render()
        }
    }

    @objc private func save() {
        _ = manager.save()
        render()
    }

    @objc private func revert() {
        manager.revert()
        render()
    }
}

extension SnippetManagerView: NSTextFieldDelegate, NSTextViewDelegate {
    func controlTextDidChange(_ notification: Notification) {
        guard !isRendering else { return }

        manager.setName(name: nameField.stringValue)
        renderControls(manager.state())
    }

    func textDidChange(_ notification: Notification) {
        guard !isRendering else { return }

        manager.setBody(body: bodyView.string)
        renderControls(manager.state())
    }
}

extension SnippetManagerView: NSTableViewDataSource, NSTableViewDelegate {
    func numberOfRows(in tableView: NSTableView) -> Int {
        // 追加するスニペットは、保存するまで、一覧の末尾に仮の行で出す。
        shown.snippets.count + (shown.editing == .new ? 1 : 0)
    }

    func tableView(_ tableView: NSTableView, viewFor tableColumn: NSTableColumn?, row: Int)
        -> NSView?
    {
        let identifier = NSUserInterfaceItemIdentifier("name")
        let cell =
            tableView.makeView(withIdentifier: identifier, owner: nil) as? NSTableCellView
            ?? Self.makeNameCell(identifier: identifier)

        if shown.snippets.indices.contains(row) {
            cell.textField?.stringValue = shown.snippets[row].name
            cell.textField?.textColor = .labelColor
        } else {
            cell.textField?.stringValue = "新しいスニペット"
            cell.textField?.textColor = .secondaryLabelColor
        }

        return cell
    }

    func tableViewSelectionDidChange(_ notification: Notification) {
        guard !isRendering else { return }

        let row = tableView.selectedRow
        if shown.snippets.indices.contains(row) {
            _ = manager.select(id: shown.snippets[row].id)
        }

        // 移れなかったときは、選択を元の行に戻す。
        render()
    }

    private static func makeNameCell(identifier: NSUserInterfaceItemIdentifier) -> NSTableCellView {
        let cell = NSTableCellView()
        cell.identifier = identifier

        let label = NSTextField(labelWithString: "")
        label.lineBreakMode = .byTruncatingTail
        label.translatesAutoresizingMaskIntoConstraints = false
        cell.addSubview(label)
        cell.textField = label

        NSLayoutConstraint.activate([
            label.leadingAnchor.constraint(equalTo: cell.leadingAnchor, constant: 2),
            label.trailingAnchor.constraint(equalTo: cell.trailingAnchor, constant: -2),
            label.centerYAnchor.constraint(equalTo: cell.centerYAnchor),
        ])

        return cell
    }
}
