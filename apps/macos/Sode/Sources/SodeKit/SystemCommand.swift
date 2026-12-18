/// ランチャーから行える OS の操作。
public enum SystemCommand: CaseIterable, Equatable, Sendable {
    case sleep

    /// 一覧に見せる名前。
    public var name: String {
        switch self {
        case .sleep: "スリープ"
        }
    }

    /// `name` のほかに、絞り込みで一致させる名前。
    var otherNames: [String] {
        switch self {
        case .sleep: ["Sleep"]
        }
    }

    var names: [String] { [name] + otherNames }

    /// 開いた記録に使う識別子。アプリの識別子（バンドルのパス）とは重ならない。
    var usageID: String {
        switch self {
        case .sleep: "system:sleep"
        }
    }
}
