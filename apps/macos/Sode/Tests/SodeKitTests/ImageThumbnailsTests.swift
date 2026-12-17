import CoreGraphics
import Foundation
import SodeCore
import Testing
import UniformTypeIdentifiers
import os

@testable import SodeKit

private let anyImage: CGImage = {
    let context = CGContext(
        data: nil, width: 1, height: 1, bitsPerComponent: 8, bytesPerRow: 0,
        space: CGColorSpaceCreateDeviceRGB(),
        bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue)!
    return context.makeImage()!
}()

/// 読まれた項目を記録しながら、縮小した画像を作ったことにする。
private final class FakeLoader: Sendable {
    private let state = OSAllocatedUnfairLock(initialState: [EntryId]())
    private let failing: Set<EntryId>

    init(failing: Set<EntryId> = []) {
        self.failing = failing
    }

    var requested: [EntryId] { state.withLock { $0 } }

    func load(_ id: EntryId) -> CGImage? {
        state.withLock { $0.append(id) }
        return failing.contains(id) ? nil : anyImage
    }
}

@MainActor
private func wait(until condition: () -> Bool) async throws {
    for _ in 0..<500 where !condition() {
        try await Task.sleep(for: .milliseconds(10))
    }
    try #require(condition())
}

@MainActor
@Test func 頼んだ順に読み_読めたものから知らせる() async throws {
    let loader = FakeLoader()
    let thumbnails = ImageThumbnails(capacity: 10, makeThumbnail: loader.load)
    var loaded: [EntryId] = []
    thumbnails.onLoad = { loaded.append($0) }

    thumbnails.load([3, 1, 2])
    #expect(thumbnails.thumbnail(for: 3) == nil)

    try await wait { loaded.count == 3 }
    #expect(loaded == [3, 1, 2])
    #expect(thumbnails.thumbnail(for: 1) != nil)
}

@MainActor
@Test func 一度読んだものは_もう一度頼んでも読まない() async throws {
    let loader = FakeLoader()
    let thumbnails = ImageThumbnails(capacity: 10, makeThumbnail: loader.load)

    thumbnails.load([1, 2])
    try await wait { thumbnails.thumbnail(for: 2) != nil }
    thumbnails.load([])
    thumbnails.load([1, 2, 3])
    try await wait { thumbnails.thumbnail(for: 3) != nil }

    #expect(loader.requested == [1, 2, 3])
}

@MainActor
@Test func 読み終わる前に頼み直すと_前に頼んだものは読まない() async throws {
    let canLoad = DispatchSemaphore(value: 0)
    let loader = FakeLoader()
    let thumbnails = ImageThumbnails(capacity: 10) { id in
        canLoad.wait()
        return loader.load(id)
    }

    thumbnails.load([1, 2, 3])
    thumbnails.load([4])
    for _ in 0..<4 { canLoad.signal() }
    try await wait { thumbnails.thumbnail(for: 4) != nil }

    #expect(loader.requested == [1, 4])
}

@MainActor
@Test func 持っておく数を超えると_長く頼まれていないものから捨てる() async throws {
    let loader = FakeLoader()
    let thumbnails = ImageThumbnails(capacity: 2, makeThumbnail: loader.load)

    thumbnails.load([1, 2])
    try await wait { thumbnails.thumbnail(for: 2) != nil }
    thumbnails.load([1])
    thumbnails.load([3])
    try await wait { thumbnails.thumbnail(for: 3) != nil }

    #expect(thumbnails.thumbnail(for: 1) != nil)
    #expect(thumbnails.thumbnail(for: 2) == nil)
}

@MainActor
@Test func 読めなかったものは_頼むものが無くなるまで_読み直さない() async throws {
    let loader = FakeLoader(failing: [1])
    let thumbnails = ImageThumbnails(capacity: 10, makeThumbnail: loader.load)

    thumbnails.load([1, 2])
    try await wait { thumbnails.thumbnail(for: 2) != nil }
    thumbnails.load([1, 3])
    try await wait { thumbnails.thumbnail(for: 3) != nil }
    #expect(loader.requested == [1, 2, 3])

    thumbnails.load([])
    thumbnails.load([1, 4])
    try await wait { thumbnails.thumbnail(for: 4) != nil }
    #expect(loader.requested == [1, 2, 3, 1, 4])
}

@MainActor
@Test(arguments: [
    (width: 1000, height: 100, expectedWidth: 100, expectedHeight: 10),
    (width: 100, height: 1000, expectedWidth: 5, expectedHeight: 50),
    (width: 400, height: 200, expectedWidth: 100, expectedHeight: 50),
    (width: 8, height: 6, expectedWidth: 8, expectedHeight: 6),
])
func 履歴の画像を_縦横の比を保って_枠に収まる大きさにする(
    width: Int, height: Int, expectedWidth: Int, expectedHeight: Int
) async throws {
    let directory = FileManager.default.temporaryDirectory
        .appendingPathComponent("sode-\(UUID().uuidString)")
    try FileManager.default.createDirectory(at: directory, withIntermediateDirectories: true)
    defer { try? FileManager.default.removeItem(at: directory) }

    let history = try History.open(path: directory.appendingPathComponent("history.db").path)
    try history.addImage(
        png: testImage(.png, width: width, height: height), copiedAt: Date())
    let id = history.entries()[0].id

    let thumbnails = ImageThumbnails(history: history, fittingPixels: CGSize(width: 100, height: 50))
    thumbnails.load([id])
    try await wait { thumbnails.thumbnail(for: id) != nil }

    let thumbnail = try #require(thumbnails.thumbnail(for: id))
    #expect(thumbnail.width == expectedWidth)
    #expect(thumbnail.height == expectedHeight)
}
