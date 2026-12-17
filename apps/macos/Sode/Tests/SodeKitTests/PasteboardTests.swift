import AppKit
import Testing
import UniformTypeIdentifiers

@testable import SodeKit

/// 名前を付けた別のクリップボードを渡す。ユーザーのクリップボードには触れない。
@MainActor
private func withPasteboard(_ body: (NSPasteboard) throws -> Void) rethrows {
    let pasteboard = NSPasteboard.withUniqueName()
    defer { pasteboard.releaseGlobally() }

    try body(pasteboard)
}

@MainActor
private func write(_ values: [(NSPasteboard.PasteboardType, Data)], to pasteboard: NSPasteboard) {
    pasteboard.clearContents()
    for (type, data) in values {
        pasteboard.setData(data, forType: type)
    }
}

@MainActor
@Test func 画像は_PNG_があれば_そのデータを変えずに読む() {
    let png = testImage(.png, width: 3, height: 2)
    let tiff = testImage(.tiff, width: 3, height: 2)

    withPasteboard { pasteboard in
        write([(.tiff, tiff), (.png, png)], to: pasteboard)

        #expect(pasteboard.imageData == png)
    }
}

@MainActor
@Test(arguments: [UTType.tiff, .jpeg, .gif])
func 画像は_PNG_が無ければ_付いている形式で読む(type: UTType) {
    let data = testImage(type, width: 3, height: 2)

    withPasteboard { pasteboard in
        write([(NSPasteboard.PasteboardType(type.identifier), data)], to: pasteboard)

        #expect(pasteboard.imageData == data)
    }
}

@MainActor
@Test func 画像もファイルも無いクリップボードからは_どちらも読めない() {
    withPasteboard { pasteboard in
        pasteboard.setPlainText("https://example.com/a.png")

        #expect(pasteboard.imageData == nil)
        #expect(pasteboard.filePaths.isEmpty)
        #expect(pasteboard.url == nil)
    }
}

@MainActor
@Test func 書いた画像は_同じデータで読め_TIFF_だけを読むアプリにも渡せる() {
    let png = testImage(.png, width: 3, height: 2)

    withPasteboard { pasteboard in
        pasteboard.setPlainText("a")
        pasteboard.setImage(png: png)

        #expect(pasteboard.imageData == png)
        #expect(pasteboard.plainText == nil)
        #expect(pasteboard.data(forType: .tiff) != nil)
    }
}

@MainActor
@Test func 書いたファイルは_同じ並びのパスで読め_名前のテキストも付く() {
    let paths = ["/tmp/が メモ#1%.txt", "/tmp/フォルダ", "/tmp/a.txt"]

    withPasteboard { pasteboard in
        pasteboard.setFiles(paths: paths)

        #expect(pasteboard.filePaths.map { Array($0.utf8) } == paths.map { Array($0.utf8) })
        #expect(pasteboard.typeIdentifiers.contains("public.file-url"))
        #expect(pasteboard.plainText?.split(separator: "\n").count == 3)
    }
}

@MainActor
@Test func ファイルのパスは_濁点が分かれた名前でも_1_文字にまとめて読む() {
    withPasteboard { pasteboard in
        let item = NSPasteboardItem()
        item.setString("file:///tmp/%E3%81%8B%E3%82%99/", forType: .fileURL)
        pasteboard.clearContents()
        pasteboard.writeObjects([item])

        #expect(pasteboard.filePaths.map { Array($0.utf8) } == [Array("/tmp/\u{304C}".utf8)])
    }
}

@MainActor
@Test func ウェブのリンクのコピーは_ファイルとして読まない() {
    withPasteboard { pasteboard in
        pasteboard.clearContents()
        pasteboard.setString("https://example.com/a.png", forType: .URL)

        #expect(pasteboard.filePaths.isEmpty)
        #expect(pasteboard.url == "https://example.com/a.png")
    }
}
