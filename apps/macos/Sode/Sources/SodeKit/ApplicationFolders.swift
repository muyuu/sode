import Foundation

/// アプリを探す場所として、ユーザーが登録したフォルダ。
@MainActor
public final class ApplicationFolders {
    private static let key = "applicationFolders"

    private let storage: any PreferenceStorage

    /// 登録した順。今は無いフォルダや、読めないフォルダも入っている。
    public private(set) var folders: [URL]

    /// `storage` に保存してあるフォルダで作る。読めない値のときは、登録が無いものとして扱う。
    public init(storage: any PreferenceStorage) {
        self.storage = storage

        let paths = storage.object(forKey: Self.key) as? [String] ?? []
        folders = paths.map { URL(filePath: $0, directoryHint: .isDirectory) }
    }

    /// `folder` を登録して、保存する。もう登録してあるときは何もしない。
    public func add(_ folder: URL) {
        let normalized = URL(filePath: folder.standardizedFileURL.path, directoryHint: .isDirectory)
        guard !folders.contains(normalized) else { return }

        folders.append(normalized)
        save()
    }

    /// `folders` にあるフォルダの登録を外して、保存する。フォルダそのものには手を加えない。
    public func remove(_ folder: URL) {
        folders.removeAll { $0 == folder }
        save()
    }

    private func save() {
        storage.set(folders.map(\.path), forKey: Self.key)
    }
}
