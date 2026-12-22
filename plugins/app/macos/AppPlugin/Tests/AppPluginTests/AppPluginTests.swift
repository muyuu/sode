import Foundation
import SodePlugin
import Testing

@testable import AppPlugin

/// `name` のアプリだけがある、捨てるときに消える置き場所。
private final class Place {
    let root: URL

    init(_ name: String) throws {
        root = FileManager.default.temporaryDirectory
            .appendingPathComponent("sode-\(UUID().uuidString)")
        let contents = root.appendingPathComponent("\(name).app/Contents")
        try FileManager.default.createDirectory(at: contents, withIntermediateDirectories: true)
        let info = try PropertyListSerialization.data(
            fromPropertyList: ["CFBundleName": "\(name) English"], format: .xml, options: 0)
        try info.write(to: contents.appendingPathComponent("Info.plist"))
    }

    deinit {
        try? FileManager.default.removeItem(at: root)
    }
}

/// `condition` を満たすまで待つ。探すのはメインスレッドの外なので、終わる時は分からない。
@MainActor
private func wait(until condition: () -> Bool) async throws {
    for _ in 0..<500 where !condition() {
        try await Task.sleep(for: .milliseconds(10))
    }
    #expect(condition())
}

@MainActor
@Test func 始めると_見つけたアプリが_候補になる() async throws {
    let place = try Place("メモ")
    let host = FakeHost()
    let plugin = AppPlugin(standardDirectories: [place.root])

    plugin.start(host)
    try await wait { !host.items.isEmpty }

    let item = try #require(host.items.first)
    #expect(item.name == "メモ")
    #expect(item.otherNames == ["メモ English"])
    #expect(item.icon == .file(path: item.id))
    #expect(item.id.contains("/メモ.app"))
}

@MainActor
@Test func ランチャーを出すと_登録したフォルダのアプリも並ぶ() async throws {
    let standard = try Place("Mail")
    let tools = try Place("Editor")
    let settings = FakeSettings()
    let host = FakeHost(settings: settings)
    let plugin = AppPlugin(standardDirectories: [standard.root])
    plugin.start(host)
    try await wait { host.items.map(\.name) == ["Mail"] }

    plugin.folders?.add(tools.root)
    plugin.launcherWillOpen()

    try await wait { host.items.map(\.name) == ["Editor", "Mail"] }
}

@MainActor
@Test func 無いアプリを実行すると_理由を返す() async throws {
    let plugin = AppPlugin(standardDirectories: [])
    plugin.start(FakeHost())
    let path = "/sode-tests-\(UUID().uuidString)/Nothing.app"

    do {
        try await plugin.run(PluginItem(id: path, name: "Nothing", icon: .file(path: path)))
        Issue.record("失敗しなかった")
    } catch let failure as PluginFailure {
        #expect(failure.message == "「Nothing」を開けませんでした")
        #expect(!failure.reason.isEmpty)
    }
}
