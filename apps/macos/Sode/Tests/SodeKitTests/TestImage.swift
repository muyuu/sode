import CoreGraphics
import Foundation
import ImageIO
import UniformTypeIdentifiers

/// 1 色で塗った画像のデータを、`type` の形式で作る。`red` が違えば、データも違う。
func testImage(_ type: UTType, width: Int, height: Int, red: CGFloat = 1) -> Data {
    encode([filledImage(width: width, height: height, red: red)], as: type)
}

/// 大きさの違う画像を 1 つのファイルに入れた TIFF。
func testTIFF(sizes: [(width: Int, height: Int)]) -> Data {
    encode(sizes.map { filledImage(width: $0.width, height: $0.height, red: 1) }, as: .tiff)
}

/// 画像のデータの形式と大きさ。
struct ImageShape: Equatable {
    let type: UTType
    let width: Int
    let height: Int

    init(type: UTType, width: Int, height: Int) {
        self.type = type
        self.width = width
        self.height = height
    }

    init?(of data: Data) {
        guard let source = CGImageSourceCreateWithData(data as CFData, nil),
            let type = CGImageSourceGetType(source).flatMap({ UTType($0 as String) }),
            let image = CGImageSourceCreateImageAtIndex(source, 0, nil)
        else { return nil }

        self.init(type: type, width: image.width, height: image.height)
    }
}

private func filledImage(width: Int, height: Int, red: CGFloat) -> CGImage {
    let context = CGContext(
        data: nil, width: width, height: height, bitsPerComponent: 8, bytesPerRow: 0,
        space: CGColorSpace(name: CGColorSpace.sRGB)!,
        bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue)!
    context.setFillColor(CGColor(red: red, green: 0, blue: 0, alpha: 1))
    context.fill(CGRect(x: 0, y: 0, width: width, height: height))

    return context.makeImage()!
}

private func encode(_ images: [CGImage], as type: UTType) -> Data {
    let data = NSMutableData()
    let destination = CGImageDestinationCreateWithData(
        data, type.identifier as CFString, images.count, nil)!
    for image in images {
        CGImageDestinationAddImage(destination, image, nil)
    }
    CGImageDestinationFinalize(destination)

    return data as Data
}
