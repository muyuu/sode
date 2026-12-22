import SodePlugin
import Testing

@testable import SystemPlugin

@MainActor
private final class FakeHost: PluginHost {
    private(set) var items: [PluginItem] = []

    var settings: any PluginSettings { fatalError("設定は無い") }

    func setItems(_ items: [PluginItem]) {
        self.items = items
    }
}

@MainActor
private func startedItems() -> [PluginItem] {
    let host = FakeHost()
    SystemPlugin().start(host)

    return host.items
}

// 変えると、よく使う操作を上に並べる記録が引き継がれない。
@MainActor
@Test func OS_の操作の識別子は_前の記録と同じ() {
    #expect(
        startedItems().map(\.id) == [
            "sleep", "lock-screen", "log-out", "restart", "shut-down", "toggle-mute",
        ])
}

@MainActor
@Test func OS_の操作は_日本語でも英語でも一致する名前を持つ() {
    for item in startedItems() {
        let names = [item.name] + item.otherNames

        #expect(names.contains { $0.allSatisfy(\.isASCII) }, "\(item.id)")
        #expect(names.contains { !$0.allSatisfy(\.isASCII) }, "\(item.id)")
    }
}
