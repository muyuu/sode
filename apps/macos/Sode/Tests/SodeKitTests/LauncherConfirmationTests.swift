import AppKit
import SodeCore
import Testing

@testable import SodeKit

private func at(_ seconds: TimeInterval) -> Date {
    Date(timeIntervalSince1970: seconds)
}

/// 捨てるときに消える保存先とファイルの置き場所を持つ履歴とスニペット、それを使うランチャー、
/// 確定で書いたものを履歴に入れる監視。
@MainActor
private final class Fixture<Board: SodeKit.Pasteboard> {
    private let directory: URL

    let history: History
    let snippets: Snippets
    let pasteboard: Board
    let launcher: Launcher
    let recorder: HistoryRecorder
    let monitor: ClipboardMonitor

    init(pasteboard: Board) throws {
        directory = FileManager.default.temporaryDirectory
            .appendingPathComponent("sode-\(UUID().uuidString)")
        try FileManager.default.createDirectory(at: directory, withIntermediateDirectories: true)

        history = try History.open(path: directory.appendingPathComponent("history.db").path)
        snippets = try Snippets.open(path: directory.appendingPathComponent("snippets.db").path)
        self.pasteboard = pasteboard
        launcher = Launcher(history: history, snippets: snippets, appUsage: nil)

        let recorder = HistoryRecorder(history: history)
        self.recorder = recorder
        monitor = ClipboardMonitor(pasteboard: pasteboard) { recorder.record($0, copiedAt: Date()) }
    }

    deinit {
        try? FileManager.default.removeItem(at: directory)
    }

    func path(_ name: String) -> String {
        directory.appendingPathComponent(name).path.precomposedStringWithCanonicalMapping
    }

    func createFile(_ name: String) -> String {
        FileManager.default.createFile(atPath: path(name), contents: Data())
        return path(name)
    }

    /// 最初の状態から、`keyword` で一覧に入り、上から `index` 番目を確定する。
    @discardableResult
    func confirm(in keyword: String, at index: UInt32 = 0) -> LauncherOutcome {
        launcher.open()
        launcher.setQuery(query: keyword)
        _ = launcher.confirm()
        launcher.select(index: index)

        return launcher.confirm(writingTo: pasteboard)
    }

    /// 今のクリップボードの内容を、監視に履歴へ入れさせる。
    func recordPasteboard() {
        monitor.poll()
        recorder.waitUntilRecorded()
    }
}

/// 名前を付けた別のクリップボードを使う。ユーザーのクリップボードには触れない。
@MainActor
private func systemPasteboardFixture() throws -> Fixture<NSPasteboard> {
    try Fixture(pasteboard: NSPasteboard.withUniqueName())
}

@MainActor
@Test func 履歴の項目と式の結果は_履歴に残さない印を付けずにクリップボードに入る() throws {
    let fixture = try Fixture(pasteboard: FakePasteboard())
    try fixture.history.add(text: "a", copiedAt: at(1))

    #expect(fixture.confirm(in: "cb") == .finished(action: .pasteClipboard))
    #expect(fixture.pasteboard.plainText == "a")
    #expect(!fixture.pasteboard.isExcludedFromHistory)

    fixture.launcher.open()
    fixture.launcher.setQuery(query: "1+1")
    #expect(fixture.launcher.confirm(writingTo: fixture.pasteboard) == .finished(action: nil))
    #expect(fixture.pasteboard.plainText == "2")
    #expect(!fixture.pasteboard.isExcludedFromHistory)
}

@MainActor
@Test func 確定したスニペットの本文は_履歴に入らない() throws {
    let fixture = try systemPasteboardFixture()
    defer { fixture.pasteboard.releaseGlobally() }
    try fixture.history.add(text: "h", copiedAt: at(1))
    _ = try fixture.snippets.add(name: "a", body: "こんにちは\n\tよろしく\n")

    #expect(fixture.confirm(in: "sp") == .finished(action: .pasteClipboard))
    fixture.recordPasteboard()

    #expect(fixture.pasteboard.plainText == "こんにちは\n\tよろしく\n")
    #expect(fixture.history.entries().map(\.text) == ["h"])
}

@MainActor
@Test func 確定で書いた内容を監視がもう一度入れても_履歴の並びは変わらない() throws {
    let fixture = try Fixture(pasteboard: FakePasteboard())
    for (i, text) in ["a", "b", "c"].enumerated() {
        try fixture.history.add(text: text, copiedAt: at(TimeInterval(i)))
    }

    fixture.confirm(in: "cb", at: 2)
    fixture.recordPasteboard()

    #expect(fixture.history.entries().map(\.text) == ["a", "c", "b"])
}

@MainActor
@Test func 画像を確定すると_同じデータの画像がクリップボードに入り_先頭に移る() throws {
    let fixture = try systemPasteboardFixture()
    defer { fixture.pasteboard.releaseGlobally() }
    let png = testImage(.png, width: 3, height: 2)
    try fixture.history.addImage(png: png, copiedAt: at(1))
    try fixture.history.add(text: "a", copiedAt: at(2))
    let ids = fixture.history.entries().map(\.id)

    #expect(fixture.confirm(in: "cb", at: 1) == .finished(action: .pasteClipboard))

    #expect(fixture.pasteboard.data(forType: .png) == png)
    #expect(fixture.history.entries().map(\.id) == [ids[1], ids[0]])
}

@MainActor
@Test func ファイルを確定すると_ファイルとしてクリップボードに入り_先頭に移る() throws {
    let fixture = try systemPasteboardFixture()
    defer { fixture.pasteboard.releaseGlobally() }
    let paths = [fixture.createFile("が メモ.txt"), fixture.createFile("a#1%.png")]
    try fixture.history.addFiles(paths: paths, copiedAt: at(1))
    try fixture.history.add(text: "a", copiedAt: at(2))
    let ids = fixture.history.entries().map(\.id)

    #expect(fixture.confirm(in: "cb", at: 1) == .finished(action: .pasteClipboard))

    #expect(fixture.pasteboard.filePaths == paths)
    #expect(fixture.history.entries().map(\.id) == [ids[1], ids[0]])
}

@MainActor
@Test func 確定で書いた画像とファイルを監視がもう一度入れても_項目は増えず_並びも変わらない() throws {
    let fixture = try systemPasteboardFixture()
    defer { fixture.pasteboard.releaseGlobally() }
    fixture.pasteboard.clearContents()
    fixture.pasteboard.setData(testImage(.tiff, width: 3, height: 2), forType: .tiff)
    fixture.recordPasteboard()
    fixture.pasteboard.setFiles(paths: [fixture.createFile("が.txt")])
    fixture.recordPasteboard()
    let ids = fixture.history.entries().map(\.id)
    #expect(ids.count == 2)

    fixture.confirm(in: "cb", at: 1)
    fixture.recordPasteboard()
    #expect(fixture.history.entries().map(\.id) == [ids[1], ids[0]])

    fixture.confirm(in: "cb", at: 1)
    fixture.recordPasteboard()
    #expect(fixture.history.entries().map(\.id) == ids)
}
