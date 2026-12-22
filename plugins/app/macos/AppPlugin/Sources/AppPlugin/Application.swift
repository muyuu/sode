import Foundation

/// ランチャーから起動できるアプリ。
struct Application: Equatable, Sendable {
    /// アプリのバンドルの場所。
    let url: URL

    /// 一覧に見せる名前。Finder に出る名前と同じで、言語の設定によって変わる。
    let name: String

    /// `name` のほかに、絞り込みで一致させる名前。英語の名前など。
    let otherNames: [String]
}
