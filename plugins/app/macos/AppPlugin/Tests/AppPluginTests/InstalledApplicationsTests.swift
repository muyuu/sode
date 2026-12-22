import Foundation
import Testing

@testable import AppPlugin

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
        InstalledApplications.merge(
            directories.map { InstalledApplications.scan(root.appendingPathComponent($0)) })
    }
}

/// 探す場所ごとに、止めておいて、後から終わらせられる探し方。
@MainActor
private final class HeldScans {
    private(set) var started: [URL] = []
    private var waiting: [URL: CheckedContinuation<Void, Never>] = [:]
    private var held: Set<URL> = []

    func hold(_ url: URL) {
        held.insert(url)
    }

    func release(_ url: URL) {
        held.remove(url)
        waiting.removeValue(forKey: url)?.resume()
    }

    func scan(_ url: URL) async -> InstalledApplications.FolderScan {
        started.append(url)
        if held.contains(url) {
            await withCheckedContinuation { waiting[url] = $0 }
        }

        return InstalledApplications.scan(url)
    }

    /// `url` を探し始めて、止まるまで待つ。
    func waitUntilHeld(_ url: URL) async {
        while waiting[url] == nil { await Task.yield() }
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

@Test func システム設定は_ほかの呼び名でも見つかる() throws {
    let places = try Places()
    try places.makeApp(
        "Applications/System Settings.app",
        info: ["CFBundleIdentifier": "com.apple.systempreferences"])

    let found = places.scan("Applications")

    #expect(found.count == 1)
    let names = Set(([found[0].name] + found[0].otherNames).map { $0.lowercased() })
    #expect(
        names.isSuperset(of: [
            "設定", "環境設定", "システム設定", "settings", "system settings", "preferences",
            "system preferences", "prefs",
        ]))
}

@Test func 呼び名を決めていないアプリには_名前を足さない() throws {
    let places = try Places()
    try places.makeApp(
        "Applications/Plain.app", info: ["CFBundleIdentifier": "com.example.plain"])

    #expect(places.scan("Applications").map(\.otherNames) == [[]])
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
    let installed = InstalledApplications { [places.root.appendingPathComponent("Applications")] }
    #expect(installed.applications.isEmpty)

    await installed.refresh()
    #expect(installed.applications.map(\.name) == ["Old"])

    try FileManager.default.removeItem(at: old)
    try places.makeApp("Applications/New.app")
    await installed.refresh()

    #expect(installed.applications.map(\.name) == ["New"])
}

@MainActor
@Test func 並ぶアプリが変わったときだけ_知らせる() async throws {
    let places = try Places()
    try places.makeApp("Applications/A.app")
    let installed = InstalledApplications { [places.root.appendingPathComponent("Applications")] }
    var notified: [[String]] = []
    installed.onChange = { notified.append(installed.applications.map(\.name)) }

    await installed.refresh()
    await installed.refresh()
    try places.makeApp("Applications/B.app")
    await installed.refresh()

    #expect(notified == [["A"], ["A", "B"]])
}

@Test func リンクが循環していても_探し終わる() throws {
    let places = try Places()
    try places.makeApp("Tools/Editor.app")
    try FileManager.default.createSymbolicLink(
        at: places.root.appendingPathComponent("Tools/loop"),
        withDestinationURL: places.root.appendingPathComponent("Tools"))

    let found = places.scan("Tools")

    #expect(found.map(\.name) == ["Editor"])
}

@Test func アプリでないパッケージの中は探さない() throws {
    let places = try Places()
    try places.makeApp("Tools/Library.bundle/Inner.app")
    try places.makeApp("Tools/Folder/Outer.app")

    let found = places.scan("Tools")

    #expect(found.map(\.name) == ["Outer"])
}

@MainActor
@Test func 取り直すと_探す場所の追加と削除に追従する() async throws {
    let places = try Places()
    try places.makeApp("Applications/Mail.app")
    try places.makeApp("Tools/Editor.app")
    let standard = places.root.appendingPathComponent("Applications")
    let tools = places.root.appendingPathComponent("Tools")
    let folders = ApplicationFolders(settings: FakeSettings())
    let installed = InstalledApplications { [standard] + folders.folders }

    await installed.refresh()
    #expect(installed.applications.map(\.name) == ["Mail"])

    folders.add(tools)
    await installed.refresh()
    #expect(installed.applications.map(\.name) == ["Editor", "Mail"])

    folders.remove(folders.folders[0])
    await installed.refresh()
    #expect(installed.applications.map(\.name) == ["Mail"])
}

@MainActor
@Test func 無い場所と読めない場所は_理由が分かり_他の場所のアプリは並ぶ() async throws {
    let places = try Places()
    try places.makeApp("Applications/Mail.app")
    try places.makeApp("Locked/Secret.app")
    let standard = places.root.appendingPathComponent("Applications")
    let missing = places.root.appendingPathComponent("Missing")
    let locked = places.root.appendingPathComponent("Locked")
    try FileManager.default.setAttributes([.posixPermissions: 0], ofItemAtPath: locked.path)
    defer {
        try? FileManager.default.setAttributes([.posixPermissions: 0o700], ofItemAtPath: locked.path)
    }
    let installed = InstalledApplications { [missing, locked, standard] }
    #expect(installed.problem(with: missing) == nil)

    await installed.refresh()

    #expect(installed.applications.map(\.name) == ["Mail"])
    #expect(installed.problem(with: missing) == .notFound)
    #expect(installed.problem(with: locked) == .notReadable)
    #expect(installed.problem(with: standard) == nil)
}

@MainActor
@Test func 探し終わらない場所があっても_先に探した場所のアプリは並ぶ() async throws {
    let places = try Places()
    try places.makeApp("Applications/Mail.app")
    try places.makeApp("Slow/Editor.app")
    let standard = places.root.appendingPathComponent("Applications")
    let slow = places.root.appendingPathComponent("Slow")
    let scans = HeldScans()
    scans.hold(slow)
    let installed = InstalledApplications(
        directories: { [standard, slow] }, scan: { await scans.scan($0) })

    installed.reload()
    await scans.waitUntilHeld(slow)
    #expect(installed.applications.map(\.name) == ["Mail"])

    scans.release(slow)
    await installed.refresh()
    #expect(installed.applications.map(\.name) == ["Editor", "Mail"])
}

@MainActor
@Test func 探している間に場所が増えて_取り直すと_増えた場所のアプリも並ぶ() async throws {
    let places = try Places()
    try places.makeApp("Applications/Mail.app")
    try places.makeApp("Tools/Editor.app")
    let standard = places.root.appendingPathComponent("Applications")
    let tools = places.root.appendingPathComponent("Tools")
    let folders = ApplicationFolders(settings: FakeSettings())
    let scans = HeldScans()
    scans.hold(standard)
    let installed = InstalledApplications(
        directories: { [standard] + folders.folders }, scan: { await scans.scan($0) })

    installed.reload()
    await scans.waitUntilHeld(standard)
    folders.add(tools)
    let refreshed = Task { await installed.refresh() }
    await Task.yield()
    scans.release(standard)
    await refreshed.value

    #expect(installed.applications.map(\.name) == ["Editor", "Mail"])
    #expect(scans.started == [standard, standard, folders.folders[0]])
}
