/// ログイン項目としての、このアプリの状態。
public enum LoginItemStatus: Equatable, Sendable {
    /// 登録していない。
    case notRegistered

    /// 登録してあり、ログイン時に起動する。
    case enabled

    /// 登録してあるが、システム設定で許可されていないので、ログイン時に起動しない。
    /// ユーザーがシステム設定で切ったときも、この状態になる。
    case requiresApproval
}

/// macOS のログイン項目のうち、このアプリのもの。
public protocol LoginItem {
    /// 今の状態。ユーザーがシステム設定で変えるので、読むたびに macOS に聞く。
    var status: LoginItemStatus { get }

    func register() throws

    /// 登録を外す。動いているアプリは終わらない。
    func unregister() throws
}

/// 「ログイン時に起動する」の設定。
@MainActor
public final class LaunchAtLogin {
    private let item: any LoginItem

    /// 今の状態。システム設定で変えられたことも反映する。
    public var status: LoginItemStatus { item.status }

    public init(item: any LoginItem) {
        self.item = item
    }

    /// ログイン時に起動するかを変える。変えられなかったときは、macOS のエラーを投げる。
    ///
    /// オンにしてユーザーの許可が要るときは、エラーにせず、`status` が `requiresApproval` になる。
    public func change(to isOn: Bool) throws {
        do {
            if isOn {
                try item.register()
            } else {
                try item.unregister()
            }
        } catch {
            // macOS は、登録済み・未登録・許可待ちもエラーとして返す。失敗したかは、状態で見分ける。
            let isRegistered = status != .notRegistered
            guard isRegistered == isOn else { throw error }
        }
    }
}
