import Foundation
import SodeCore

/// ランチャーから開くフォルダとして、ユーザーが登録したもの。
@MainActor
public final class OpenFolders {
    private static let key = "openFolders"

    private let storage: any PreferenceStorage

    /// 登録した順。今は無いフォルダも入っている。
    public private(set) var folders: [URL]

    /// `folders` が変わった後に呼ばれる。
    public var onChange: (() -> Void)?

    /// ランチャーに渡す形。名前は Finder に出る名前で、言語の設定によって変わる。
    public var launcherFolders: [LauncherFolder] {
        folders.map { folder in
            LauncherFolder(
                path: folder.path, name: FileManager.default.displayName(atPath: folder.path))
        }
    }

    /// `storage` に保存してあるフォルダで作る。保存していないときと、読めない値のときは、`defaults` を
    /// 登録してあるものとして扱う。空の登録を保存したときは、空のまま。
    public init(storage: any PreferenceStorage, defaults: [URL]) {
        self.storage = storage

        if let paths = storage.object(forKey: Self.key) as? [String] {
            folders = paths.map { URL(filePath: $0, directoryHint: .isDirectory) }
        } else {
            folders = defaults.map(Self.normalize)
        }
    }

    /// `folder` を末尾に登録して、保存する。もう登録してあるときは何もしない。
    public func add(_ folder: URL) {
        let normalized = Self.normalize(folder)
        guard !folders.contains(normalized) else { return }

        folders.append(normalized)
        save()
    }

    /// `folders` にあるフォルダの登録を外して、保存する。フォルダそのものには手を加えない。
    public func remove(_ folder: URL) {
        guard folders.contains(folder) else { return }

        folders.removeAll { $0 == folder }
        save()
    }

    private func save() {
        storage.set(folders.map(\.path), forKey: Self.key)
        onChange?()
    }

    private static func normalize(_ folder: URL) -> URL {
        URL(filePath: folder.standardizedFileURL.path, directoryHint: .isDirectory)
    }
}

/// フォルダを開けない理由のうち、開く前に分かるもの。
public enum FolderProblem: Equatable, Sendable {
    /// その場所に何も無い。外付けのディスクが外れているときも、これになる。
    case notFound

    /// その場所にあるのは、フォルダでない。
    case notFolder

    /// `folder` を開けない理由。開けそうなときは `nil`。リンクは、その先で見る。
    ///
    /// ネットワークのディスクでは、答えが返るまで時間がかかることがある。
    public static func check(_ folder: URL) -> FolderProblem? {
        var isDirectory: ObjCBool = false
        guard FileManager.default.fileExists(atPath: folder.path, isDirectory: &isDirectory) else {
            return .notFound
        }

        return isDirectory.boolValue ? nil : .notFolder
    }
}
