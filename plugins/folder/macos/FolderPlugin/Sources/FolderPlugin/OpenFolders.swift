import Foundation
import SodePlugin

/// ランチャーから開くフォルダとして、ユーザーが登録したもの。
@MainActor
final class OpenFolders {
    private static let key = "folders"

    private let settings: any PluginSettings

    /// 登録した順。今は無いフォルダも入っている。
    private(set) var folders: [URL]

    /// `folders` が変わった後に呼ばれる。
    var onChange: (() -> Void)?

    /// `settings` に保存してあるフォルダで作る。保存していないときと、読めない値のときは、`defaults` を
    /// 登録してあるものとして扱う。空の登録を保存したときは、空のまま。
    init(settings: any PluginSettings, defaults: [URL]) {
        self.settings = settings

        if let paths = settings.load([String].self, for: Self.key) {
            folders = paths.map { URL(filePath: $0, directoryHint: .isDirectory) }
        } else {
            folders = defaults.map(Self.normalize)
        }
    }

    /// `folder` を末尾に登録して、保存する。もう登録してあるときは何もしない。
    func add(_ folder: URL) {
        let normalized = Self.normalize(folder)
        guard !folders.contains(normalized) else { return }

        folders.append(normalized)
        save()
    }

    /// `folders` にあるフォルダの登録を外して、保存する。フォルダそのものには手を加えない。
    func remove(_ folder: URL) {
        guard folders.contains(folder) else { return }

        folders.removeAll { $0 == folder }
        save()
    }

    private func save() {
        settings.save(folders.map(\.path), for: Self.key)
        onChange?()
    }

    private static func normalize(_ folder: URL) -> URL {
        URL(filePath: folder.standardizedFileURL.path, directoryHint: .isDirectory)
    }
}

/// フォルダを開けない理由のうち、開く前に分かるもの。
enum FolderProblem: Equatable, Sendable {
    /// その場所に何も無い。外付けのディスクが外れているときも、これになる。
    case notFound

    /// その場所にあるのは、フォルダでない。
    case notFolder

    /// `folder` を開けない理由。開けそうなときは `nil`。リンクは、その先で見る。
    ///
    /// ネットワークのディスクでは、答えが返るまで時間がかかることがある。
    static func check(_ folder: URL) -> FolderProblem? {
        var isDirectory: ObjCBool = false
        guard FileManager.default.fileExists(atPath: folder.path, isDirectory: &isDirectory) else {
            return .notFound
        }

        return isDirectory.boolValue ? nil : .notFolder
    }
}
