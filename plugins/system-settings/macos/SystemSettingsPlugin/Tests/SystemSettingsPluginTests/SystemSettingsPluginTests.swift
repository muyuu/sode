import Foundation
import SodePlugin
import Testing

@testable import SystemSettingsPlugin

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
    SystemSettingsPlugin().start(host)

    return host.items
}

private let bluetooth = PluginItem(
    id: "com.apple.BluetoothSettings", name: "Bluetooth", detail: "システム設定",
    icon: .symbol(name: "gearshape"))

@MainActor
@Test func 始めると_設定の項目が_種類の分かる候補になる() {
    let items = startedItems()

    #expect(items.contains(bluetooth))
    #expect(items.allSatisfy { $0.detail == bluetooth.detail && $0.icon == bluetooth.icon })
}

// 重なると、開いた記録が混ざる。
@MainActor
@Test func 設定の項目の識別子は_重ならない() {
    let ids = startedItems().map(\.id)

    #expect(Set(ids).count == ids.count)
}

@MainActor
@Test func 設定の項目は_日本語でも英語でも一致する名前を持つ() {
    // 日本語の macOS でも、英字の名前で出る項目。
    let sameInBoth: Set = ["Wi-Fi", "Bluetooth", "VPN", "Siri", "Spotlight", "Time Machine"]

    for item in startedItems() {
        let names = [item.name] + item.otherNames

        #expect(names.contains { $0.allSatisfy(\.isASCII) }, "\(item.id)")
        #expect(
            sameInBoth.contains(item.name) || names.contains { !$0.allSatisfy(\.isASCII) },
            "\(item.id)")
    }
}

// 入っていると、設定アプリを探したときに、すべての項目が並ぶ。
@MainActor
@Test func 設定アプリの呼び名は_設定の項目の名前に入っていない() {
    for item in startedItems() {
        for name in [item.name] + item.otherNames {
            for word in ["設定", "settings", "preferences", "prefs"] {
                #expect(!name.localizedCaseInsensitiveContains(word), "\(item.id): \(name)")
            }
        }
    }
}

@MainActor
@Test func 確定した項目の_URL_を開く() async throws {
    var opened: [URL] = []
    let plugin = SystemSettingsPlugin(open: {
        opened.append($0)
        return true
    })

    try await plugin.run(bluetooth)

    #expect(
        opened.map(\.absoluteString) == [
            "x-apple.systempreferences:com.apple.BluetoothSettings"
        ])
}

@MainActor
@Test func 開けないときは_項目の名前と理由を返す() async {
    let plugin = SystemSettingsPlugin(open: { _ in false })

    await #expect(
        throws: PluginFailure(
            message: "「Bluetooth」を開けませんでした", reason: "「システム設定」を起動できませんでした。")
    ) {
        try await plugin.run(bluetooth)
    }
}
