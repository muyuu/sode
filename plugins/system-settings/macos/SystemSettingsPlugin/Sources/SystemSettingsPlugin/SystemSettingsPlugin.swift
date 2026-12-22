import AppKit
import SodePlugin

/// 「システム設定」の項目を並べ、開く。
@MainActor
public final class SystemSettingsPlugin: Plugin {
    public let id = "system-settings"
    public let title = "OS の設定"

    private let open: (URL) -> Bool

    public convenience init() {
        self.init(open: { NSWorkspace.shared.open($0) })
    }

    /// `open` は、URL を開き、開けたかを返す。
    init(open: @escaping (URL) -> Bool) {
        self.open = open
    }

    public func start(_ host: any PluginHost) {
        host.setItems(
            SystemSettingsPane.all.map { pane in
                PluginItem(
                    id: pane.id, name: pane.name, otherNames: pane.otherNames, detail: "システム設定",
                    icon: .symbol(name: "gearshape"))
            })
    }

    public func run(_ item: PluginItem) async throws {
        // 項目がその macOS に無くても、「システム設定」は起動し、開けたことになる。
        guard let url = URL(string: "x-apple.systempreferences:\(item.id)"), open(url) else {
            throw PluginFailure(
                message: "「\(item.name)」を開けませんでした", reason: "「システム設定」を起動できませんでした。")
        }
    }
}
