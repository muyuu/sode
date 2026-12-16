import Foundation
import Testing

@testable import SodeKit

/// 捨てるときに消える、アプリの置き場所。
private final class Places {
    let root: URL

    init() throws {
        root = FileManager.default.temporaryDirectory
            .appendingPathComponent("sode-\(UUID().uuidString)")
        try FileManager.default.createDirectory(at: root, withIntermediateDirectories: true)
    }

    deinit {
        try? FileManager.default.removeItem(at: root)
    }

    /// `path` に、アプリのバンドルの形のディレクトリを作る。
    @discardableResult
    func makeApp(_ path: String, info: [String: String] = [:]) throws -> URL {
        let app = root.appendingPathComponent(path)
        let contents = app.appendingPathComponent("Contents")
        try FileManager.default.createDirectory(at: contents, withIntermediateDirectories: true)

        let plist = try PropertyListSerialization.data(
            fromPropertyList: info, format: .xml, options: 0)
        try plist.write(to: contents.appendingPathComponent("Info.plist"))

        return app
    }

    func scan(_ directories: String...) -> [Application] {
        InstalledApplications.scan(directories.map { root.appendingPathComponent($0) })
    }
}

@Test func 置き場所の直下のアプリを_名前の順に見つける() throws {
    let places = try Places()
    try places.makeApp("Applications/Notes.app")
    try places.makeApp("Applications/Calendar.app")

    let found = places.scan("Applications")

    #expect(found.map(\.name) == ["Calendar", "Notes"])
    #expect(found.map(\.url.lastPathComponent) == ["Calendar.app", "Notes.app"])
}

@Test func 下位のフォルダのアプリも見つける() throws {
    let places = try Places()
    try places.makeApp("Applications/Utilities/Terminal.app")
    try places.makeApp("Applications/Vendor/Suite/Tool.app")

    let found = places.scan("Applications")

    #expect(found.map(\.name) == ["Terminal", "Tool"])
}

@Test func 深すぎるフォルダと_アプリの中と_隠しファイルは見ない() throws {
    let places = try Places()
    try places.makeApp("Applications/a/b/c/Deep.app")
    try places.makeApp("Applications/Outer.app/Contents/Helpers/Inner.app")
    try places.makeApp("Applications/.Hidden.app")

    let found = places.scan("Applications")

    #expect(found.map(\.name) == ["Outer"])
}

@Test func 複数の置き場所を合わせ_無い置き場所は飛ばす() throws {
    let places = try Places()
    try places.makeApp("System/Mail.app")
    try places.makeApp("User/Editor.app")

    let found = places.scan("System", "Missing", "User")

    #expect(found.map(\.name) == ["Editor", "Mail"])
}

@Test func 置き場所にアプリそのものを指定できる() throws {
    let places = try Places()
    try places.makeApp("CoreServices/Finder.app")
    try places.makeApp("CoreServices/Dock.app")

    let found = places.scan("CoreServices/Finder.app")

    #expect(found.map(\.name) == ["Finder"])
}

@Test func バンドルに書かれた名前も_絞り込みに使う名前になる() throws {
    let places = try Places()
    try places.makeApp(
        "Applications/zoom.us.app",
        info: ["CFBundleName": "Zoom", "CFBundleDisplayName": "Zoom Workplace"])
    try places.makeApp("Applications/Plain.app", info: ["CFBundleName": "Plain"])

    let found = places.scan("Applications")

    #expect(found.map(\.name) == ["Plain", "zoom.us"])
    #expect(found[0].otherNames.isEmpty)
    #expect(Set(found[1].otherNames) == ["Zoom", "Zoom Workplace"])
}

@Test func リンクで置かれたアプリも見つけ_同じアプリは_1_つにまとめる() throws {
    let places = try Places()
    let real = try places.makeApp("Cryptex/Safari.app")
    try FileManager.default.createDirectory(
        at: places.root.appendingPathComponent("Applications"), withIntermediateDirectories: true)
    try FileManager.default.createSymbolicLink(
        at: places.root.appendingPathComponent("Applications/Safari.app"),
        withDestinationURL: real)

    let found = places.scan("Applications", "Cryptex")

    #expect(found.map(\.name) == ["Safari"])
    #expect(found[0].url.path.hasSuffix("/Applications/Safari.app"))
}

@MainActor
@Test func 取り直すと_入ったアプリと消えたアプリに追従する() async throws {
    let places = try Places()
    let old = try places.makeApp("Applications/Old.app")
    let installed = InstalledApplications(
        directories: [places.root.appendingPathComponent("Applications")])
    #expect(installed.applications.isEmpty)

    await installed.refresh()
    #expect(installed.applications.map(\.name) == ["Old"])

    try FileManager.default.removeItem(at: old)
    try places.makeApp("Applications/New.app")
    await installed.refresh()

    #expect(installed.applications.map(\.name) == ["New"])
}
