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

/// 幅と高さが `width`・`height` で、続きが `body` の PNG の先頭部分。
/// 履歴は PNG を先頭の IHDR までしか読まないので、画像としては完全でなくてよい。
private func png(width: UInt32, height: UInt32, body: [UInt8] = [1, 2, 3]) -> Data {
    var data = Data([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13])
    data.append(contentsOf: Array("IHDR".utf8))
    withUnsafeBytes(of: width.bigEndian) { data.append(contentsOf: $0) }
    withUnsafeBytes(of: height.bigEndian) { data.append(contentsOf: $0) }
    data.append(contentsOf: body)

    return data
}

@Test func テキストと画像とファイルの項目を_内容ごとに取得できる() throws {
    let store = try TemporaryStore()
    let history = try History.open(path: store.path)
    let image = png(width: 3, height: 2)

    try history.add(text: "a", copiedAt: at(1))
    try history.addImage(png: image, copiedAt: at(2))
    try history.addFiles(paths: ["/tmp/a.txt", "/tmp/b.txt"], copiedAt: at(3))

    let entries = history.entries()
    #expect(
        entries.map(\.content) == [
            .files(paths: ["/tmp/a.txt", "/tmp/b.txt"]),
            .image(width: 3, height: 2, byteSize: UInt64(image.count)),
            .text(text: "a"),
        ])
    #expect(texts(entries) == ["", "", "a"])
    #expect(entries.map(\.copiedAt) == [at(3), at(2), at(1)])
}

@Test func 画像のデータは_項目ごとに取れ_開き直しても残る() throws {
    let store = try TemporaryStore()
    let image = png(width: 3, height: 2)
    let before: [Entry]
    do {
        let history = try History.open(path: store.path)
        try history.addImage(png: image, copiedAt: at(1))
        try history.add(text: "a", copiedAt: at(2))
        before = history.entries()
    }

    let reopened = try History.open(path: store.path)

    #expect(reopened.entries() == before)
    #expect(try reopened.imageData(id: before[1].id) == image)
    #expect(throws: HistoryError.EntryNotFound) {
        try reopened.imageData(id: before[0].id)
    }
}

@Test func 同じ内容の画像とファイルを追加すると_項目を増やさず先頭に移す() throws {
    let store = try TemporaryStore()
    let history = try History.open(path: store.path)
    try history.addImage(png: png(width: 3, height: 2), copiedAt: at(1))
    try history.addFiles(paths: ["/tmp/a.txt"], copiedAt: at(2))
    let ids = history.entries().map(\.id)

    try history.addImage(png: png(width: 3, height: 2), copiedAt: at(3))
    #expect(history.entries().map(\.id) == [ids[1], ids[0]])

    try history.addFiles(paths: ["/tmp/a.txt"], copiedAt: at(4))
    #expect(history.entries().map(\.id) == ids)
}

@Test func 上限を超える大きさの画像は_大きすぎるエラーになる() throws {
    let store = try TemporaryStore()
    let history = try History.open(path: store.path)
    let tooLarge = png(width: 1, height: 1, body: [UInt8](repeating: 0, count: 20 * 1024 * 1024))

    #expect(throws: HistoryError.ImageTooLarge(maxBytes: 20 * 1024 * 1024)) {
        try history.addImage(png: tooLarge, copiedAt: at(1))
    }
    #expect(history.entries().isEmpty)
}

@Test func png_でないデータの画像は_画像として読めないエラーになる() throws {
    let store = try TemporaryStore()
    let history = try History.open(path: store.path)

    #expect(throws: HistoryError.InvalidImage) {
        try history.addImage(png: Data("not a png".utf8), copiedAt: at(1))
    }
}

@Test func 検索では_ファイルはパスで一致し_画像は語があれば一致しない() throws {
    let store = try TemporaryStore()
    let history = try History.open(path: store.path)
    try history.add(text: "report", copiedAt: at(1))
    try history.addImage(png: png(width: 3, height: 2), copiedAt: at(2))
    try history.addFiles(paths: ["/Users/me/Report.pdf"], copiedAt: at(3))

    #expect(
        history.search(query: "report").map(\.content) == [
            .files(paths: ["/Users/me/Report.pdf"]),
            .text(text: "report"),
        ])
    #expect(history.search(query: " ").count == 3)
}

@Test func 画像とファイルの項目も_削除と全消去ができる() throws {
    let store = try TemporaryStore()
    let history = try History.open(path: store.path)
    try history.addImage(png: png(width: 3, height: 2), copiedAt: at(1))
    try history.addFiles(paths: ["/tmp/a.txt"], copiedAt: at(2))
    let idOfImage = history.entries()[1].id

    try history.remove(id: idOfImage)
    #expect(history.entries().map(\.content) == [.files(paths: ["/tmp/a.txt"])])
    #expect(throws: HistoryError.EntryNotFound) {
        try history.imageData(id: idOfImage)
    }

    try history.clear()
    #expect(history.entries().isEmpty)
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
