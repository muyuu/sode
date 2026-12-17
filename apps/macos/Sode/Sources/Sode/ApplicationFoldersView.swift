import AppKit
import SodeKit

/// 設定のうち、アプリを探すフォルダを登録するところ。
@MainActor
final class ApplicationFoldersView: NSView {
    private let folders: ApplicationFolders
    private let applications: InstalledApplications

    private let tableView = NSTableView()
    private let addButton = NSButton(title: "追加…", target: nil, action: nil)
    private let removeButton = NSButton(title: "削除", target: nil, action: nil)
    private let emptyLabel = NSTextField(
        wrappingLabelWithString: "登録したフォルダはありません\n「追加…」を押すと、フォルダを選べます")

    /// `applications` は、`folders` のフォルダを探すもの。探せなかった理由を、ここから読む。
    init(folders: ApplicationFolders, applications: InstalledApplications) {
        self.folders = folders
        self.applications = applications

        super.init(frame: .zero)

        setUpContent()
        render()
    }

    @available(*, unavailable)
    required init?(coder: NSCoder) {
        fatalError("コードで作る")
    }

    override func viewWillMove(toWindow newWindow: NSWindow?) {
        super.viewWillMove(toWindow: newWindow)

        let name = NSWindow.didBecomeKeyNotification
        NotificationCenter.default.removeObserver(self, name: name, object: nil)

        // フォルダが無くなったり、アクセスが許可されたりするのは、このアプリの外。
        if let newWindow {
            NotificationCenter.default.addObserver(
                self, selector: #selector(refresh), name: name, object: newWindow)
        }
    }

    private func setUpContent() {
        let title = NSTextField(labelWithString: "アプリを探すフォルダ:")

        let list = makeList()

        addButton.action = #selector(add)
        removeButton.action = #selector(remove)
        for button in [addButton, removeButton] {
            button.bezelStyle = .rounded
            button.target = self
        }
        let buttons = NSStackView(views: [addButton, removeButton])
        buttons.orientation = .horizontal
        buttons.spacing = 8

        let note = NSTextField(
            wrappingLabelWithString: """
                /Applications などの標準の場所は、登録しなくても探します。\
                登録したフォルダは、2 階層下のフォルダまで探します。
                """)
        note.font = .systemFont(ofSize: NSFont.smallSystemFontSize)
        note.textColor = .secondaryLabelColor

        let column = NSStackView(views: [title, list, buttons, note])
        column.orientation = .vertical
        column.alignment = .leading
        column.spacing = 10
        column.translatesAutoresizingMaskIntoConstraints = false
        addSubview(column)

        emptyLabel.alignment = .center
        emptyLabel.textColor = .secondaryLabelColor
        emptyLabel.translatesAutoresizingMaskIntoConstraints = false
        addSubview(emptyLabel)

        NSLayoutConstraint.activate([
            column.topAnchor.constraint(equalTo: topAnchor),
            column.leadingAnchor.constraint(equalTo: leadingAnchor),
            column.trailingAnchor.constraint(equalTo: trailingAnchor),
            column.bottomAnchor.constraint(equalTo: bottomAnchor),
            list.widthAnchor.constraint(equalTo: column.widthAnchor),
            list.heightAnchor.constraint(equalToConstant: 120),
            note.widthAnchor.constraint(equalTo: column.widthAnchor),

            emptyLabel.centerYAnchor.constraint(equalTo: list.centerYAnchor),
            emptyLabel.leadingAnchor.constraint(equalTo: list.leadingAnchor, constant: 16),
            emptyLabel.trailingAnchor.constraint(equalTo: list.trailingAnchor, constant: -16),
        ])
    }

    private func makeList() -> NSView {
        let column = NSTableColumn(identifier: FolderCell.identifier)
        column.resizingMask = .autoresizingMask
        tableView.addTableColumn(column)
        tableView.headerView = nil
        tableView.rowHeight = 36
        tableView.allowsMultipleSelection = false
        tableView.dataSource = self
        tableView.delegate = self

        let scrollView = NSScrollView()
        scrollView.documentView = tableView
        scrollView.hasVerticalScroller = true
        scrollView.borderType = .bezelBorder

        return scrollView
    }

    private func render() {
        let selected = tableView.selectedRow
        tableView.reloadData()
        if folders.folders.indices.contains(selected) {
            tableView.selectRowIndexes([selected], byExtendingSelection: false)
        }

        emptyLabel.isHidden = !folders.folders.isEmpty
        removeButton.isEnabled = tableView.selectedRow >= 0
    }

    /// 登録と、フォルダの今の様子を、表示とアプリの一覧に反映する。
    @objc private func refresh() {
        render()

        Task { [weak self, applications] in
            await applications.refresh()
            self?.render()
        }
    }

    @objc private func add() {
        guard let window else { return }

        let panel = NSOpenPanel()
        panel.canChooseDirectories = true
        panel.canChooseFiles = false
        panel.allowsMultipleSelection = true
        panel.prompt = "追加"
        panel.message = "アプリを探すフォルダを選んでください。"

        panel.beginSheetModal(for: window) { [weak self] response in
            guard let self, response == .OK else { return }

            for url in panel.urls { folders.add(url) }
            refresh()
        }
    }

    @objc private func remove() {
        let row = tableView.selectedRow
        guard folders.folders.indices.contains(row) else { return }

        folders.remove(folders.folders[row])
        refresh()
    }
}

extension ApplicationFoldersView: NSTableViewDataSource, NSTableViewDelegate {
    func numberOfRows(in tableView: NSTableView) -> Int {
        folders.folders.count
    }

    func tableView(_ tableView: NSTableView, viewFor tableColumn: NSTableColumn?, row: Int)
        -> NSView?
    {
        let cell =
            tableView.makeView(withIdentifier: FolderCell.identifier, owner: nil) as? FolderCell
            ?? FolderCell()

        let folder = folders.folders[row]
        cell.show(folder, problem: applications.problem(with: folder))

        return cell
    }

    func tableViewSelectionDidChange(_ notification: Notification) {
        removeButton.isEnabled = tableView.selectedRow >= 0
    }
}

/// 登録したフォルダの 1 行。場所と、探せないときはその理由を見せる。
private final class FolderCell: NSTableCellView {
    static let identifier = NSUserInterfaceItemIdentifier("folder")

    private let pathLabel = NSTextField(labelWithString: "")
    private let problemLabel = NSTextField(labelWithString: "")

    init() {
        super.init(frame: .zero)

        identifier = Self.identifier

        // 長い場所は、見分けのつく末尾のフォルダの名前を残す。
        pathLabel.lineBreakMode = .byTruncatingMiddle
        problemLabel.lineBreakMode = .byTruncatingTail
        problemLabel.font = .systemFont(ofSize: NSFont.smallSystemFontSize)
        problemLabel.textColor = .systemRed
        for label in [pathLabel, problemLabel] {
            label.setContentCompressionResistancePriority(.defaultLow, for: .horizontal)
        }

        let column = NSStackView(views: [pathLabel, problemLabel])
        column.orientation = .vertical
        column.alignment = .leading
        column.spacing = 1
        column.translatesAutoresizingMaskIntoConstraints = false
        addSubview(column)

        NSLayoutConstraint.activate([
            column.leadingAnchor.constraint(equalTo: leadingAnchor, constant: 2),
            column.trailingAnchor.constraint(lessThanOrEqualTo: trailingAnchor, constant: -2),
            column.centerYAnchor.constraint(equalTo: centerYAnchor),
        ])
    }

    @available(*, unavailable)
    required init?(coder: NSCoder) {
        fatalError("コードで作る")
    }

    func show(_ folder: URL, problem: InstalledApplications.FolderProblem?) {
        pathLabel.stringValue = (folder.path as NSString).abbreviatingWithTildeInPath
        toolTip = folder.path

        problemLabel.isHidden = problem == nil
        problemLabel.stringValue =
            switch problem {
            case nil: ""
            case .notFound: "見つかりません。移動したか、ディスクが外れています。"
            case .notReadable: "読めません。「ファイルとフォルダ」の許可か、アクセス権を確かめてください。"
            }
    }
}
