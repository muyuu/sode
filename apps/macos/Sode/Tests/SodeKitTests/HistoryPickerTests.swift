import Foundation
import SodeCore
import Testing

@testable import SodeKit

/// 捨てるときに消える保存先の履歴と、それを選ぶ一覧。
@MainActor
private final class Fixture {
    private let directory: URL

    let history: History
    let pasteboard = FakePasteboard()
    let picker: HistoryPicker

    /// `texts` を先頭から順に追加した履歴で作る。後ろのものほど新しい。
    init(_ texts: [String]) throws {
        directory = FileManager.default.temporaryDirectory
            .appendingPathComponent("sode-\(UUID().uuidString)")
        try FileManager.default.createDirectory(at: directory, withIntermediateDirectories: true)

        history = try History.open(path: directory.appendingPathComponent("history.db").path)
        for (i, text) in texts.enumerated() {
            try history.add(text: text, copiedAt: Date(timeIntervalSince1970: TimeInterval(i)))
        }

        picker = HistoryPicker(history: history, pasteboard: pasteboard)
    }

    deinit {
        try? FileManager.default.removeItem(at: directory)
    }

    var shown: [String] { picker.entries.map(\.text) }

    var selectedText: String? { picker.selectedIndex.map { picker.entries[$0].text } }
}

@MainActor
@Test func 開くと_履歴が新しい順に並び_先頭が選ばれている() throws {
    let fixture = try Fixture(["a", "b", "c"])

    fixture.picker.open()

    #expect(fixture.shown == ["c", "b", "a"])
    #expect(fixture.selectedText == "c")
    #expect(fixture.picker.emptyReason == nil)
}

@MainActor
@Test func 開いた後に履歴へ入った項目は_開き直すと並ぶ() throws {
    let fixture = try Fixture(["a"])
    fixture.picker.open()

    try fixture.history.add(text: "b", copiedAt: Date())
    fixture.picker.open()

    #expect(fixture.shown == ["b", "a"])
}

@MainActor
@Test func 上下で選択が動き_端では止まる() throws {
    let fixture = try Fixture(["a", "b", "c"])
    fixture.picker.open()

    fixture.picker.selectPrevious()
    #expect(fixture.selectedText == "c")

    fixture.picker.selectNext()
    #expect(fixture.selectedText == "b")

    fixture.picker.selectNext()
    fixture.picker.selectNext()
    #expect(fixture.selectedText == "a")

    fixture.picker.selectPrevious()
    #expect(fixture.selectedText == "b")
}

@MainActor
@Test func 位置を指定して選べる_範囲の外は無視する() throws {
    let fixture = try Fixture(["a", "b", "c"])
    fixture.picker.open()

    fixture.picker.select(at: 2)
    #expect(fixture.selectedText == "a")

    fixture.picker.select(at: 3)
    fixture.picker.select(at: -1)
    #expect(fixture.selectedText == "a")
}

@MainActor
@Test func 検索語を入れると_一覧が絞られ_先頭が選ばれる() throws {
    let fixture = try Fixture(["apple pie", "banana", "pineapple"])
    fixture.picker.open()
    fixture.picker.selectNext()

    fixture.picker.setQuery("APPLE")

    #expect(fixture.picker.query == "APPLE")
    #expect(fixture.shown == ["pineapple", "apple pie"])
    #expect(fixture.selectedText == "pineapple")
}

@MainActor
@Test func 検索語を消すと_全件に戻る() throws {
    let fixture = try Fixture(["apple", "banana"])
    fixture.picker.open()
    fixture.picker.setQuery("apple")

    fixture.picker.setQuery("")

    #expect(fixture.shown == ["banana", "apple"])
}

@MainActor
@Test func 開き直すと_検索語と選択は元に戻る() throws {
    let fixture = try Fixture(["apple", "banana", "cherry"])
    fixture.picker.open()
    fixture.picker.setQuery("an")
    fixture.picker.open()
    fixture.picker.selectNext()

    fixture.picker.open()

    #expect(fixture.picker.query == "")
    #expect(fixture.shown == ["cherry", "banana", "apple"])
    #expect(fixture.selectedText == "cherry")
}

@MainActor
@Test func 履歴が空のときは_空であることが分かる() throws {
    let fixture = try Fixture([])

    fixture.picker.open()

    #expect(fixture.shown.isEmpty)
    #expect(fixture.picker.selectedIndex == nil)
    #expect(fixture.picker.emptyReason == .noHistory)
}

@MainActor
@Test func 履歴が空のときは_検索語を入れても_空であることが分かる() throws {
    let fixture = try Fixture([])
    fixture.picker.open()

    fixture.picker.setQuery("a")

    #expect(fixture.picker.emptyReason == .noHistory)
}

@MainActor
@Test func 検索に一致する項目が無いときは_一致が無いことが分かる() throws {
    let fixture = try Fixture(["apple"])
    fixture.picker.open()

    fixture.picker.setQuery("cherry")

    #expect(fixture.shown.isEmpty)
    #expect(fixture.picker.selectedIndex == nil)
    #expect(fixture.picker.emptyReason == .noMatch)
}

@MainActor
@Test func 項目が無い間は_上下も確定も何もしない() throws {
    let fixture = try Fixture(["apple"])
    fixture.picker.open()
    fixture.picker.setQuery("cherry")

    fixture.picker.selectNext()
    fixture.picker.selectPrevious()
    let confirmed = try fixture.picker.confirm()

    #expect(confirmed == nil)
    #expect(fixture.pasteboard.changeCount == 0)
    #expect(fixture.history.entries().map(\.text) == ["apple"])
}

@MainActor
@Test func 確定すると_選んだ項目がクリップボードに入る() throws {
    let fixture = try Fixture(["a", "b\nc", "d"])
    fixture.picker.open()
    fixture.picker.selectNext()

    let confirmed = try fixture.picker.confirm()

    #expect(confirmed?.text == "b\nc")
    #expect(fixture.pasteboard.plainText == "b\nc")
}

@MainActor
@Test func 確定した項目は_識別子を保ったまま履歴の先頭に移る() throws {
    let fixture = try Fixture(["a", "b", "c"])
    let idOfA = fixture.history.entries()[2].id
    fixture.picker.open()
    fixture.picker.select(at: 2)

    _ = try fixture.picker.confirm()

    let entries = fixture.history.entries()
    #expect(entries.map(\.text) == ["a", "c", "b"])
    #expect(entries[0].id == idOfA)
}

@MainActor
@Test func 確定で書いた内容を監視がもう一度入れても_履歴の並びは変わらない() throws {
    let fixture = try Fixture(["a", "b", "c"])
    let recorder = HistoryRecorder(history: fixture.history)
    let monitor = ClipboardMonitor(pasteboard: fixture.pasteboard) {
        recorder.record($0, copiedAt: Date())
    }
    fixture.picker.open()
    fixture.picker.select(at: 2)

    _ = try fixture.picker.confirm()
    monitor.poll()
    recorder.waitUntilRecorded()

    #expect(fixture.history.entries().map(\.text) == ["a", "c", "b"])
}

@MainActor
@Test func 絞り込んだ一覧で確定しても_選んだ項目が先頭に移る() throws {
    let fixture = try Fixture(["apple pie", "banana", "pineapple"])
    fixture.picker.open()
    fixture.picker.setQuery("apple")
    fixture.picker.selectNext()

    let confirmed = try fixture.picker.confirm()

    #expect(confirmed?.text == "apple pie")
    #expect(fixture.history.entries().map(\.text) == ["apple pie", "pineapple", "banana"])
}
