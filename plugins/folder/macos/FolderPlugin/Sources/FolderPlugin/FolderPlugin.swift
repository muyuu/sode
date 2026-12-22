import AppKit
import SodePlugin

/// 登録したフォルダを並べ、Finder で開く。
@MainActor
public final class FolderPlugin: Plugin {
    public let id = "folder"
    public let title = "フォルダ"

    private let defaults: [URL]

    private(set) var folders: OpenFolders?

    public convenience init() {
        self.init(
            defaults: [URL.downloadsDirectory, URL.desktopDirectory, URL.documentsDirectory])
    }

    /// `defaults` は、登録を一度も変えていないときに並べるフォルダ。
    init(defaults: [URL]) {
        self.defaults = defaults
    }

    public func start(_ host: any PluginHost) {
        let folders = OpenFolders(settings: host.settings, defaults: defaults)
        folders.onChange = { [weak folders] in
            guard let folders else { return }
            host.setItems(folders.folders.map(Self.item))
        }
        self.folders = folders

        host.setItems(folders.folders.map(Self.item))
    }

    public func run(_ item: PluginItem) async throws {
        do {
            try FolderOpener.open(URL(filePath: item.id, directoryHint: .isDirectory))
        } catch {
            throw PluginFailure(
                message: "「\(item.name)」を開けませんでした",
                reason: "\(item.id)\n\n\(String(describing: error))")
        }
    }

    public func makeSettingsView() -> NSView? {
        folders.map(OpenFoldersView.init)
    }

    /// 名前は Finder に出る名前で、言語の設定によって変わる。英語の名前でも一致するよう、パスの名前も入れる。
    private static func item(_ folder: URL) -> PluginItem {
        PluginItem(
            id: folder.path, name: FileManager.default.displayName(atPath: folder.path),
            otherNames: [folder.lastPathComponent], detail: "フォルダ",
            icon: .folder(path: folder.path))
    }
}
