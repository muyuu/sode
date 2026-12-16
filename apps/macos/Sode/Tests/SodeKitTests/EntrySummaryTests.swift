import Testing

@testable import SodeKit

@Test func 一行のテキストは_そのまま見せる() {
    let summary = EntrySummary(of: "hello world")

    #expect(summary.line == "hello world")
    #expect(summary.lineCount == 1)
}

@Test func 複数行のテキストは_一行につなげ_行数を持つ() {
    let summary = EntrySummary(of: "first\nsecond\r\nthird")

    #expect(summary.line == "first second third")
    #expect(summary.lineCount == 3)
}

@Test func 字下げや連続した空白は_空白_1_つにまとめる() {
    let summary = EntrySummary(of: "  if x {\n\t\treturn　1\n  }")

    #expect(summary.line == "if x { return 1 }")
    #expect(summary.lineCount == 3)
}

@Test func 末尾の改行は_行として数えない() {
    #expect(EntrySummary(of: "a\n").lineCount == 1)
    #expect(EntrySummary(of: "a\n\nb\n\n").lineCount == 3)
}

@Test func 空白だけのテキストは_見せる文字が無い() {
    let summary = EntrySummary(of: " \n\t")

    #expect(summary.line.isEmpty)
    #expect(summary.lineCount == 1)
}

@Test func 長いテキストは_先頭の_300_文字までを見せる() {
    let summary = EntrySummary(of: String(repeating: "あ", count: 1000))

    #expect(summary.line == String(repeating: "あ", count: 300))
}
