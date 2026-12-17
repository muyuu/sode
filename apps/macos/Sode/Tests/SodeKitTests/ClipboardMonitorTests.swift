import AppKit
import Testing

@testable import SodeKit

/// 監視が知らせた内容を、知らせた順に持つ。
@MainActor
private final class Copied {
    private(set) var contents: [CopiedContent] = []

    func monitor(of pasteboard: any SodeKit.Pasteboard) ->ClipboardMonitor {
        ClipboardMonitor(pasteboard: pasteboard) { [unowned self] in contents.append($0) }
    }
}

@MainActor
@Test func コピーされたテキストを知らせる() {
    let pasteboard = FakePasteboard()
    let copied = Copied()
    let monitor = copied.monitor(of: pasteboard)

    pasteboard.copy(text: "a")
    monitor.poll()
    pasteboard.copy(text: "b")
    monitor.poll()

    #expect(copied.contents == [.text("a"), .text("b")])
}

@MainActor
@Test func 新しいコピーが無い間は_知らせない() {
    let pasteboard = FakePasteboard()
    let copied = Copied()
    let monitor = copied.monitor(of: pasteboard)

    pasteboard.copy(text: "a")
    monitor.poll()
    monitor.poll()

    #expect(copied.contents == [.text("a")])
}

@MainActor
@Test func 同じテキストがもう一度コピーされたら_もう一度知らせる() {
    let pasteboard = FakePasteboard()
    let copied = Copied()
    let monitor = copied.monitor(of: pasteboard)

    pasteboard.copy(text: "a")
    monitor.poll()
    pasteboard.copy(text: "a")
    monitor.poll()

    #expect(copied.contents == [.text("a"), .text("a")])
}

@MainActor
@Test func 監視を作る前からあった内容は_知らせない() {
    let pasteboard = FakePasteboard()
    pasteboard.copy(text: "a")
    let copied = Copied()
    let monitor = copied.monitor(of: pasteboard)

    monitor.poll()

    #expect(copied.contents.isEmpty)
}

@MainActor
@Test func テキストも画像もファイルも無いコピーは_知らせない() {
    let pasteboard = FakePasteboard()
    let copied = Copied()
    let monitor = copied.monitor(of: pasteboard)

    pasteboard.copy(text: nil, types: ["com.example.custom"])
    monitor.poll()
    pasteboard.copy(text: "")
    monitor.poll()

    #expect(copied.contents.isEmpty)
}

// MARK: 内容の種類

@MainActor
@Test func ファイルのコピーは_名前のテキストや画像が付いていても_ファイルとして知らせる() {
    let pasteboard = FakePasteboard()
    let copied = Copied()
    let monitor = copied.monitor(of: pasteboard)

    pasteboard.copy(
        text: "a.png\nb.txt", image: Data([1]), filePaths: ["/tmp/a.png", "/tmp/b.txt"],
        types: ["public.file-url", "public.utf8-plain-text", "public.tiff"])
    monitor.poll()

    #expect(copied.contents == [.files(["/tmp/a.png", "/tmp/b.txt"])])
}

@MainActor
@Test func ファイルのコピーなのにパスを読めないときは_名前のテキストを知らせない() {
    let pasteboard = FakePasteboard()
    let copied = Copied()
    let monitor = copied.monitor(of: pasteboard)

    pasteboard.copy(text: "a.png", types: ["public.file-url", "public.utf8-plain-text"])
    monitor.poll()

    #expect(copied.contents.isEmpty)
}

@MainActor
@Test func 画像だけのコピーは_画像として知らせる() {
    let pasteboard = FakePasteboard()
    let copied = Copied()
    let monitor = copied.monitor(of: pasteboard)

    pasteboard.copy(text: nil, image: Data([1, 2]), types: ["public.tiff"])
    monitor.poll()

    #expect(copied.contents == [.image(Data([1, 2]))])
}

@MainActor
@Test func テキストと画像の両方を持つコピーは_画像を読まずに_テキストとして知らせる() {
    let pasteboard = FakePasteboard()
    let copied = Copied()
    let monitor = copied.monitor(of: pasteboard)

    pasteboard.copy(
        text: "1\t2", image: Data([1]), types: ["public.utf8-plain-text", "public.tiff"])
    monitor.poll()

    #expect(copied.contents == [.text("1\t2")])
    #expect(pasteboard.imageReadCount == 0)
}

@MainActor
@Test func 空のテキストが付いた画像のコピーは_画像として知らせる() {
    let pasteboard = FakePasteboard()
    let copied = Copied()
    let monitor = copied.monitor(of: pasteboard)

    pasteboard.copy(text: "", image: Data([1]), types: ["public.utf8-plain-text", "public.tiff"])
    monitor.poll()

    #expect(copied.contents == [.image(Data([1]))])
}

@MainActor
@Test(arguments: [
    ("https://example.com/a.png", "https://example.com/a.png"),
    ("https://example.com/あ.png", "https://example.com/%E3%81%82.png"),
])
func アドレスだけがテキストで付いた画像のコピーは_画像として知らせる(text: String, url: String) {
    let pasteboard = FakePasteboard()
    let copied = Copied()
    let monitor = copied.monitor(of: pasteboard)

    pasteboard.copy(
        text: text, image: Data([1]), url: url,
        types: ["public.tiff", "public.url", "public.utf8-plain-text"])
    monitor.poll()

    #expect(copied.contents == [.image(Data([1]))])
}

@MainActor
@Test func 画像の無いリンクのコピーと_アドレスと違うテキストのコピーは_テキストとして知らせる() {
    let pasteboard = FakePasteboard()
    let copied = Copied()
    let monitor = copied.monitor(of: pasteboard)

    pasteboard.copy(
        text: "https://example.com/", url: "https://example.com/",
        types: ["public.url", "public.utf8-plain-text"])
    monitor.poll()
    pasteboard.copy(
        text: "見出し", image: Data([1]), url: "https://example.com/",
        types: ["public.url", "public.utf8-plain-text", "public.tiff"])
    monitor.poll()

    #expect(copied.contents == [.text("https://example.com/"), .text("見出し")])
}

// MARK: 履歴に残さない印

@MainActor
@Test(arguments: [
    "org.nspasteboard.ConcealedType",
    "org.nspasteboard.TransientType",
    "org.nspasteboard.AutoGeneratedType",
    "com.agilebits.onepassword",
    "de.petermaurer.TransientPasteboardType",
    "com.typeit4me.clipping",
    "Pasteboard generator type",
])
func 履歴に残さない印の付いたコピーは_知らせない(marker: String) {
    let pasteboard = FakePasteboard()
    let copied = Copied()
    let monitor = copied.monitor(of: pasteboard)

    pasteboard.copy(text: "secret", types: ["public.utf8-plain-text", marker])
    monitor.poll()
    pasteboard.copy(text: nil, image: Data([1]), types: ["public.png", marker])
    monitor.poll()
    pasteboard.copy(text: nil, filePaths: ["/tmp/a.txt"], types: ["public.file-url", marker])
    monitor.poll()

    #expect(copied.contents.isEmpty)
}

@MainActor
@Test func 履歴に残さない内容として書いたテキストは_読めるが_知らせない() {
    // 名前を付けた別のクリップボードを使う。ユーザーのクリップボードには触れない。
    let pasteboard = NSPasteboard.withUniqueName()
    defer { pasteboard.releaseGlobally() }

    let copied = Copied()
    let monitor = copied.monitor(of: pasteboard)

    pasteboard.setPlainText("snippet", excludedFromHistory: true)
    monitor.poll()
    #expect(pasteboard.plainText == "snippet")
    #expect(copied.contents.isEmpty)

    pasteboard.setPlainText("copied")
    monitor.poll()
    #expect(copied.contents == [.text("copied")])
}

@MainActor
@Test func 知らせなかったコピーの後のコピーは_知らせる() {
    let pasteboard = FakePasteboard()
    let copied = Copied()
    let monitor = copied.monitor(of: pasteboard)

    pasteboard.copy(text: "secret", types: ["public.utf8-plain-text", "org.nspasteboard.ConcealedType"])
    monitor.poll()
    pasteboard.copy(text: "a")
    monitor.poll()

    #expect(copied.contents == [.text("a")])
}

@MainActor
@Test func 知らせなかったコピーは_後の確認でも知らせない() {
    let pasteboard = FakePasteboard()
    let copied = Copied()
    let monitor = copied.monitor(of: pasteboard)

    pasteboard.copy(text: "secret", types: ["public.utf8-plain-text", "org.nspasteboard.ConcealedType"])
    monitor.poll()
    monitor.poll()

    #expect(copied.contents.isEmpty)
}
