/// ランチャーから行える OS の操作。同じ強さで一致したときは、この順に並ぶ。
///
/// 値は、確定した記録に使う識別子。変えると、記録が引き継がれない。
enum SystemCommand: String, CaseIterable {
    case sleep
    case lockScreen = "lock-screen"
    case logOut = "log-out"
    case restart
    case shutDown = "shut-down"
    case toggleMute = "toggle-mute"

    var name: String {
        switch self {
        case .sleep: "スリープ"
        case .lockScreen: "画面をロック"
        case .logOut: "ログアウト"
        case .restart: "再起動"
        case .shutDown: "シャットダウン"
        case .toggleMute: "ミュートの切り替え"
        }
    }

    /// `name` のほかに、絞り込みで一致させる名前。Windows での呼び方も入れる。
    var otherNames: [String] {
        switch self {
        case .sleep: ["Sleep"]
        case .lockScreen: ["ロック", "Lock Screen", "Lock"]
        case .logOut: ["サインアウト", "Log Out", "Logout", "Sign Out"]
        case .restart: ["Restart"]
        case .shutDown: ["Shut Down", "Shutdown"]
        case .toggleMute: ["ミュート", "ミュート解除", "Mute", "Unmute"]
        }
    }

    /// SF Symbols の名前。
    var symbolName: String {
        switch self {
        case .sleep: "moon"
        case .lockScreen: "lock"
        case .logOut: "rectangle.portrait.and.arrow.right"
        case .restart: "arrow.clockwise"
        case .shutDown: "power"
        case .toggleMute: "speaker.slash"
        }
    }
}
