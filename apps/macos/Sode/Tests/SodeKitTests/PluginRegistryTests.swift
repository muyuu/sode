import Foundation
import SodeCore
import SodePlugin
import Testing

@testable import SodeKit

@MainActor
private final class FakePlugin: Plugin {
    let id: String
    let title: String
    var failure: PluginFailure?

    private(set) var host: (any PluginHost)?
    private(set) var opened = 0
    private(set) var ran: [PluginItem] = []

    init(_ id: String) {
        self.id = id
        title = id
    }

    func start(_ host: any PluginHost) {
        self.host = host
    }

    func launcherWillOpen() {
        opened += 1
    }

    func run(_ item: PluginItem) async throws {
        ran.append(item)
        if let failure { throw failure }
    }
}

/// 捨てるときに消える履歴を持つランチャーと、2 つのプラグインの名簿。
@MainActor
private final class Fixture {
    private let directory: URL

    let launcher: Launcher
    let one = FakePlugin("one")
    let two = FakePlugin("two")
    let registry: PluginRegistry

    init() throws {
        directory = FileManager.default.temporaryDirectory
            .appendingPathComponent("sode-\(UUID().uuidString)")
        try FileManager.default.createDirectory(at: directory, withIntermediateDirectories: true)

        launcher = Launcher(
            history: try History.open(path: directory.appendingPathComponent("history.db").path),
            snippets: nil, appUsage: nil)
        registry = PluginRegistry(
            plugins: [one, two], launcher: launcher,
            preferences: PluginPreferences(storage: FakePreferenceStorage()))
        registry.start()
    }

    deinit {
        try? FileManager.default.removeItem(at: directory)
    }

    /// `query` を打って先頭を確定したときに、実行を頼まれるプラグインの id と候補。
    func confirm(_ query: String) -> (pluginID: String, item: LauncherItem)? {
        launcher.open()
        launcher.setQuery(query: query)
        guard case .finished(.run(let pluginID, let item)) = launcher.confirm() else { return nil }

        return (pluginID, item)
    }
}

private func item(_ name: String) -> PluginItem {
    PluginItem(id: name, name: name, icon: .symbol(name: "star"))
}

@MainActor
@Test func 候補は_渡した順でなく_プラグインの順に並ぶ() throws {
    let fixture = try Fixture()
    fixture.two.host?.setItems([item("Notes")])
    fixture.one.host?.setItems([item("Notes")])

    fixture.launcher.setQuery(query: "notes")

    let owners = fixture.launcher.state().rows.map { row in
        if case .item(let pluginID, _) = row { pluginID } else { "" }
    }
    #expect(owners == ["one", "two"])
}

@MainActor
@Test func 確定した候補は_渡したプラグインだけが_渡したままの形で実行する() async throws {
    let fixture = try Fixture()
    let items = [
        PluginItem(id: "1", name: "Notes", icon: .file(path: "/Applications/Notes.app")),
        PluginItem(
            id: "2", name: "書類", otherNames: ["Documents"], detail: "フォルダ",
            icon: .folder(path: "/Users/someone/Documents")),
        PluginItem(id: "3", name: "Star", icon: .symbol(name: "star")),
    ]
    fixture.two.host?.setItems(items)

    for query in ["notes", "documents", "star"] {
        let confirmed = try #require(fixture.confirm(query))
        try await fixture.registry.run(confirmed.item, of: confirmed.pluginID)
    }

    #expect(fixture.two.ran == items)
    #expect(fixture.one.ran.isEmpty)
}

@MainActor
@Test func プラグインの失敗が_そのまま返る() async throws {
    let fixture = try Fixture()
    fixture.one.host?.setItems([item("Notes")])
    let failure = PluginFailure(message: "「Notes」を開けませんでした", reason: "見つかりません。")
    fixture.one.failure = failure
    let confirmed = try #require(fixture.confirm("notes"))

    await #expect(throws: failure) {
        try await fixture.registry.run(confirmed.item, of: confirmed.pluginID)
    }
}

@MainActor
@Test func ランチャーを出すと_すべてのプラグインに伝わる() throws {
    let fixture = try Fixture()

    fixture.registry.launcherWillOpen()

    #expect(fixture.one.opened == 1)
    #expect(fixture.two.opened == 1)
}

@MainActor
@Test func プラグインには_それぞれの設定が渡る() throws {
    let fixture = try Fixture()

    fixture.one.host?.settings.save("a", for: "key")

    #expect(fixture.one.host?.settings.load(String.self, for: "key") == "a")
    #expect(fixture.two.host?.settings.load(String.self, for: "key") == nil)
}
