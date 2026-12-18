/// ランチャーから行える OS の操作。
public enum SystemCommand: CaseIterable, Equatable, Sendable {
    case sleep
    case lockScreen
    case logOut
    case restart
    case shutDown

    /// 今の出力デバイスの音を、切っていれば戻し、出ていれば切る。
    case toggleMute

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

    /// `name` のほかに、絞り込みで一致させる名前。
    var otherNames: [String] {
        switch self {
        case .sleep: ["Sleep"]
        case .lockScreen: ["ロック", "Lock Screen"]
        case .logOut: ["Log Out", "Logout"]
        case .restart: ["Restart"]
        case .shutDown: ["Shut Down", "Shutdown"]
        case .toggleMute: ["ミュート", "ミュート解除", "Mute", "Unmute"]
        }
    }

    var names: [String] { [name] + otherNames }

    /// 開いた記録に使う識別子。アプリの識別子（バンドルのパス）とは重ならない。
    var usageID: String {
        switch self {
        case .sleep: "system:sleep"
        case .lockScreen: "system:lock-screen"
        case .logOut: "system:log-out"
        case .restart: "system:restart"
        case .shutDown: "system:shut-down"
        case .toggleMute: "system:toggle-mute"
        }
    }
}
