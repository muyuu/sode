import Testing

@testable import SodeKit

@Test func ファイルは_フォルダを除いた名前を見せる() {
    let summary = FilesSummary(of: ["/Users/me/Documents/report.pdf"])

    #expect(summary.line == "report.pdf")
    #expect(summary.count == 1)
}

@Test func 複数のファイルは_名前を並べ_件数を持つ() {
    let summary = FilesSummary(of: ["/tmp/a.txt", "/tmp/photos", "/var/b.png"])

    #expect(summary.line == "a.txt、photos、b.png")
    #expect(summary.count == 3)
}

@Test func 改行を含む名前も_一行で見せる() {
    #expect(FilesSummary(of: ["/tmp/a\nb.txt"]).line == "a b.txt")
}

@Test func たくさんのファイルでも_見せる名前は_先頭の_300_文字までにする() {
    let summary = FilesSummary(of: (0..<1000).map { "/tmp/file-\($0).txt" })

    #expect(summary.line.count == 300)
    #expect(summary.line.hasPrefix("file-0.txt、file-1.txt、"))
    #expect(summary.count == 1000)
}
