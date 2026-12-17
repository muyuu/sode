import Foundation

/// 捨てるときに消える、テスト用の保存先。
final class TemporaryStore {
    let directory: URL

    /// 履歴の保存先。
    var path: String { directory.appendingPathComponent("history.db").path }

    /// スニペットの保存先。
    var snippetsPath: String { directory.appendingPathComponent("snippets.db").path }

    /// アプリを開いた記録の保存先。
    var appUsagePath: String { directory.appendingPathComponent("usage.db").path }

    init() throws {
        directory = FileManager.default.temporaryDirectory
            .appendingPathComponent("sode-\(UUID().uuidString)")
        try FileManager.default.createDirectory(at: directory, withIntermediateDirectories: true)
    }

    deinit {
        try? FileManager.default.removeItem(at: directory)
    }
}
