import Foundation
import SodeCore
import Testing

@Test func ランチャーで確定した履歴の項目は_書けたと伝えると_共有している履歴の先頭に移る() throws {
    let store = try TemporaryStore()
    let history = try History.open(path: store.path)
    try history.add(text: "a", copiedAt: Date(timeIntervalSince1970: 1))
    try history.add(text: "b", copiedAt: Date(timeIntervalSince1970: 2))
    let launcher = Launcher(history: history, snippets: nil, appUsage: nil)

    launcher.setQuery(query: "cb")
    #expect(launcher.confirm() == .enteredMode)
    launcher.selectNext()

    #expect(
        launcher.confirm() == .writeClipboard(content: .text(text: "a", excludedFromHistory: false)))
    #expect(history.entries().map(\.text) == ["b", "a"])

    #expect(launcher.completeConfirmation(clipboardWritten: true) == .finished(action: .pasteClipboard))
    #expect(history.entries().map(\.text) == ["a", "b"])
}

@Test func ランチャーは_渡したアプリと_OS_の操作を名前で絞る() throws {
    let store = try TemporaryStore()
    let launcher = Launcher(
        history: try History.open(path: store.path), snippets: nil,
        appUsage: try AppUsage.open(path: store.appUsagePath))
    let sleepCycle = LauncherApplication(
        id: "/Applications/Sleep Cycle.app", name: "Sleep Cycle", otherNames: [])

    launcher.setApplications(applications: [sleepCycle])
    launcher.setQuery(query: "sleep")

    let state = launcher.state()
    #expect(state.rows == [.application(application: sleepCycle), .command(command: .sleep)])
    #expect(state.selectedIndex == 0)
    #expect(launcher.confirm() == .finished(action: .openApplication(application: sleepCycle)))
}

@Test func ランチャーは_渡したフォルダを並べ_確定するとそのフォルダを開くことになる() throws {
    let store = try TemporaryStore()
    let launcher = Launcher(
        history: try History.open(path: store.path), snippets: nil, appUsage: nil)
    let downloads = LauncherFolder(path: "/Users/someone/Downloads", name: "ダウンロード")

    launcher.setFolders(folders: [downloads])
    launcher.setQuery(query: "downl")

    #expect(launcher.state().rows == [.folder(folder: downloads)])
    #expect(launcher.confirm() == .finished(action: .openFolder(folder: downloads)))
}

@Test func ランチャーは_プラグインの候補を並べ_確定するとそのプラグインに実行させることになる() throws {
    let store = try TemporaryStore()
    let launcher = Launcher(
        history: try History.open(path: store.path), snippets: nil, appUsage: nil)
    let downloads = LauncherItem(
        id: "/Users/someone/Downloads", name: "ダウンロード", otherNames: ["Downloads"],
        detail: "フォルダ", icon: .folder(path: "/Users/someone/Downloads"))

    launcher.setItems(pluginId: "folder", items: [downloads])
    launcher.setQuery(query: "downl")

    #expect(launcher.state().rows == [.item(pluginId: "folder", item: downloads)])
    #expect(launcher.confirm() == .finished(action: .run(pluginId: "folder", item: downloads)))
}

@Test func ランチャーで無いファイルの項目を確定すると_理由が状態に入る() throws {
    let store = try TemporaryStore()
    let history = try History.open(path: store.path)
    let path = store.directory.appendingPathComponent("nothing.txt").path
    try history.addFiles(paths: [path], copiedAt: Date())
    let launcher = Launcher(history: history, snippets: nil, appUsage: nil)
    launcher.setQuery(query: "cb")
    _ = launcher.confirm()

    #expect(launcher.confirm() == .nothing)

    #expect(launcher.state().confirmationFailure == .filesNotFound(missing: [path], total: 1))
}
