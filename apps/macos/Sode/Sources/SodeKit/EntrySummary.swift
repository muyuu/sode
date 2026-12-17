import Foundation

/// 履歴の項目のファイルを、一覧の 1 行に収めて見せるための要約。
public struct FilesSummary: Equatable, Sendable {
    /// フォルダを除いた名前を、並び順に「、」でつなげたもの。先頭の 300 文字まで。
    public let line: String

    /// ファイルの数。
    public let count: Int

    public init(of paths: [String]) {
        // 名前は 1 文字以上あるので、これより後ろの名前は見えない。
        let names = paths.prefix(EntrySummary.lengthLimit).map { ($0 as NSString).lastPathComponent }

        line = EntrySummary(of: names.joined(separator: "、")).line
        count = paths.count
    }
}

/// 履歴の項目のテキストを、一覧の 1 行に収めて見せるための要約。
public struct EntrySummary: Equatable, Sendable {
    /// テキストを 1 行につなげたもの。改行を含む空白の並びは空白 1 つになり、前後の空白は落ちる。
    /// 先頭の 300 文字まで。空白だけのテキストでは空になる。
    public let line: String

    /// テキストの行数。末尾の空白と改行は数えない。
    public let lineCount: Int

    public init(of text: String) {
        line = Self.line(of: text)

        let body = text.trimmingSuffix(while: \.isWhitespace)
        lineCount = body.count(where: \.isNewline) + 1
    }

    // 一覧に出るのは先頭だけなので、巨大なテキストでも全体を作り直さずに済むよう、
    // 上限に達したところで読むのをやめる。
    private static func line(of text: String) -> String {
        var line = ""
        var length = 0
        var needsSpace = false

        for character in text {
            if character.isWhitespace {
                needsSpace = !line.isEmpty
                continue
            }

            if needsSpace {
                line.append(" ")
                length += 1
                needsSpace = false
            }
            line.append(character)
            length += 1

            if length >= lengthLimit { break }
        }

        return line
    }

    fileprivate static let lengthLimit = 300
}

extension String {
    fileprivate func trimmingSuffix(while predicate: (Character) -> Bool) -> Substring {
        guard let end = lastIndex(where: { !predicate($0) }) else { return "" }

        return self[...end]
    }
}
