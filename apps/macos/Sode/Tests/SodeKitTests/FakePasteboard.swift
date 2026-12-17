import Foundation

@testable import SodeKit

@MainActor
final class FakePasteboard: Pasteboard {
    private(set) var changeCount = 0
    private(set) var typeIdentifiers: [String] = []
    private(set) var plainText: String?
    private(set) var filePaths: [String] = []
    private(set) var url: String?

    var imageData: Data? {
        imageReadCount += 1
        return image
    }

    /// 画像のデータが読まれた回数。
    private(set) var imageReadCount = 0

    /// 今の内容が、履歴に残さない内容として書かれたか。
    private(set) var isExcludedFromHistory = false

    private var image: Data?

    /// 他のアプリがコピーしたことにする。
    func copy(
        text: String?, image: Data? = nil, filePaths: [String] = [], url: String? = nil,
        types: [String] = ["public.utf8-plain-text"]
    ) {
        changeCount += 1
        typeIdentifiers = types
        plainText = text
        self.image = image
        self.filePaths = filePaths
        self.url = url
        isExcludedFromHistory = false
    }

    func setPlainText(_ text: String, excludedFromHistory: Bool) {
        copy(text: text)
        isExcludedFromHistory = excludedFromHistory
    }

    func setImage(png: Data) {
        copy(text: nil, image: png, types: ["public.png"])
    }

    func setFiles(paths: [String]) {
        copy(text: nil, filePaths: paths, types: ["public.file-url"])
    }
}
