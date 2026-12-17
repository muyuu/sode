import AppKit
import SodeCore
import Testing
import UniformTypeIdentifiers

@testable import SodeKit

private func at(_ seconds: TimeInterval) -> Date {
    Date(timeIntervalSince1970: seconds)
}

/// 捨てるときに消える保存先とファイルの置き場所を持つ履歴と、それを選ぶ一覧。
@MainActor
private final class Fixture {
    private let directory: URL

    let history: History

    /// 名前を付けた別のクリップボード。ユーザーのクリップボードには触れない。
    nonisolated(unsafe) let pasteboard = NSPasteboard.withUniqueName()

    let picker: HistoryPicker
    let recorder: HistoryRecorder
    let monitor: ClipboardMonitor

    init() throws {
        directory = FileManager.default.temporaryDirectory
            .appendingPathComponent("sode-\(UUID().uuidString)")
        try FileManager.default.createDirectory(at: directory, withIntermediateDirectories: true)

        history = try History.open(path: directory.appendingPathComponent("history.db").path)
        picker = HistoryPicker(history: history, pasteboard: pasteboard)

        let recorder = HistoryRecorder(history: history)
        self.recorder = recorder
        monitor = ClipboardMonitor(pasteboard: pasteboard) { recorder.record($0, copiedAt: Date()) }
    }

    deinit {
        pasteboard.releaseGlobally()
        try? FileManager.default.removeItem(at: directory)
    }

    func path(_ name: String) -> String {
        directory.appendingPathComponent(name).path.precomposedStringWithCanonicalMapping
    }

    func createFile(_ name: String) -> String {
        FileManager.default.createFile(atPath: path(name), contents: Data())
        return path(name)
    }

    /// 今のクリップボードの内容を、監視に履歴へ入れさせる。
    func recordPasteboard() {
        monitor.poll()
        recorder.waitUntilRecorded()
    }
}

@MainActor
@Test func 画像を確定すると_同じデータの画像がクリップボードに入り_先頭に移る() throws {
    let fixture = try Fixture()
    let png = testImage(.png, width: 3, height: 2)
    try fixture.history.addImage(png: png, copiedAt: at(1))
    try fixture.history.add(text: "a", copiedAt: at(2))
    let ids = fixture.history.entries().map(\.id)
    fixture.picker.open()
    fixture.picker.selectNext()

    let confirmed = try fixture.picker.confirm()

    #expect(confirmed?.id == ids[1])
    #expect(fixture.pasteboard.data(forType: .png) == png)
    #expect(fixture.history.entries().map(\.id) == [ids[1], ids[0]])
}

@MainActor
@Test func ファイルを確定すると_ファイルとしてクリップボードに入り_先頭に移る() throws {
    let fixture = try Fixture()
    let paths = [fixture.createFile("が メモ.txt"), fixture.createFile("a#1%.png")]
    try fixture.history.addFiles(paths: paths, copiedAt: at(1))
    try fixture.history.add(text: "a", copiedAt: at(2))
    let ids = fixture.history.entries().map(\.id)
    fixture.picker.open()
    fixture.picker.selectNext()

    let confirmed = try fixture.picker.confirm()

    #expect(confirmed?.id == ids[1])
    #expect(fixture.pasteboard.filePaths == paths)
    #expect(fixture.history.entries().map(\.id) == [ids[1], ids[0]])
}

@MainActor
@Test func 確定で書いた画像とファイルを監視がもう一度入れても_項目は増えず_並びも変わらない() throws {
    let fixture = try Fixture()
    let tiff = testImage(.tiff, width: 3, height: 2)
    fixture.pasteboard.clearContents()
    fixture.pasteboard.setData(tiff, forType: .tiff)
    fixture.recordPasteboard()
    fixture.pasteboard.setFiles(paths: [fixture.createFile("が.txt")])
    fixture.recordPasteboard()
    let ids = fixture.history.entries().map(\.id)
    #expect(ids.count == 2)

    fixture.picker.open()
    fixture.picker.selectNext()
    _ = try fixture.picker.confirm()
    fixture.recordPasteboard()
    #expect(fixture.history.entries().map(\.id) == [ids[1], ids[0]])

    fixture.picker.open()
    fixture.picker.selectNext()
    _ = try fixture.picker.confirm()
    fixture.recordPasteboard()
    #expect(fixture.history.entries().map(\.id) == ids)
}

@MainActor
@Test func 無いファイルがあるときは_一部だけでも確定できず_クリップボードも履歴も変わらない() throws {
    let fixture = try Fixture()
    let paths = [fixture.createFile("a.txt"), fixture.path("b.txt"), fixture.path("b.txt/c.txt")]
    try fixture.history.addFiles(paths: paths, copiedAt: at(1))
    try fixture.history.add(text: "a", copiedAt: at(2))
    let before = fixture.history.entries()
    let changeCount = fixture.pasteboard.changeCount
    fixture.picker.open()
    fixture.picker.selectNext()

    #expect(
        throws: HistoryPicker.ConfirmationFailure.filesNotFound(
            missing: Array(paths[1...]), total: 3)
    ) {
        try fixture.picker.confirm()
    }

    #expect(fixture.pasteboard.changeCount == changeCount)
    #expect(fixture.history.entries() == before)
}

@MainActor
@Test func フォルダと_リンク先の無いリンクは_あるものとして確定できる() throws {
    let fixture = try Fixture()
    let paths = [fixture.path("folder"), fixture.path("link")]
    try FileManager.default.createDirectory(atPath: paths[0], withIntermediateDirectories: false)
    try FileManager.default.createSymbolicLink(
        atPath: paths[1], withDestinationPath: fixture.path("nothing"))
    try fixture.history.addFiles(paths: paths, copiedAt: at(1))
    fixture.picker.open()

    _ = try fixture.picker.confirm()

    #expect(fixture.pasteboard.filePaths == paths)
}

@MainActor
@Test func 画像のデータを読めないときは_確定できない() throws {
    let fixture = try Fixture()
    try fixture.history.addImage(png: testImage(.png, width: 3, height: 2), copiedAt: at(1))
    fixture.picker.open()
    let changeCount = fixture.pasteboard.changeCount

    try fixture.history.clear()

    #expect(throws: HistoryPicker.ConfirmationFailure.imageUnreadable) {
        try fixture.picker.confirm()
    }
    #expect(fixture.pasteboard.changeCount == changeCount)
}
