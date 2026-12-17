import Foundation
import SodeCore
import Testing
import UniformTypeIdentifiers

@testable import SodeKit

private func at(_ seconds: TimeInterval) -> Date {
    Date(timeIntervalSince1970: seconds)
}

/// 捨てるときに消える保存先の履歴と、それに入れる記録。
private final class Fixture {
    private let directory: URL

    let history: History
    let recorder: HistoryRecorder

    init(encodePNG: (@Sendable (Data) -> Data?)? = nil) throws {
        directory = FileManager.default.temporaryDirectory
            .appendingPathComponent("sode-\(UUID().uuidString)")
        try FileManager.default.createDirectory(at: directory, withIntermediateDirectories: true)

        history = try History.open(path: directory.appendingPathComponent("history.db").path)
        recorder =
            if let encodePNG {
                HistoryRecorder(history: history, encodePNG: encodePNG)
            } else {
                HistoryRecorder(history: history)
            }
    }

    deinit {
        try? FileManager.default.removeItem(at: directory)
    }
}

@Test func テキストと画像とファイルを_それぞれの項目として_コピーされた時刻で入れる() throws {
    let fixture = try Fixture()
    let png = testImage(.png, width: 3, height: 2)

    fixture.recorder.record(.text("a"), copiedAt: at(1))
    fixture.recorder.record(.image(png), copiedAt: at(2))
    fixture.recorder.record(.files(["/tmp/a.txt", "/tmp/b.txt"]), copiedAt: at(3))
    fixture.recorder.waitUntilRecorded()

    let entries = fixture.history.entries()
    #expect(
        entries.map(\.content) == [
            .files(paths: ["/tmp/a.txt", "/tmp/b.txt"]),
            .image(width: 3, height: 2, byteSize: UInt64(png.count)),
            .text(text: "a"),
        ])
    #expect(entries.map(\.copiedAt) == [at(3), at(2), at(1)])
    #expect(try fixture.history.imageData(id: entries[1].id) == png)
}

@Test(arguments: [UTType.tiff, .jpeg])
func PNG_でない画像は_PNG_にして入れる(type: UTType) throws {
    let fixture = try Fixture()

    fixture.recorder.record(.image(testImage(type, width: 3, height: 2)), copiedAt: at(1))
    fixture.recorder.waitUntilRecorded()

    let entry = try #require(fixture.history.entries().first)
    let stored = try fixture.history.imageData(id: entry.id)
    #expect(ImageShape(of: stored) == ImageShape(type: .png, width: 3, height: 2))
}

@Test func 同じ_TIFF_をもう一度コピーしても_項目は増えない() throws {
    let fixture = try Fixture()
    let tiff = testImage(.tiff, width: 3, height: 2)

    fixture.recorder.record(.image(tiff), copiedAt: at(1))
    fixture.recorder.record(.image(tiff), copiedAt: at(2))
    fixture.recorder.waitUntilRecorded()

    #expect(fixture.history.entries().map(\.copiedAt) == [at(2)])
}

@Test func 大きさの違う画像を持つ_TIFF_は_最も大きいものを入れる() throws {
    let fixture = try Fixture()

    fixture.recorder.record(
        .image(testTIFF(sizes: [(16, 16), (64, 32), (32, 32)])), copiedAt: at(1))
    fixture.recorder.waitUntilRecorded()

    let entry = try #require(fixture.history.entries().first)
    let stored = try fixture.history.imageData(id: entry.id)
    #expect(ImageShape(of: stored) == ImageShape(type: .png, width: 64, height: 32))
}

@Test func 画像の変換を待つ間に次のコピーが来ても_呼び出し側を止めず_コピーした順に入る() throws {
    let canConvert = DispatchSemaphore(value: 0)
    let png = testImage(.png, width: 3, height: 2)
    let fixture = try Fixture { _ in
        canConvert.wait()
        return png
    }

    fixture.recorder.record(.image(Data([1])), copiedAt: at(1))
    fixture.recorder.record(.text("a"), copiedAt: at(2))
    #expect(fixture.history.entries().isEmpty)

    canConvert.signal()
    fixture.recorder.waitUntilRecorded()

    #expect(
        fixture.history.entries().map(\.content) == [
            .text(text: "a"),
            .image(width: 3, height: 2, byteSize: UInt64(png.count)),
        ])
}

@Test func 上限を超える画像と_画像として読めないデータは入れず_次のコピーは入れる() throws {
    let fixture = try Fixture()
    let tooLarge = testImage(.png, width: 3, height: 2) + Data(count: 20 * 1024 * 1024)

    fixture.recorder.record(.image(tooLarge), copiedAt: at(1))
    fixture.recorder.record(.image(Data("not an image".utf8)), copiedAt: at(2))
    fixture.recorder.record(.text("a"), copiedAt: at(3))
    fixture.recorder.waitUntilRecorded()

    #expect(fixture.history.entries().map(\.content) == [.text(text: "a")])
}
