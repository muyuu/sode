import AppKit

/// 設定の項目。サイドバーに、この順に並ぶ。
enum SettingsPane: String, CaseIterable {
    case general
    case applications
    case folders

    var title: String {
        switch self {
        case .general: "一般"
        case .applications: "アプリ"
        case .folders: "フォルダ"
        }
    }

    fileprivate var symbolName: String {
        switch self {
        case .general: "gearshape"
        case .applications: "square.grid.2x2"
        case .folders: "folder"
        }
    }
}

/// 設定のウインドウの中身。左のサイドバーで項目を選び、右にその項目の設定を出す。
///
/// 選んだ項目は、sode を終了しても覚えておき、次に開いたときに出す。
@MainActor
final class SettingsViewController: NSSplitViewController {
    private static let selectedPaneKey = "SettingsPane"

    private let defaults: UserDefaults
    private let sidebarTable = NSTableView()
    private var paneViews: [SettingsPane: NSView] = [:]

    /// `sections` は、項目ごとに、上から並べる設定のビューを返す。
    init(defaults: UserDefaults = .standard, sections: (SettingsPane) -> [NSView]) {
        self.defaults = defaults

        super.init(nibName: nil, bundle: nil)

        let sidebar = NSSplitViewItem(sidebarWithViewController: makeSidebar())
        sidebar.canCollapse = false
        addSplitViewItem(sidebar)
        addSplitViewItem(NSSplitViewItem(viewController: makeDetail(sections: sections)))

        let saved = defaults.string(forKey: Self.selectedPaneKey).flatMap(SettingsPane.init)
        select(saved ?? .general)
    }

    @available(*, unavailable)
    required init?(coder: NSCoder) {
        fatalError("コードで作る")
    }

    private func makeSidebar() -> NSViewController {
        let column = NSTableColumn(identifier: SidebarCell.identifier)
        column.resizingMask = .autoresizingMask
        sidebarTable.addTableColumn(column)
        sidebarTable.columnAutoresizingStyle = .uniformColumnAutoresizingStyle
        sidebarTable.headerView = nil
        sidebarTable.style = .sourceList
        sidebarTable.dataSource = self
        sidebarTable.delegate = self

        let scrollView = NSScrollView()
        scrollView.documentView = sidebarTable
        scrollView.drawsBackground = false
        scrollView.widthAnchor.constraint(equalToConstant: 180).isActive = true

        let controller = NSViewController()
        controller.view = scrollView

        return controller
    }

    private func makeDetail(sections: (SettingsPane) -> [NSView]) -> NSViewController {
        let container = NSView()

        for pane in SettingsPane.allCases {
            let column = makeColumn(sections(pane))
            column.translatesAutoresizingMaskIntoConstraints = false
            container.addSubview(column)

            // 隠した項目も高さに数え、選び直してもウインドウの大きさを変えない。
            NSLayoutConstraint.activate([
                column.topAnchor.constraint(
                    equalTo: container.safeAreaLayoutGuide.topAnchor, constant: 20),
                column.leadingAnchor.constraint(equalTo: container.leadingAnchor, constant: 20),
                column.trailingAnchor.constraint(equalTo: container.trailingAnchor, constant: -20),
                column.bottomAnchor.constraint(
                    lessThanOrEqualTo: container.bottomAnchor, constant: -20),
            ])

            paneViews[pane] = column
        }

        container.widthAnchor.constraint(equalToConstant: 520).isActive = true

        let controller = NSViewController()
        controller.view = container

        return controller
    }

    private func makeColumn(_ sections: [NSView]) -> NSStackView {
        let column = NSStackView()
        column.orientation = .vertical
        column.alignment = .leading
        column.spacing = 16

        for (index, section) in sections.enumerated() {
            if index > 0 {
                let separator = NSBox()
                separator.boxType = .separator
                column.addArrangedSubview(separator)
                separator.widthAnchor.constraint(equalTo: column.widthAnchor).isActive = true
            }

            column.addArrangedSubview(section)
            section.widthAnchor.constraint(equalTo: column.widthAnchor).isActive = true
        }

        return column
    }

    private func select(_ pane: SettingsPane) {
        let row = SettingsPane.allCases.firstIndex(of: pane) ?? 0
        if sidebarTable.selectedRow != row {
            sidebarTable.selectRowIndexes([row], byExtendingSelection: false)
        }

        // 隠すだけで、ウインドウから外さない。設定のビューは、ウインドウが前面になるたびに表示を合わせる。
        for (each, view) in paneViews {
            view.isHidden = each != pane
        }

        defaults.set(pane.rawValue, forKey: Self.selectedPaneKey)
    }
}

extension SettingsViewController: NSTableViewDataSource, NSTableViewDelegate {
    func numberOfRows(in tableView: NSTableView) -> Int {
        SettingsPane.allCases.count
    }

    func tableView(_ tableView: NSTableView, viewFor tableColumn: NSTableColumn?, row: Int)
        -> NSView?
    {
        let cell =
            tableView.makeView(withIdentifier: SidebarCell.identifier, owner: nil) as? SidebarCell
            ?? SidebarCell()
        cell.show(SettingsPane.allCases[row])

        return cell
    }

    /// どれかの項目を、いつも選んでおく。
    func tableView(
        _ tableView: NSTableView,
        selectionIndexesForProposedSelection proposedSelectionIndexes: IndexSet
    ) -> IndexSet {
        proposedSelectionIndexes.isEmpty ? tableView.selectedRowIndexes : proposedSelectionIndexes
    }

    func tableViewSelectionDidChange(_ notification: Notification) {
        let row = sidebarTable.selectedRow
        guard SettingsPane.allCases.indices.contains(row) else { return }

        select(SettingsPane.allCases[row])
    }
}

/// サイドバーの 1 行。項目の印と名前を見せる。
private final class SidebarCell: NSTableCellView {
    static let identifier = NSUserInterfaceItemIdentifier("pane")

    init() {
        super.init(frame: .zero)

        identifier = Self.identifier

        let icon = NSImageView()
        let label = NSTextField(labelWithString: "")
        imageView = icon
        textField = label

        let row = NSStackView(views: [icon, label])
        row.orientation = .horizontal
        row.spacing = 6
        row.translatesAutoresizingMaskIntoConstraints = false
        addSubview(row)

        NSLayoutConstraint.activate([
            row.leadingAnchor.constraint(equalTo: leadingAnchor, constant: 2),
            row.trailingAnchor.constraint(lessThanOrEqualTo: trailingAnchor, constant: -2),
            row.centerYAnchor.constraint(equalTo: centerYAnchor),
        ])
    }

    @available(*, unavailable)
    required init?(coder: NSCoder) {
        fatalError("コードで作る")
    }

    func show(_ pane: SettingsPane) {
        imageView?.image = NSImage(
            systemSymbolName: pane.symbolName, accessibilityDescription: nil)
        textField?.stringValue = pane.title
    }
}
