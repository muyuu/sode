import Foundation
import Testing

@testable import AppPlugin

private let tools = URL(filePath: "/Users/someone/Tools", directoryHint: .isDirectory)
private let games = URL(filePath: "/Volumes/Games", directoryHint: .isDirectory)

@MainActor
@Test func 最初は_フォルダが登録されていない() {
    #expect(ApplicationFolders(settings: FakeSettings()).folders.isEmpty)
}

@MainActor
@Test func 追加したフォルダは_追加した順に並び_作り直しても残る() {
    let settings = FakeSettings()
    let folders = ApplicationFolders(settings: settings)

    folders.add(tools)
    folders.add(games)

    #expect(folders.folders == [tools, games])
    #expect(ApplicationFolders(settings: settings).folders == [tools, games])
}

@MainActor
@Test func 削除したフォルダは_作り直しても戻らない() {
    let settings = FakeSettings()
    let folders = ApplicationFolders(settings: settings)
    folders.add(tools)
    folders.add(games)

    folders.remove(tools)

    #expect(folders.folders == [games])
    #expect(ApplicationFolders(settings: settings).folders == [games])
}

@MainActor
@Test func 同じフォルダは_書き方が違っても_1_つだけ登録される() {
    let folders = ApplicationFolders(settings: FakeSettings())

    folders.add(tools)
    folders.add(URL(filePath: "/Users/someone/Tools", directoryHint: .notDirectory))
    folders.add(URL(filePath: "/Users/someone/Games/../Tools/"))

    #expect(folders.folders == [tools])
}

@MainActor
@Test func 読めない値が保存されているときは_登録が無いものとして扱う() {
    let settings = FakeSettings()
    settings.save(["path": "/Users"], for: "folders")

    #expect(ApplicationFolders(settings: settings).folders.isEmpty)
}
