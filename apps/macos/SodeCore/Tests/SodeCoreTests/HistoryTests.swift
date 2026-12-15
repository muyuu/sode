import Foundation
import SodeCore
import Testing

/// 捨てるときに消える、テスト用の保存先。
private final class TemporaryStore {
    let directory: URL

    var path: String { directory.appendingPathComponent("history.db").path }

    init() throws {
        directory = FileManager.default.temporaryDirectory
            .appendingPathComponent("sode-\(UUID().uuidString)")
        try FileManager.default.createDirectory(at: directory, withIntermediateDirectories: true)
    }

    deinit {
        try? FileManager.default.removeItem(at: directory)
    }
}

private func at(_ seconds: TimeInterval) -> Date {
    Date(timeIntervalSince1970: seconds)
}

private func texts(_ entries: [Entry]) -> [String] {
    entries.map(\.text)
}

/// `texts` を先頭から順に追加した履歴。後ろのものほど新しい。
private func history(in store: TemporaryStore, of texts: [String]) throws -> History {
    let history = try History.open(path: store.path)
    for (i, text) in texts.enumerated() {
        try history.add(text: text, copiedAt: at(TimeInterval(i)))
    }

    return history
}

@Test func 保存先が無いときは_作って空の履歴を開く() throws {
    let store = try TemporaryStore()

    let history = try History.open(path: store.path)

    #expect(history.entries().isEmpty)
    #expect(FileManager.default.fileExists(atPath: store.path))
}

@Test func 追加した項目を_新しい順に取得できる() throws {
    let store = try TemporaryStore()
    let history = try History.open(path: store.path)

    try history.add(text: "a", copiedAt: at(1))
    try history.add(text: "b", copiedAt: at(2))

    let entries = history.entries()
    #expect(texts(entries) == ["b", "a"])
    #expect(entries.map(\.copiedAt) == [at(2), at(1)])
    #expect(entries[0].id != entries[1].id)
}

@Test func 追加した項目は_開き直しても残る() throws {
    let store = try TemporaryStore()
    let before = try history(in: store, of: ["a", "b"]).entries()

    let reopened = try History.open(path: store.path)

    #expect(reopened.entries() == before)
}

@Test func 上限を指定して開くと_超えた古い項目から消える() throws {
    let store = try TemporaryStore()
    let history = try History.openWithLimit(path: store.path, limit: 2)

    try history.add(text: "a", copiedAt: at(1))
    try history.add(text: "b", copiedAt: at(2))
    try history.add(text: "c", copiedAt: at(3))

    #expect(texts(history.entries()) == ["c", "b"])
}

@Test func 検索すると_語をすべて含む項目だけを取得できる() throws {
    let store = try TemporaryStore()
    let history = try history(in: store, of: ["git commit", "git push origin", "Commit log"])

    #expect(texts(history.search(query: "commit")) == ["Commit log", "git commit"])
    #expect(texts(history.search(query: "origin git")) == ["git push origin"])
    #expect(history.search(query: "") == history.entries())
}

@Test func 項目を_1_件削除できる() throws {
    let store = try TemporaryStore()
    let history = try history(in: store, of: ["a", "b"])
    let idOfA = history.entries()[1].id

    try history.remove(id: idOfA)

    #expect(texts(history.entries()) == ["b"])
}

@Test func 無い項目の削除は_項目が無いエラーになる() throws {
    let store = try TemporaryStore()
    let history = try history(in: store, of: ["a"])
    let idOfA = history.entries()[0].id
    try history.remove(id: idOfA)

    #expect(throws: HistoryError.EntryNotFound) {
        try history.remove(id: idOfA)
    }
}

@Test func 履歴を全部消せる() throws {
    let store = try TemporaryStore()
    let history = try history(in: store, of: ["a", "b"])

    try history.clear()

    #expect(history.entries().isEmpty)
}

@Test func 保存先を読めないときは_保存先を使えないエラーになる() throws {
    let store = try TemporaryStore()

    let error = #expect(throws: HistoryError.self) {
        try History.open(path: store.directory.path)
    }

    guard case .StorageUnavailable(let message) = error else {
        Issue.record("StorageUnavailable ではない: \(String(describing: error))")
        return
    }
    #expect(!message.isEmpty)
}

@Test func 保存先が履歴のファイルでないときは_壊れているエラーになる() throws {
    let store = try TemporaryStore()
    try String(repeating: "これは履歴のファイルではない", count: 100)
        .write(toFile: store.path, atomically: true, encoding: .utf8)

    let error = #expect(throws: HistoryError.self) {
        try History.open(path: store.path)
    }

    guard case .StorageCorrupted = error else {
        Issue.record("StorageCorrupted ではない: \(String(describing: error))")
        return
    }
}

@Test func 別のスレッドから同時に呼べる() async throws {
    let store = try TemporaryStore()
    let history = try History.open(path: store.path)

    await withTaskGroup(of: Void.self) { group in
        for i in 0..<50 {
            group.addTask {
                try? history.add(text: "\(i)", copiedAt: at(TimeInterval(i)))
            }
        }
    }

    #expect(history.entries().count == 50)
}
