import Foundation
import ImageIO
import SodeCore
import os

/// 履歴の画像の項目の、縮小した画像。
///
/// 見えている項目を `load(_:)` で頼み、読めたら `onLoad` で知らされる。読んだものは、
/// `thumbnail(for:)` ですぐに取れる。元の画像のデータは持たない。
@MainActor
public final class ImageThumbnails {
    /// 縮小した画像を読めるたびに、その項目の識別子を渡して呼ばれる。
    public var onLoad: ((EntryId) -> Void)?

    private let capacity: Int
    private let makeThumbnail: @Sendable (EntryId) -> CGImage?

    private let queue = DispatchQueue(
        label: "io.github.muyuu.sode.thumbnails", qos: .userInitiated)

    private var wanted: [EntryId] = []
    private var isLoading = false

    private var thumbnails: [EntryId: CGImage] = [:]
    private var failed: Set<EntryId> = []

    /// `thumbnails` にある項目。後ろのものほど、最近頼まれた。
    private var recency: [EntryId] = []

    /// `history` の画像を、縦横の比を保って `fittingPixels` の枠に収める。小さい画像は広げない。
    public convenience init(history: History, fittingPixels size: CGSize) {
        let logger = Logger(subsystem: "io.github.muyuu.sode", category: "thumbnails")

        self.init(capacity: 200) { id in
            do {
                return Thumbnail.make(from: try history.imageData(id: id), fitting: size)
            } catch {
                logger.error("画像を読めない: \(String(describing: error), privacy: .public)")
                return nil
            }
        }
    }

    /// `makeThumbnail` は、メインスレッドの外で呼ばれる。読めないときは `nil` を返す。
    init(capacity: Int, makeThumbnail: @escaping @Sendable (EntryId) -> CGImage?) {
        self.capacity = capacity
        self.makeThumbnail = makeThumbnail
    }

    /// `id` の縮小した画像。まだ読んでいないときと、読めなかったときは `nil`。
    public func thumbnail(for id: EntryId) -> CGImage? {
        thumbnails[id]
    }

    /// `ids` のうちまだ読んでいないものを、並びの順に読む。
    ///
    /// 前に頼んだもののうち、`ids` に無いものは読まない。見えている項目が変わるたびに、
    /// そのときの全部を渡す。一覧を閉じたら、空を渡す。読んだものは、閉じても持っておく。
    ///
    /// 読めなかったものは、空を渡すまで読み直さない。
    public func load(_ ids: [EntryId]) {
        wanted = ids

        if ids.isEmpty {
            failed = []
        }
        for id in ids where thumbnails[id] != nil {
            markAsRecent(id)
        }

        loadNext()
    }

    private func loadNext() {
        guard !isLoading,
            let id = wanted.first(where: { thumbnails[$0] == nil && !failed.contains($0) })
        else { return }

        isLoading = true
        queue.async { [makeThumbnail] in
            let thumbnail = autoreleasepool { makeThumbnail(id) }

            DispatchQueue.main.async {
                MainActor.assumeIsolated { [weak self] in self?.finish(id, with: thumbnail) }
            }
        }
    }

    private func finish(_ id: EntryId, with thumbnail: CGImage?) {
        isLoading = false

        if let thumbnail {
            thumbnails[id] = thumbnail
            markAsRecent(id)
            if recency.count > capacity {
                thumbnails[recency.removeFirst()] = nil
            }

            onLoad?(id)
        } else {
            failed.insert(id)
        }

        loadNext()
    }

    private func markAsRecent(_ id: EntryId) {
        recency.removeAll { $0 == id }
        recency.append(id)
    }
}

private enum Thumbnail {
    static func make(from data: Data, fitting size: CGSize) -> CGImage? {
        guard let source = CGImageSourceCreateWithData(data as CFData, nil),
            let properties = CGImageSourceCopyPropertiesAtIndex(source, 0, nil) as? [CFString: Any],
            let width = properties[kCGImagePropertyPixelWidth] as? CGFloat,
            let height = properties[kCGImagePropertyPixelHeight] as? CGFloat
        else { return nil }

        let scale = min(size.width / width, size.height / height)
        let options: [CFString: Any] = [
            kCGImageSourceCreateThumbnailFromImageAlways: true,
            kCGImageSourceThumbnailMaxPixelSize: max(1, (max(width, height) * scale).rounded()),

            // 指定しないと、描くときにメインスレッドでデコードされる。
            kCGImageSourceShouldCacheImmediately: true,
        ]

        return CGImageSourceCreateThumbnailAtIndex(source, 0, options as CFDictionary)
    }
}
