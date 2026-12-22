import Foundation
import Testing

@testable import FolderPlugin

private let downloads = URL(filePath: "/Users/someone/Downloads", directoryHint: .isDirectory)
private let desktop = URL(filePath: "/Users/someone/Desktop", directoryHint: .isDirectory)
private let projects = URL(filePath: "/Users/someone/Projects", directoryHint: .isDirectory)
private let shared = URL(filePath: "/Volumes/Shared", directoryHint: .isDirectory)

@MainActor
private func makeFolders(_ settings: FakeSettings) -> OpenFolders {
    OpenFolders(settings: settings, defaults: [downloads, desktop])
}

@MainActor
@Test func 保存が無いときは_既定のフォルダを並べる() {
    #expect(makeFolders(FakeSettings()).folders == [downloads, desktop])
}

@MainActor
@Test func 空の登録を保存したら_空のまま読む() {
    let settings = FakeSettings()
    let folders = makeFolders(settings)

    folders.remove(downloads)
    folders.remove(desktop)

    #expect(folders.folders.isEmpty)
    #expect(makeFolders(settings).folders.isEmpty)
}

@MainActor
@Test func 追加したフォルダは末尾に並び_保存される() {
    let settings = FakeSettings()
    let folders = makeFolders(settings)

    folders.add(projects)
    folders.add(shared)

    #expect(folders.folders == [downloads, desktop, projects, shared])
    #expect(makeFolders(settings).folders == [downloads, desktop, projects, shared])
}

@MainActor
@Test func 登録済みのフォルダは_書き方が違っても_もう一度追加しても増えない() {
    let folders = makeFolders(FakeSettings())

    folders.add(URL(filePath: "/Users/someone/Downloads", directoryHint: .notDirectory))
    folders.add(URL(filePath: "/Users/someone/Desktop/../Downloads/"))

    #expect(folders.folders == [downloads, desktop])
}

@MainActor
@Test func 削除すると登録から外れ_保存される() {
    let settings = FakeSettings()
    let folders = makeFolders(settings)

    folders.remove(downloads)

    #expect(folders.folders == [desktop])
    #expect(makeFolders(settings).folders == [desktop])
}

@MainActor
@Test func 読めない値が保存されているときは_既定を使う() {
    let settings = FakeSettings()
    settings.save(["path": "/Users"], for: "folders")

    #expect(makeFolders(settings).folders == [downloads, desktop])
}

@MainActor
@Test func 登録が変わったときだけ_変わったことを知らせる() {
    let folders = makeFolders(FakeSettings())
    var changes = 0
    folders.onChange = { changes += 1 }

    folders.add(projects)
    folders.add(projects)
    folders.remove(shared)
    folders.remove(downloads)

    #expect(changes == 2)
}

@Test func フォルダには問題が無い() throws {
    let directory = FileManager.default.temporaryDirectory.appending(
        path: "sode-tests-\(UUID().uuidString)", directoryHint: .isDirectory)
    try FileManager.default.createDirectory(at: directory, withIntermediateDirectories: true)
    defer { try? FileManager.default.removeItem(at: directory) }

    #expect(FolderProblem.check(directory) == nil)
}

@Test func 無いパスは_見つからない() {
    let missing = FileManager.default.temporaryDirectory.appending(
        path: "sode-tests-\(UUID().uuidString)", directoryHint: .isDirectory)

    #expect(FolderProblem.check(missing) == .notFound)
}

@Test func ファイルのパスは_フォルダでない() throws {
    let file = FileManager.default.temporaryDirectory.appending(
        path: "sode-tests-\(UUID().uuidString).txt", directoryHint: .notDirectory)
    try Data("x".utf8).write(to: file)
    defer { try? FileManager.default.removeItem(at: file) }

    #expect(FolderProblem.check(file) == .notFolder)
}
