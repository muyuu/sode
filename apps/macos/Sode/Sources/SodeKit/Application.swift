import Foundation
import SodeCore

/// ランチャーから起動できるアプリ。
public struct Application: Equatable, Sendable {
    /// アプリのバンドルの場所。
    public let url: URL

    /// 一覧に見せる名前。Finder に出る名前と同じで、言語の設定によって変わる。
    public let name: String

    /// `name` のほかに、絞り込みで一致させる名前。英語の名前など。
    public let otherNames: [String]

    public init(url: URL, name: String, otherNames: [String] = []) {
        self.url = url
        self.name = name
        self.otherNames = otherNames
    }

    /// ランチャーに渡す形。識別子は、バンドルの場所のパス。
    public var launcherApplication: LauncherApplication {
        LauncherApplication(id: url.path(percentEncoded: false), name: name, otherNames: otherNames)
    }
}
