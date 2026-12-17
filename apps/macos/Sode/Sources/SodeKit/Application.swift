import Foundation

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

    var names: [String] { [name] + otherNames }
}

/// ランチャーに並べるアプリの出どころ。
@MainActor
public protocol ApplicationCatalog: AnyObject {
    /// 今あるアプリ。並びは、同じ強さで一致したときに一覧に出す順。
    ///
    /// キー入力のたびに読まれるので、読むたびに探し直さない。
    var applications: [Application] { get }

    /// アプリの探し直しを始める。終わるのを待たずに戻り、終わると `applications` が置き換わる。
    func reload()
}
