import Foundation
import ImageIO
import SodeCore
import UniformTypeIdentifiers
import os

/// コピーされた内容を、履歴に入れる。
///
/// 画像の変換と保存先への書き込みは、呼び出したスレッドの外で行う。
public final class HistoryRecorder: Sendable {
    private let history: History
    private let encodePNG: @Sendable (Data) -> Data?

    // 画像だけを別に変換すると、後からコピーしたものが先に入り、履歴の並びが入れ替わる。
    //
    // 履歴に書いている間は、一覧を出すメインスレッドも待つことがある。優先度を下げると、それが長引く。
    private let queue = DispatchQueue(label: "io.github.muyuu.sode.recorder", qos: .userInitiated)

    private let logger = Logger(subsystem: "io.github.muyuu.sode", category: "recorder")

    public convenience init(history: History) {
        self.init(history: history, encodePNG: PNGEncoding.encode)
    }

    /// `encodePNG` は、画像のデータを PNG にする。画像として読めないときは `nil` を返す。
    init(history: History, encodePNG: @escaping @Sendable (Data) -> Data?) {
        self.history = history
        self.encodePNG = encodePNG
    }

    /// `content` を履歴の先頭に入れる。`copiedAt` はコピーされた時刻。
    ///
    /// 入るのは、戻った後になる。続けて呼ぶと、呼んだ順に入る。
    /// 大きすぎる画像や、画像として読めないものは入らない。入らなくても、次の内容には影響しない。
    public func record(_ content: CopiedContent, copiedAt: Date) {
        queue.async { [self] in
            do {
                // 画像の変換が作る一時のデータは大きいので、次の内容を待たずに手放す。
                try autoreleasepool { try add(content, copiedAt: copiedAt) }
            } catch {
                logger.error("履歴に追加できない: \(String(describing: error), privacy: .public)")
            }
        }
    }

    /// それまでに渡された内容が、すべて履歴に入るまで待つ。
    func waitUntilRecorded() {
        queue.sync {}
    }

    private func add(_ content: CopiedContent, copiedAt: Date) throws {
        switch content {
        case .text(let text):
            try history.add(text: text, copiedAt: copiedAt)

        case .image(let data):
            guard let png = encodePNG(data) else { throw HistoryError.InvalidImage }
            try history.addImage(png: png, copiedAt: copiedAt)

        case .files(let paths):
            try history.addFiles(paths: paths, copiedAt: copiedAt)
        }
    }
}

private enum PNGEncoding {
    /// 画像のデータを PNG にする。もともと PNG なら、そのまま返す。画像として読めないときは `nil`。
    ///
    /// 同じデータからは、同じ PNG ができる。
    @Sendable static func encode(_ data: Data) -> Data? {
        guard let source = CGImageSourceCreateWithData(data as CFData, nil),
            let type = CGImageSourceGetType(source)
        else { return nil }

        if type as String == UTType.png.identifier {
            return data
        }

        let png = NSMutableData()
        guard
            let destination = CGImageDestinationCreateWithData(
                png, UTType.png.identifier as CFString, 1, nil)
        else { return nil }

        CGImageDestinationAddImageFromSource(destination, source, indexOfLargest(in: source), nil)

        return CGImageDestinationFinalize(destination) ? png as Data : nil
    }

    /// TIFF には、等倍と Retina 用のように、大きさの違う同じ画像が並んで入っていることがある。
    private static func indexOfLargest(in source: CGImageSource) -> Int {
        let sizes = (0..<CGImageSourceGetCount(source)).map { index in
            let properties =
                CGImageSourceCopyPropertiesAtIndex(source, index, nil) as? [CFString: Any]
            let width = properties?[kCGImagePropertyPixelWidth] as? Int ?? 0
            let height = properties?[kCGImagePropertyPixelHeight] as? Int ?? 0

            return width * height
        }

        return sizes.firstIndex(of: sizes.max() ?? 0) ?? 0
    }
}
