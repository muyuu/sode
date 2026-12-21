import SodeCore

extension SystemCommand {
    /// 一覧に見せる名前。
    public var name: String {
        switch self {
        case .sleep: "スリープ"
        case .lockScreen: "画面をロック"
        case .logOut: "ログアウト"
        case .restart: "再起動"
        case .shutDown: "シャットダウン"
        case .toggleMute: "ミュートの切り替え"
        }
    }
}
