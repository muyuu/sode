import Foundation
import SodePlugin

/// アプリを探す場所として、ユーザーが登録したフォルダ。
@MainActor
final class ApplicationFolders {
    private static let key = "folders"

    private let settings: any PluginSettings

    /// 登録した順。今は無いフォルダや、読めないフォルダも入っている。
    private(set) var folders: [URL]

    /// `settings` に保存してあるフォルダで作る。読めない値のときは、登録が無いものとして扱う。
    init(settings: any PluginSettings) {
        self.settings = settings

        let paths = settings.load([String].self, for: Self.key) ?? []
        folders = paths.map { URL(filePath: $0, directoryHint: .isDirectory) }
    }

    /// `folder` を登録して、保存する。もう登録してあるときは何もしない。
    func add(_ folder: URL) {
        let normalized = URL(filePath: folder.standardizedFileURL.path, directoryHint: .isDirectory)
        guard !folders.contains(normalized) else { return }

        folders.append(normalized)
        save()
    }

    /// `folders` にあるフォルダの登録を外して、保存する。フォルダそのものには手を加えない。
    func remove(_ folder: URL) {
        folders.removeAll { $0 == folder }
        save()
    }

    private func save() {
        settings.save(folders.map(\.path), for: Self.key)
    }
}
