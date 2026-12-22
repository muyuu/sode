import AppKit
import SodePlugin
import Testing

@testable import Sode

@MainActor
private final class FakePlugin: Plugin {
    let id = "fake"
    let title = "プラグイン"
    let view = NSView()

    func start(_ host: any PluginHost) {}

    func run(_ item: PluginItem) async throws {}

    func makeSettingsView() -> NSView? { view }
}

@MainActor
struct SettingsViewControllerTests {
    /// 前に選んだ項目として `saved` が保存されているときに、最初に見える項目を返す。
    private func shownPanes(saved: String?) throws -> [String] {
        let suite = "sode-tests-\(UUID().uuidString)"
        let defaults = try #require(UserDefaults(suiteName: suite))
        defer { defaults.removePersistentDomain(forName: suite) }
        defaults.set(saved, forKey: "SettingsPane")

        let general = NSView()
        let plugin = FakePlugin()
        let controller = SettingsViewController(
            defaults: defaults, general: [general], plugins: [plugin], version: "")

        return withExtendedLifetime(controller) {
            [("general", general), ("plugin.fake", plugin.view)]
                .filter { !$0.1.isHiddenOrHasHiddenAncestor }
                .map(\.0)
        }
    }

    @Test func 選んだ項目が保存されていなければ_一般だけを出す() throws {
        #expect(try shownPanes(saved: nil) == ["general"])
    }

    @Test func 知らない項目が保存されていれば_一般だけを出す() throws {
        #expect(try shownPanes(saved: "plugin.gone") == ["general"])
    }

    @Test func 前に選んだ項目だけを出す() throws {
        #expect(try shownPanes(saved: "plugin.fake") == ["plugin.fake"])
    }
}
