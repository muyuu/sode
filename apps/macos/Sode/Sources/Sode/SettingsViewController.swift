import AppKit
import SodePlugin

/// 設定のウインドウの中身。左のサイドバーで項目を選び、右にその項目の設定を出す。
///
/// 選んだ項目は、sode を終了しても覚えておき、次に開いたときに出す。
@MainActor
final class SettingsViewController: NSSplitViewController {
    private static let selectedPaneKey = "SettingsPane"

    private struct Pane {
        /// 選んだ項目を覚えておくための値。
        let id: String

        let title: String
        let symbolName: String
        let sections: [NSView]
    }

    /// サイドバーの 1 行。
    private enum SidebarRow {
        case header(String)
        case pane(Pane)

        var pane: Pane? {
            if case .pane(let pane) = self { pane } else { nil }
        }
    }

    private let defaults: UserDefaults
    private let version: String
    private let sidebarTable = NSTableView()
    private let rows: [SidebarRow]
    private var paneViews: [String: NSView] = [:]

    /// `general` は、「一般」の項目に、上から並べる設定のビュー。
    /// `plugins` のうち設定のあるものは、「プラグイン」の見出しの下に、1 つずつ項目になる。
    /// `version` は、どの項目でも右下に出す、動いている sode の版。
    init(
        defaults: UserDefaults = .standard, general: [NSView], plugins: [any Plugin],
        version: String
    ) {
        self.defaults = defaults
        self.version = version

        let generalPane = Pane(
            id: "general", title: "一般", symbolName: "gearshape", sections: general)
        let pluginPanes = plugins.compactMap { plugin in
            plugin.makeSettingsView().map { view in
                Pane(
                    id: "plugin.\(plugin.id)", title: plugin.title,
                    symbolName: "puzzlepiece.extension", sections: [view])
            }
        }
        rows =
            [.pane(generalPane)]
            + (pluginPanes.isEmpty ? [] : [.header("プラグイン")] + pluginPanes.map(SidebarRow.pane))

        super.init(nibName: nil, bundle: nil)

        let sidebar = NSSplitViewItem(sidebarWithViewController: makeSidebar())
        sidebar.canCollapse = false
        addSplitViewItem(sidebar)
        addSplitViewItem(NSSplitViewItem(viewController: makeDetail()))

        let saved = defaults.string(forKey: Self.selectedPaneKey) ?? generalPane.id
        select(rows.firstIndex { $0.pane?.id == saved } ?? 0)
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
        sidebarTable.floatsGroupRows = false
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

    private func makeDetail() -> NSViewController {
        let container = NSView()

        let versionLabel = NSTextField(labelWithString: version)
        versionLabel.font = .systemFont(ofSize: NSFont.smallSystemFontSize)
        versionLabel.textColor = .secondaryLabelColor
        // 不具合の報告に貼れるようにする。
        versionLabel.isSelectable = true
        versionLabel.translatesAutoresizingMaskIntoConstraints = false
        container.addSubview(versionLabel)

        NSLayoutConstraint.activate([
            versionLabel.leadingAnchor.constraint(
                greaterThanOrEqualTo: container.leadingAnchor, constant: 20),
            versionLabel.trailingAnchor.constraint(
                equalTo: container.trailingAnchor, constant: -20),
            versionLabel.bottomAnchor.constraint(equalTo: container.bottomAnchor, constant: -12),
        ])

        for pane in rows.compactMap(\.pane) {
            let column = makeColumn(pane.sections)
            column.translatesAutoresizingMaskIntoConstraints = false
            container.addSubview(column)

            // 隠した項目も高さに数え、選び直してもウインドウの大きさを変えない。
            NSLayoutConstraint.activate([
                column.topAnchor.constraint(
                    equalTo: container.safeAreaLayoutGuide.topAnchor, constant: 20),
                column.leadingAnchor.constraint(equalTo: container.leadingAnchor, constant: 20),
                column.trailingAnchor.constraint(equalTo: container.trailingAnchor, constant: -20),
                column.bottomAnchor.constraint(
                    lessThanOrEqualTo: versionLabel.topAnchor, constant: -12),
            ])

            paneViews[pane.id] = column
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

    /// `row` の項目を出す。見出しの行のときは何もしない。
    private func select(_ row: Int) {
        guard let pane = rows[row].pane else { return }

        if sidebarTable.selectedRow != row {
            sidebarTable.selectRowIndexes([row], byExtendingSelection: false)
        }

        // 隠すだけで、ウインドウから外さない。設定のビューは、ウインドウが前面になるたびに表示を合わせる。
        for (id, view) in paneViews {
            view.isHidden = id != pane.id
        }

        defaults.set(pane.id, forKey: Self.selectedPaneKey)
    }
}

extension SettingsViewController: NSTableViewDataSource, NSTableViewDelegate {
    func numberOfRows(in tableView: NSTableView) -> Int {
        rows.count
    }

    func tableView(_ tableView: NSTableView, isGroupRow row: Int) -> Bool {
        rows[row].pane == nil
    }

    func tableView(_ tableView: NSTableView, viewFor tableColumn: NSTableColumn?, row: Int)
        -> NSView?
    {
        let cell =
            tableView.makeView(withIdentifier: SidebarCell.identifier, owner: nil) as? SidebarCell
            ?? SidebarCell()
        switch rows[row] {
        case .header(let title): cell.show(title: title, symbolName: nil)
        case .pane(let pane): cell.show(title: pane.title, symbolName: pane.symbolName)
        }

        return cell
    }

    /// どれかの項目を、いつも選んでおく。見出しは選べない。
    func tableView(
        _ tableView: NSTableView,
        selectionIndexesForProposedSelection proposedSelectionIndexes: IndexSet
    ) -> IndexSet {
        let panes = proposedSelectionIndexes.filteredIndexSet { rows[$0].pane != nil }
        return panes.isEmpty ? tableView.selectedRowIndexes : panes
    }

    func tableViewSelectionDidChange(_ notification: Notification) {
        let row = sidebarTable.selectedRow
        guard rows.indices.contains(row) else { return }

        select(row)
    }
}

/// サイドバーの 1 行。項目の印と名前か、見出しを見せる。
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

    /// `symbolName` が `nil` のときは、名前だけを見せる。
    func show(title: String, symbolName: String?) {
        imageView?.image = symbolName.flatMap {
            NSImage(systemSymbolName: $0, accessibilityDescription: nil)
        }
        imageView?.isHidden = symbolName == nil
        textField?.stringValue = title
    }
}
