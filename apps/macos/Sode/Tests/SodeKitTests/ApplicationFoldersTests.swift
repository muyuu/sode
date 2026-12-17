import Foundation
import Testing

@testable import SodeKit

private let tools = URL(filePath: "/Users/someone/Tools", directoryHint: .isDirectory)
private let games = URL(filePath: "/Volumes/Games", directoryHint: .isDirectory)

@MainActor
@Test func 最初は_フォルダが登録されていない() {
    #expect(ApplicationFolders(storage: FakePreferenceStorage()).folders.isEmpty)
}

@MainActor
@Test func 追加したフォルダは_追加した順に並び_作り直しても残る() {
    let storage = FakePreferenceStorage()
    let folders = ApplicationFolders(storage: storage)

    folders.add(tools)
    folders.add(games)

    #expect(folders.folders == [tools, games])
    #expect(ApplicationFolders(storage: storage).folders == [tools, games])
}

@MainActor
@Test func 削除したフォルダは_作り直しても戻らない() {
    let storage = FakePreferenceStorage()
    let folders = ApplicationFolders(storage: storage)
    folders.add(tools)
    folders.add(games)

    folders.remove(tools)

    #expect(folders.folders == [games])
    #expect(ApplicationFolders(storage: storage).folders == [games])
}

@MainActor
@Test func 同じフォルダは_書き方が違っても_1_つだけ登録される() {
    let folders = ApplicationFolders(storage: FakePreferenceStorage())

    folders.add(tools)
    folders.add(URL(filePath: "/Users/someone/Tools", directoryHint: .notDirectory))
    folders.add(URL(filePath: "/Users/someone/Games/../Tools/"))

    #expect(folders.folders == [tools])
}

@MainActor
@Test func 読めない値が保存されているときは_登録が無いものとして扱う() throws {
    let storage = FakePreferenceStorage()
    ApplicationFolders(storage: storage).add(tools)
    let key = try #require(storage.values.keys.first)

    for value in ["文字列", [1, 2], ["path": "/Users"]] as [Any] {
        storage.values[key] = value

        #expect(ApplicationFolders(storage: storage).folders.isEmpty, "\(value)")
    }
}

@MainActor
@Test func UserDefaultsに保存したフォルダを読める() throws {
    let suite = "sode-tests-\(UUID().uuidString)"
    let defaults = try #require(UserDefaults(suiteName: suite))
    defer { defaults.removePersistentDomain(forName: suite) }

    ApplicationFolders(storage: defaults).add(tools)

    #expect(ApplicationFolders(storage: defaults).folders == [tools])
}
