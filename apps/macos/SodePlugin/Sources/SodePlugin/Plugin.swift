import AppKit

/// ランチャーに候補を並べ、確定された候補を実行する機能。
@MainActor
public protocol Plugin: AnyObject {
    /// ほかのプラグインと重ならない名前。`:` は使えない。
    ///
    /// 設定と、候補を確定した記録は、この値に結び付く。変えると、どちらも引き継がれない。
    var id: String { get }

    /// 設定のサイドバーに見せる名前。
    var title: String { get }

    /// 働き始める。ほかの操作より先に、1 度だけ呼ばれる。
    ///
    /// 候補は `host` に渡す。戻った後に渡しても、何度渡し直してもよい。
    func start(_ host: any PluginHost)

    /// ランチャーが出るたびに、出る直前に呼ばれる。ランチャーは、戻るまで出ない。
    func launcherWillOpen()

    /// 確定された候補を実行する。ランチャーは、もう閉じている。
    ///
    /// `item` は、前に渡した候補。渡し直して、今は無くなっていることもある。
    /// 実行できないときは `PluginFailure` を投げる。理由は sode が表示する。
    func run(_ item: PluginItem) async throws

    /// 設定のウインドウに出すビューを作る。設定が無いときは `nil`。`start` の後に呼ばれる。
    func makeSettingsView() -> NSView?
}

extension Plugin {
    public func launcherWillOpen() {}

    public func makeSettingsView() -> NSView? { nil }
}

/// プラグインから見た sode。
@MainActor
public protocol PluginHost: AnyObject {
    /// このプラグインだけの設定。
    var settings: any PluginSettings { get }

    /// このプラグインの候補を `items` に置き換える。同じ強さで一致した候補は、`items` の順に並ぶ。
    ///
    /// ランチャーが出ているときは、次に入力が変わったときから並ぶ。
    func setItems(_ items: [PluginItem])
}

/// 1 つのプラグインの設定の保存先。
///
/// 値は JSON にできるものだけ。別の環境に持っていっても意味の変わらないものを入れる。
public protocol PluginSettings {
    /// `key` に保存した値。保存していないときと、`type` として読めないときは `nil`。
    func load<Value: Decodable>(_ type: Value.Type, for key: String) -> Value?

    /// `value` を `key` に保存する。保存できたかを返す。
    @discardableResult
    func save<Value: Encodable>(_ value: Value, for key: String) -> Bool
}

/// ランチャーに並べる候補。
public struct PluginItem: Equatable, Sendable {
    public enum Icon: Equatable, Sendable {
        /// Finder が `path` のファイルやアプリに付けているアイコン。
        case file(path: String)

        /// Finder が `path` のフォルダに付けているアイコン。フォルダが無いときは、一般的なフォルダのアイコン。
        case folder(path: String)

        /// SF Symbols の記号。
        case symbol(name: String)
    }

    /// 渡し直しても同じものを指す値。1 つのプラグインの中で重ならない。よく使う候補を上に並べるために使う。
    public let id: String

    /// 一覧に見せる名前。
    public let name: String

    /// `name` のほかに、絞り込みで一致させる名前。英語の名前など。
    public let otherNames: [String]

    /// 行の右端に添える、種類などの短い文字。
    public let detail: String?

    public let icon: Icon

    public init(
        id: String, name: String, otherNames: [String] = [], detail: String? = nil, icon: Icon
    ) {
        self.id = id
        self.name = name
        self.otherNames = otherNames
        self.detail = detail
        self.icon = icon
    }
}

/// 候補を実行できなかったこと。そのまま使う人に見せる。
public struct PluginFailure: Error, Equatable {
    /// 何ができなかったか。「「メモ」を開けませんでした」のような 1 文。
    public let message: String

    /// 理由と、直し方。
    public let reason: String

    public init(message: String, reason: String) {
        self.message = message
        self.reason = reason
    }
}
