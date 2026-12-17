import Testing

@testable import SodeKit

/// macOS のログイン項目の代わり。
private final class FakeLoginItem: LoginItem {
    struct Refused: Error {}

    var status: LoginItemStatus

    /// 登録したときに、ユーザーの許可が要るか。
    var needsApproval = false

    /// 登録と解除を断るか。
    var isRefusing = false

    init(status: LoginItemStatus = .notRegistered) {
        self.status = status
    }

    func register() throws {
        if isRefusing { throw Refused() }

        status = needsApproval ? .requiresApproval : .enabled

        // macOS は、登録はできても許可が無いときと、もう登録してあるときも、エラーを返す。
        if needsApproval { throw Refused() }
    }

    func unregister() throws {
        if isRefusing || status == .notRegistered { throw Refused() }

        status = .notRegistered
    }
}

@MainActor
@Test func オンにすると_ログイン項目に登録される() throws {
    let item = FakeLoginItem()
    let launchAtLogin = LaunchAtLogin(item: item)
    #expect(launchAtLogin.status == .notRegistered)

    try launchAtLogin.change(to: true)

    #expect(item.status == .enabled)
    #expect(launchAtLogin.status == .enabled)
}

@MainActor
@Test func オフにすると_登録が外れる() throws {
    let item = FakeLoginItem(status: .enabled)
    let launchAtLogin = LaunchAtLogin(item: item)

    try launchAtLogin.change(to: false)

    #expect(item.status == .notRegistered)
    #expect(launchAtLogin.status == .notRegistered)
}

@MainActor
@Test func システム設定で変えられると_状態が変わる() {
    let item = FakeLoginItem(status: .enabled)
    let launchAtLogin = LaunchAtLogin(item: item)

    item.status = .requiresApproval

    #expect(launchAtLogin.status == .requiresApproval)
}

@MainActor
@Test func 登録したが許可を待つときは_失敗にしない() throws {
    let item = FakeLoginItem()
    item.needsApproval = true
    let launchAtLogin = LaunchAtLogin(item: item)

    try launchAtLogin.change(to: true)

    #expect(launchAtLogin.status == .requiresApproval)
}

@MainActor
@Test func 登録できないときは_理由を投げ_状態は変わらない() {
    let item = FakeLoginItem()
    item.isRefusing = true
    let launchAtLogin = LaunchAtLogin(item: item)

    #expect(throws: FakeLoginItem.Refused.self) { try launchAtLogin.change(to: true) }

    #expect(launchAtLogin.status == .notRegistered)
}

@MainActor
@Test func 解除できないときは_理由を投げ_状態は変わらない() {
    let item = FakeLoginItem(status: .enabled)
    item.isRefusing = true
    let launchAtLogin = LaunchAtLogin(item: item)

    #expect(throws: FakeLoginItem.Refused.self) { try launchAtLogin.change(to: false) }

    #expect(launchAtLogin.status == .enabled)
}

@MainActor
@Test func 表示より先にシステム設定で変えられていても_望んだ状態なら失敗にしない() throws {
    let enabled = FakeLoginItem(status: .enabled)
    enabled.isRefusing = true
    try LaunchAtLogin(item: enabled).change(to: true)
    #expect(enabled.status == .enabled)

    let notRegistered = FakeLoginItem(status: .notRegistered)
    try LaunchAtLogin(item: notRegistered).change(to: false)
    #expect(notRegistered.status == .notRegistered)
}
