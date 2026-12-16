import Foundation
import SodeCore
import Testing

@testable import SodeKit

@MainActor
private final class FakeCatalog: ApplicationCatalog {
    var applications: [Application] = []

    private(set) var reloadCount = 0

    func reload() {
        reloadCount += 1
    }
}

private func app(_ name: String, _ otherNames: String...) -> Application {
    Application(
        url: URL(filePath: "/Applications/\(otherNames.first ?? name).app"), name: name,
        otherNames: otherNames)
}

/// 捨てるときに消える保存先の履歴と、アプリの一覧を持つランチャー。
@MainActor
private final class Fixture {
    private let directory: URL

    let catalog = FakeCatalog()
    let history: History
    let pasteboard = FakePasteboard()
    let launcher: Launcher

    /// `texts` を先頭から順に追加した履歴で作る。後ろのものほど新しい。
    init(apps: [Application] = [], history texts: [String] = []) throws {
        directory = FileManager.default.temporaryDirectory
            .appendingPathComponent("sode-\(UUID().uuidString)")
        try FileManager.default.createDirectory(at: directory, withIntermediateDirectories: true)

        history = try History.open(path: directory.appendingPathComponent("history.db").path)
        for (i, text) in texts.enumerated() {
            try history.add(text: text, copiedAt: Date(timeIntervalSince1970: TimeInterval(i)))
        }

        catalog.applications = apps
        launcher = Launcher(applications: catalog, history: history, pasteboard: pasteboard)
    }

    deinit {
        try? FileManager.default.removeItem(at: directory)
    }

    /// 一覧の行を、種類が分かる文字列にしたもの。
    var shown: [String] { launcher.rows.map(Self.describe) }

    var selected: String? { launcher.selectedIndex.map { Self.describe(launcher.rows[$0]) } }

    /// 最初の状態から、キーワードで履歴の一覧に入る。
    func enterHistory() {
        launcher.open()
        launcher.setQuery("cb")
        _ = launcher.confirm()
    }

    private static func describe(_ row: Launcher.Row) -> String {
        switch row {
        case .keyword(let keyword): "keyword:\(keyword.word)"
        case .application(let application): "app:\(application.name)"
        case .entry(let entry): "entry:\(entry.text)"
        case .calculation(let calculation): "calculation:\(calculation.value)"
        case .calculationFailure(let failure): "calculationFailure:\(failure)"
        }
    }
}

// MARK: 最初の状態

@MainActor
@Test func 開くと_最初の状態で_アプリは並ばず_キーワードが並ぶ() throws {
    let fixture = try Fixture(apps: [app("Notes")], history: ["a"])

    fixture.launcher.open()

    #expect(fixture.launcher.mode == .root)
    #expect(fixture.launcher.query == "")
    #expect(fixture.shown == ["keyword:cb"])
    #expect(fixture.selected == "keyword:cb")
    #expect(fixture.launcher.emptyReason == nil)
}

@MainActor
@Test func 文字を打つと_アプリが名前で絞られ_先頭が選ばれる() throws {
    let fixture = try Fixture(apps: [app("Calculator"), app("Calendar"), app("Notes")])
    fixture.launcher.open()

    fixture.launcher.setQuery("CAL")

    #expect(fixture.launcher.query == "CAL")
    #expect(fixture.shown == ["app:Calculator", "app:Calendar"])
    #expect(fixture.selected == "app:Calculator")
}

@MainActor
@Test func アプリは_表示される名前でも_ほかの名前でも一致する() throws {
    let fixture = try Fixture(apps: [app("カレンダー", "Calendar"), app("メモ", "Notes")])
    fixture.launcher.open()

    fixture.launcher.setQuery("カレ")
    #expect(fixture.shown == ["app:カレンダー"])

    fixture.launcher.setQuery("calen")
    #expect(fixture.shown == ["app:カレンダー"])
}

@MainActor
@Test func アプリは_一致の強い順に並ぶ() throws {
    let fixture = try Fixture(apps: [app("Console"), app("Visual Studio Code"), app("Xcode")])
    fixture.launcher.open()

    fixture.launcher.setQuery("code")

    #expect(fixture.shown == ["app:Visual Studio Code", "app:Xcode"])
}

@MainActor
@Test func 入力を消すと_アプリは並ばず_キーワードに戻る() throws {
    let fixture = try Fixture(apps: [app("Notes")])
    fixture.launcher.open()
    fixture.launcher.setQuery("no")

    fixture.launcher.setQuery("")

    #expect(fixture.shown == ["keyword:cb"])
}

@MainActor
@Test func 一致するアプリが無いときは_一致が無いことが分かる() throws {
    let fixture = try Fixture(apps: [app("Notes")])
    fixture.launcher.open()

    fixture.launcher.setQuery("zzz")

    #expect(fixture.shown.isEmpty)
    #expect(fixture.launcher.selectedIndex == nil)
    #expect(fixture.launcher.emptyReason == .noMatch)
    #expect(fixture.launcher.confirm() == .nothing)
}

@MainActor
@Test func 絞り込みは_そのときのアプリの一覧で行う() throws {
    let fixture = try Fixture(apps: [app("Notes")])
    fixture.launcher.open()
    fixture.launcher.setQuery("no")

    fixture.catalog.applications = [app("Notes"), app("Notion")]
    fixture.launcher.setQuery("not")

    #expect(fixture.shown == ["app:Notes", "app:Notion"])
}

@MainActor
@Test func 開くたびに_アプリの探し直しを始める() throws {
    let fixture = try Fixture()
    #expect(fixture.catalog.reloadCount == 0)

    fixture.launcher.open()
    fixture.launcher.setQuery("a")
    fixture.launcher.open()

    #expect(fixture.catalog.reloadCount == 2)
}

@MainActor
@Test func 行の選択は_上下で動き_端では止まる() throws {
    let fixture = try Fixture(apps: [app("Notability"), app("Notes"), app("Notion")])
    fixture.launcher.open()
    fixture.launcher.setQuery("not")

    fixture.launcher.selectPrevious()
    #expect(fixture.selected == "app:Notability")

    fixture.launcher.selectNext()
    fixture.launcher.selectNext()
    fixture.launcher.selectNext()
    #expect(fixture.selected == "app:Notion")

    fixture.launcher.select(at: 1)
    #expect(fixture.selected == "app:Notes")

    fixture.launcher.select(at: 3)
    fixture.launcher.select(at: -1)
    #expect(fixture.selected == "app:Notes")
}

@MainActor
@Test func アプリを確定すると_そのアプリを開くことになる() throws {
    let notes = app("Notes")
    let fixture = try Fixture(apps: [app("Notability"), notes])
    fixture.launcher.open()
    fixture.launcher.setQuery("not")
    fixture.launcher.selectNext()

    #expect(fixture.launcher.confirm() == .finished(.openApplication(notes)))
    #expect(fixture.pasteboard.changeCount == 0)
}

// MARK: キーワード

@MainActor
@Test func キーワードを打つと_キーワードがアプリより上に並ぶ() throws {
    let fixture = try Fixture(apps: [app("CB Radio")])
    fixture.launcher.open()

    fixture.launcher.setQuery("cb")
    #expect(fixture.shown == ["keyword:cb", "app:CB Radio"])
    #expect(fixture.selected == "keyword:cb")

    fixture.launcher.setQuery(" CB ")
    #expect(fixture.shown == ["keyword:cb", "app:CB Radio"])
}

@MainActor
@Test func キーワードの途中までや_続きのある入力では_キーワードは並ばない() throws {
    let fixture = try Fixture(apps: [app("CB Radio")])
    fixture.launcher.open()

    fixture.launcher.setQuery("c")
    #expect(fixture.shown == ["app:CB Radio"])

    fixture.launcher.setQuery("cb r")
    #expect(fixture.shown == ["app:CB Radio"])
}

@MainActor
@Test func キーワードを確定すると_履歴の一覧に切り替わり_入力は空になる() throws {
    let fixture = try Fixture(apps: [app("Notes")], history: ["a", "b"])
    fixture.launcher.open()
    fixture.launcher.setQuery("cb")

    #expect(fixture.launcher.confirm() == .enteredMode)

    #expect(fixture.launcher.mode == .history)
    #expect(fixture.launcher.query == "")
    #expect(fixture.shown == ["entry:b", "entry:a"])
    #expect(fixture.selected == "entry:b")
}

@MainActor
@Test func 何も打たずに並んだキーワードを確定しても_履歴の一覧に切り替わる() throws {
    let fixture = try Fixture(history: ["a"])
    fixture.launcher.open()

    #expect(fixture.launcher.confirm() == .enteredMode)

    #expect(fixture.launcher.mode == .history)
}

// MARK: 式の計算

@MainActor
@Test func 式を打つと_結果が先頭に並び_アプリがその下に並ぶ() throws {
    let fixture = try Fixture(apps: [app("1+1 Math"), app("Notes")])
    fixture.launcher.open()

    fixture.launcher.setQuery("1+1")

    #expect(fixture.shown == ["calculation:2", "app:1+1 Math"])
    #expect(fixture.selected == "calculation:2")
    #expect(fixture.launcher.emptyReason == nil)
}

@MainActor
@Test func 数だけの入力や_途中の式では_結果は並ばない() throws {
    let fixture = try Fixture(apps: [app("42 Notes")])
    fixture.launcher.open()

    fixture.launcher.setQuery("42")
    #expect(fixture.shown == ["app:42 Notes"])

    fixture.launcher.setQuery("1 +")
    #expect(fixture.shown.isEmpty)
    #expect(fixture.launcher.emptyReason == .noMatch)
}

@MainActor
@Test func 結果を確定すると_結果の数がクリップボードに入り_閉じるだけになる() throws {
    let fixture = try Fixture()
    fixture.launcher.open()
    fixture.launcher.setQuery("1000 * 1.2345")

    #expect(fixture.launcher.confirm() == .finished(nil))

    #expect(fixture.pasteboard.plainText == "1234.5")
}

@MainActor
@Test func _0_で割る式は_結果の代わりに_割れないことが並び_確定できない() throws {
    let fixture = try Fixture()
    fixture.launcher.open()

    fixture.launcher.setQuery("1 / 0")

    #expect(fixture.shown == ["calculationFailure:divisionByZero"])
    #expect(fixture.launcher.emptyReason == nil)
    #expect(fixture.launcher.confirm() == .nothing)
    #expect(fixture.pasteboard.changeCount == 0)
}

@MainActor
@Test func 扱える範囲を超える式は_結果の代わりに_超えていることが並ぶ() throws {
    let fixture = try Fixture()
    fixture.launcher.open()

    fixture.launcher.setQuery("99999999999999999999 * 99999999999999999999")

    #expect(fixture.shown == ["calculationFailure:outOfRange"])
    #expect(fixture.launcher.confirm() == .nothing)
}

@MainActor
@Test func 履歴の一覧では_式を計算しない() throws {
    let fixture = try Fixture(history: ["1+1", "a"])
    fixture.enterHistory()

    fixture.launcher.setQuery("1+1")

    #expect(fixture.shown == ["entry:1+1"])
}

// MARK: 履歴の一覧

@MainActor
@Test func 履歴の一覧では_入力で履歴が絞られ_アプリもキーワードも並ばない() throws {
    let fixture = try Fixture(
        apps: [app("Apple Music")], history: ["apple pie", "banana", "cb", "pineapple"])
    fixture.enterHistory()

    fixture.launcher.setQuery("APPLE")
    #expect(fixture.shown == ["entry:pineapple", "entry:apple pie"])
    #expect(fixture.selected == "entry:pineapple")

    fixture.launcher.setQuery("cb")
    #expect(fixture.shown == ["entry:cb"])
}

@MainActor
@Test func 履歴の項目を確定すると_クリップボードに入り_履歴の先頭に移り_貼り付けることになる() throws {
    let fixture = try Fixture(history: ["a", "b", "c"])
    fixture.enterHistory()
    fixture.launcher.selectNext()
    fixture.launcher.selectNext()

    #expect(fixture.launcher.confirm() == .finished(.pasteClipboard))

    #expect(fixture.pasteboard.plainText == "a")
    #expect(fixture.history.entries().map(\.text) == ["a", "c", "b"])
}

@MainActor
@Test func 履歴の一覧は_履歴が空のとき_空であることが分かる() throws {
    let fixture = try Fixture()
    fixture.enterHistory()

    #expect(fixture.launcher.mode == .history)
    #expect(fixture.shown.isEmpty)
    #expect(fixture.launcher.emptyReason == .noItems)

    fixture.launcher.setQuery("a")
    #expect(fixture.launcher.emptyReason == .noItems)
    #expect(fixture.launcher.confirm() == .nothing)
}

@MainActor
@Test func 履歴の検索に一致する項目が無いときは_一致が無いことが分かる() throws {
    let fixture = try Fixture(history: ["apple"])
    fixture.enterHistory()

    fixture.launcher.setQuery("cherry")

    #expect(fixture.shown.isEmpty)
    #expect(fixture.launcher.emptyReason == .noMatch)
}

// MARK: 戻る・出し直す

@MainActor
@Test func 履歴の一覧で_入力が空のときに戻ると_最初の状態になる() throws {
    let fixture = try Fixture(history: ["a"])
    fixture.enterHistory()

    #expect(fixture.launcher.leaveMode())

    #expect(fixture.launcher.mode == .root)
    #expect(fixture.launcher.query == "")
    #expect(fixture.shown == ["keyword:cb"])
}

@MainActor
@Test func 入力が残っている間は_戻らない() throws {
    let fixture = try Fixture(history: ["a"])
    fixture.enterHistory()
    fixture.launcher.setQuery("a")

    #expect(!fixture.launcher.leaveMode())

    #expect(fixture.launcher.mode == .history)
    #expect(fixture.shown == ["entry:a"])
}

@MainActor
@Test func 最初の状態では_戻る先が無い() throws {
    let fixture = try Fixture()
    fixture.launcher.open()

    #expect(!fixture.launcher.leaveMode())
    #expect(fixture.launcher.mode == .root)
}

@MainActor
@Test func 出し直すと_最初の状態から始まる() throws {
    let fixture = try Fixture(history: ["a", "b"])
    fixture.enterHistory()
    fixture.launcher.setQuery("a")

    fixture.launcher.open()

    #expect(fixture.launcher.mode == .root)
    #expect(fixture.launcher.query == "")
    #expect(fixture.shown == ["keyword:cb"])
    #expect(fixture.selected == "keyword:cb")
}

@MainActor
@Test func 入り直した履歴の一覧には_その間に入った項目も並ぶ() throws {
    let fixture = try Fixture(history: ["a"])
    fixture.enterHistory()

    try fixture.history.add(text: "b", copiedAt: Date())
    fixture.enterHistory()

    #expect(fixture.shown == ["entry:b", "entry:a"])
}
