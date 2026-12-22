import Foundation
import SodePlugin
import Testing

@testable import FolderPlugin

private let projects = URL(filePath: "/Users/someone/Projects", directoryHint: .isDirectory)
private let shared = URL(filePath: "/Volumes/Shared", directoryHint: .isDirectory)

@MainActor
@Test func 始めると_登録したフォルダが_候補になる() {
    let host = FakeHost()
    let plugin = FolderPlugin(defaults: [projects])

    plugin.start(host)

    #expect(
        host.items == [
            PluginItem(
                id: "/Users/someone/Projects", name: "Projects", otherNames: ["Projects"],
                detail: "フォルダ", icon: .folder(path: "/Users/someone/Projects"))
        ])
}

@MainActor
@Test func 登録を変えると_候補が渡し直される() {
    let host = FakeHost()
    let plugin = FolderPlugin(defaults: [projects])
    plugin.start(host)

    plugin.folders?.add(shared)
    #expect(host.items.map(\.id) == ["/Users/someone/Projects", "/Volumes/Shared"])

    plugin.folders?.remove(projects)
    #expect(host.items.map(\.id) == ["/Volumes/Shared"])
}

@MainActor
@Test func 無いフォルダを実行すると_場所と理由を返す() async {
    let plugin = FolderPlugin(defaults: [])
    plugin.start(FakeHost())
    let path = "/sode-tests-\(UUID().uuidString)"

    await #expect(
        throws: PluginFailure(
            message: "「メモ」を開けませんでした",
            reason: "\(path)\n\nフォルダが見つかりません。移動したか、ディスクが外れています。")
    ) {
        try await plugin.run(PluginItem(id: path, name: "メモ", icon: .folder(path: path)))
    }
}
