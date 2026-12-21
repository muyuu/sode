import AppKit
import SodeKit

/// フォルダを、Finder で開く。
@MainActor
enum FolderOpener {
    enum Failure: Error, CustomStringConvertible {
        case problem(FolderProblem)

        /// Finder が開けなかった。
        case rejected

        var description: String {
            switch self {
            case .problem(.notFound): "フォルダが見つかりません。移動したか、ディスクが外れています。"
            case .problem(.notFolder): "フォルダではありません。"
            case .rejected: "Finder で開けませんでした。"
            }
        }
    }

    /// `folder` を Finder で開く。頼めたら戻る。開けないときは `Failure` を投げる。
    static func open(_ folder: URL) throws {
        // フォルダでないものを渡すと、それを開くアプリが起動してしまう。
        if let problem = FolderProblem.check(folder) {
            throw Failure.problem(problem)
        }

        guard NSWorkspace.shared.open(folder) else { throw Failure.rejected }
    }
}
