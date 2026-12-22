import Foundation
import SodeCore
import SodePlugin
import Testing

@testable import SodeKit

/// 捨てるときに消える履歴を持つランチャーに、終了のプラグインだけを登録したもの。
@MainActor
private final class Fixture {
    private let directory: URL
    private let launcher: Launcher
    private var registry: PluginRegistry?

    private(set) var quits = 0

    init() throws {
        directory = FileManager.default.temporaryDirectory
            .appendingPathComponent("sode-\(UUID().uuidString)")
        try FileManager.default.createDirectory(at: directory, withIntermediateDirectories: true)

        launcher = Launcher(
            history: try History.open(path: directory.appendingPathComponent("history.db").path),
            snippets: nil, appUsage: nil)

        let registry = PluginRegistry(
            plugins: [QuitPlugin { [weak self] in self?.quits += 1 }], launcher: launcher,
            preferences: PluginPreferences(storage: FakePreferenceStorage()))
        registry.start()
        self.registry = registry
    }

    deinit {
        try? FileManager.default.removeItem(at: directory)
    }

    /// `query` を打ったときに並ぶ候補の名前。
    func names(for query: String) -> [String] {
        launcher.open()
        launcher.setQuery(query: query)

        return launcher.state().rows.compactMap { row in
            if case .item(_, let item) = row { item.name } else { nil }
        }
    }

    /// `query` を打って先頭を確定し、プラグインに実行させる。
    func confirm(_ query: String) async throws {
        launcher.open()
        launcher.setQuery(query: query)
        guard case .finished(.run(let pluginID, let item)) = launcher.confirm() else {
            Issue.record("候補を確定できない")
            return
        }

        try await registry?.run(item, of: pluginID)
    }
}

@MainActor
private final class FakeHost: PluginHost {
    private(set) var items: [PluginItem] = []

    var settings: any PluginSettings { fatalError("設定は無い") }

    func setItems(_ items: [PluginItem]) {
        self.items = items
    }
}

@MainActor
@Test(arguments: ["sode", "終了", "quit", "exit"])
func 終了は_日本語の名前でも英語の名前でも一致する(query: String) throws {
    #expect(try Fixture().names(for: query) == ["sode を終了"])
}

@MainActor
@Test func 終了は_空白を入れずに打っても一致する() throws {
    #expect(try Fixture().names(for: "sodeを終了する") == ["sode を終了"])
}

// 変えると、よく使う候補を上に並べる記録が引き継がれない。
@MainActor
@Test func 終了の識別子は_前の記録と同じ() {
    let host = FakeHost()
    let plugin = QuitPlugin {}
    plugin.start(host)

    #expect(plugin.id == "sode")
    #expect(host.items.map(\.id) == ["quit"])
}

@MainActor
@Test func 候補を並べただけでは_終了しない() throws {
    let fixture = try Fixture()

    _ = fixture.names(for: "終了")

    #expect(fixture.quits == 0)
}

@MainActor
@Test func 終了を確定すると_渡した終了の処理が_1_度だけ呼ばれる() async throws {
    let fixture = try Fixture()

    try await fixture.confirm("終了")

    #expect(fixture.quits == 1)
}
