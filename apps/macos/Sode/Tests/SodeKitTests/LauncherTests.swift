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
    let snippets: Snippets
    let appUsage: AppUsage
    let pasteboard = FakePasteboard()
    let launcher: Launcher

    /// `texts` を先頭から順に追加した履歴で作る。後ろのものほど新しい。
    /// `snippets` は、名前と本文の組。`hasSnippets` が `false` なら、スニペットを開けなかったことにする。
    /// `hasAppUsage` が `false` なら、アプリを開いた記録を開けなかったことにする。
    init(
        apps: [Application] = [], history texts: [String] = [],
        snippets namesAndBodies: KeyValuePairs<String, String> = [:], hasSnippets: Bool = true,
        hasAppUsage: Bool = true
    ) throws {
        directory = FileManager.default.temporaryDirectory
            .appendingPathComponent("sode-\(UUID().uuidString)")
        try FileManager.default.createDirectory(at: directory, withIntermediateDirectories: true)

        history = try History.open(path: directory.appendingPathComponent("history.db").path)
        for (i, text) in texts.enumerated() {
            try history.add(text: text, copiedAt: Date(timeIntervalSince1970: TimeInterval(i)))
        }

        snippets = try Snippets.open(path: directory.appendingPathComponent("snippets.db").path)
        for (name, body) in namesAndBodies {
            _ = try snippets.add(name: name, body: body)
        }

        appUsage = try AppUsage.open(path: directory.appendingPathComponent("usage.db").path)

        catalog.applications = apps
        launcher = Launcher(
            applications: catalog, history: history, snippets: hasSnippets ? snippets : nil,
            appUsage: hasAppUsage ? appUsage : nil, pasteboard: pasteboard)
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

    /// 最初の状態から、キーワードでスニペットの一覧に入る。
    func enterSnippets() {
        launcher.open()
        launcher.setQuery("sp")
        _ = launcher.confirm()
    }

    private static func describe(_ row: Launcher.Row) -> String {
        switch row {
        case .snippet(let snippet): "snippet:\(snippet.name)"
        case .snippetManager: "snippetManager"
        case .keyword(let keyword): "keyword:\(keyword.word)"
        case .application(let application): "app:\(application.name)"
        case .entry(let entry): "entry:\(entry.text)"
        case .calculation(let calculation): "calculation:\(calculation.value)"
        case .calculationFailure(let failure): "calculationFailure:\(failure)"
        case .systemCommand(let command): "system:\(command.name)"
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
    #expect(fixture.shown == ["keyword:cb", "keyword:sp"])
    #expect(fixture.selected == "keyword:cb")
    #expect(fixture.launcher.emptyReason == nil)
}

@MainActor
@Test func 文字を打つと_アプリが名前で絞られ_先頭が選ばれる() throws {
    let fixture = try Fixture(
        apps: [app("Calculator"), app("Calendar"), app("Notes")], snippets: ["Call": "calling"])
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

    #expect(fixture.shown == ["keyword:cb", "keyword:sp"])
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

@MainActor
@Test func 開いたアプリは_次から上に並ぶ() throws {
    let fixture = try Fixture(apps: [app("Console"), app("Visual Studio Code"), app("Xcode")])
    fixture.launcher.open()
    fixture.launcher.setQuery("co")
    #expect(fixture.shown == ["app:Console", "app:Visual Studio Code", "app:Xcode"])

    fixture.launcher.selectNext()
    _ = fixture.launcher.confirm()
    fixture.launcher.open()
    fixture.launcher.setQuery("co")

    #expect(fixture.shown == ["app:Visual Studio Code", "app:Console", "app:Xcode"])
    #expect(fixture.selected == "app:Visual Studio Code")
}

@MainActor
@Test func 選んだだけで確定しなければ_並びは変わらない() throws {
    let fixture = try Fixture(apps: [app("Notes"), app("Notion")])
    fixture.launcher.open()
    fixture.launcher.setQuery("no")
    fixture.launcher.selectNext()

    fixture.launcher.open()
    fixture.launcher.setQuery("no")

    #expect(fixture.shown == ["app:Notes", "app:Notion"])
}

@MainActor
@Test func 開いた記録を使えないときも_アプリは名前で並び_開ける() throws {
    let notes = app("Notes", "Memo")
    let fixture = try Fixture(apps: [app("Emacs"), notes], hasAppUsage: false)

    for _ in 0..<2 {
        fixture.launcher.open()
        fixture.launcher.setQuery("m")

        #expect(fixture.shown == ["app:Notes", "system:ミュートの切り替え", "app:Emacs"])
        #expect(fixture.launcher.confirm() == .finished(.openApplication(notes)))
    }
}

// MARK: OS の操作

@MainActor
@Test func OS_の操作は_名前に一致するとアプリと並ぶ() throws {
    let fixture = try Fixture(apps: [app("Sleep Cycle"), app("Notes")])
    fixture.launcher.open()

    fixture.launcher.setQuery("スリ")
    #expect(fixture.shown == ["system:スリープ"])

    fixture.launcher.setQuery("sleep")
    #expect(fixture.shown == ["app:Sleep Cycle", "system:スリープ"])
}

@MainActor
@Test(arguments: [
    ("再起動", "再起動"), ("restart", "再起動"),
    ("シャット", "シャットダウン"), ("shut down", "シャットダウン"), ("shutdown", "シャットダウン"),
    ("ログアウト", "ログアウト"), ("log out", "ログアウト"), ("logout", "ログアウト"),
    ("ロック", "画面をロック"), ("lock", "画面をロック"),
    ("ミュート", "ミュートの切り替え"), ("mute", "ミュートの切り替え"), ("unmute", "ミュートの切り替え"),
])
func OS_の操作は_日本語の名前でも英語の名前でも一致する(query: String, name: String) throws {
    let fixture = try Fixture()
    fixture.launcher.open()

    fixture.launcher.setQuery(query)

    #expect(fixture.shown == ["system:\(name)"])
}

@MainActor
@Test func 入力が空のときは_OS_の操作は並ばない() throws {
    let fixture = try Fixture()

    fixture.launcher.open()

    #expect(fixture.shown == ["keyword:cb", "keyword:sp"])
}

@MainActor
@Test func OS_の操作を確定すると_閉じてその操作を行うことになる() throws {
    let fixture = try Fixture()
    fixture.launcher.open()
    fixture.launcher.setQuery("sleep")

    #expect(fixture.launcher.confirm() == .finished(.perform(.sleep)))
    #expect(fixture.pasteboard.changeCount == 0)
}

@MainActor
@Test func 確定した_OS_の操作は_次から上に並ぶ() throws {
    let fixture = try Fixture(apps: [app("Sleep Cycle")])
    fixture.launcher.open()
    fixture.launcher.setQuery("sl")
    #expect(fixture.shown == ["app:Sleep Cycle", "system:スリープ"])

    fixture.launcher.selectNext()
    _ = fixture.launcher.confirm()
    fixture.launcher.open()
    fixture.launcher.setQuery("sl")

    #expect(fixture.shown == ["system:スリープ", "app:Sleep Cycle"])
}

@MainActor
@Test func 開いた記録を使えないときも_OS_の操作は名前で並び_行える() throws {
    let fixture = try Fixture(hasAppUsage: false)
    fixture.launcher.open()

    fixture.launcher.setQuery("sleep")

    #expect(fixture.shown == ["system:スリープ"])
    #expect(fixture.launcher.confirm() == .finished(.perform(.sleep)))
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
    #expect(fixture.shown == ["app:CB Radio", "system:画面をロック"])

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
@Test func 画像の項目を確定すると_画像がクリップボードに入り_貼り付けることになる() throws {
    let fixture = try Fixture()
    let png = testImage(.png, width: 3, height: 2)
    try fixture.history.addImage(png: png, copiedAt: Date())
    fixture.enterHistory()

    #expect(fixture.launcher.confirm() == .finished(.pasteClipboard))

    #expect(fixture.pasteboard.imageData == png)
    #expect(fixture.launcher.confirmationFailure == nil)
}

@MainActor
@Test func 無いファイルの項目を確定すると_貼り付けず_無いことが分かる() throws {
    let fixture = try Fixture()
    let path = "/nonexistent-\(UUID().uuidString)/a.txt"
    try fixture.history.addFiles(paths: [path], copiedAt: Date())
    fixture.enterHistory()
    #expect(fixture.launcher.confirmationFailure == nil)

    #expect(fixture.launcher.confirm() == .nothing)

    #expect(fixture.launcher.confirmationFailure == .filesNotFound(missing: [path], total: 1))
    #expect(fixture.launcher.mode == .history)
    #expect(fixture.pasteboard.changeCount == 0)
}

@MainActor
@Test func 無いことの知らせは_選択や入力を変えるか_出し直すと消える() throws {
    let fixture = try Fixture(history: ["a"])
    let path = "/nonexistent-\(UUID().uuidString)/a.txt"
    try fixture.history.addFiles(paths: [path], copiedAt: Date())

    func failToConfirm() {
        fixture.enterHistory()
        _ = fixture.launcher.confirm()
        #expect(fixture.launcher.confirmationFailure != nil)
    }

    failToConfirm()
    fixture.launcher.selectNext()
    #expect(fixture.launcher.confirmationFailure == nil)

    failToConfirm()
    fixture.launcher.setQuery("a")
    #expect(fixture.launcher.confirmationFailure == nil)

    failToConfirm()
    fixture.launcher.open()
    #expect(fixture.launcher.confirmationFailure == nil)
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

// MARK: スニペットの一覧

@MainActor
@Test func sp_を確定すると_スニペットの一覧に切り替わり_名前の順に並ぶ() throws {
    let fixture = try Fixture(
        apps: [app("Spotify")], history: ["a"], snippets: ["挨拶": "こんにちは", "Address": "東京都"])
    fixture.launcher.open()

    fixture.launcher.setQuery("sp")
    #expect(fixture.shown == ["keyword:sp", "app:Spotify"])
    #expect(fixture.launcher.confirm() == .enteredMode)

    #expect(fixture.launcher.mode == .snippets)
    #expect(fixture.launcher.query == "")
    #expect(fixture.shown == ["snippet:Address", "snippet:挨拶"])
    #expect(fixture.selected == "snippet:Address")
    #expect(fixture.launcher.emptyReason == nil)
}

@MainActor
@Test func スニペットの一覧では_入力でスニペットが名前と本文から絞られる() throws {
    let fixture = try Fixture(
        apps: [app("Mail")], history: ["mail"],
        snippets: ["mail": "a@example.com", "署名": "Mail: b@example.com", "住所": "東京都"])
    fixture.enterSnippets()

    fixture.launcher.setQuery("MAIL")

    #expect(fixture.shown == ["snippet:mail", "snippet:署名"])
    #expect(fixture.selected == "snippet:mail")
}

@MainActor
@Test func スニペットを確定すると_本文が履歴に残さない印つきでクリップボードに入り_貼り付けることになる() throws {
    let fixture = try Fixture(history: ["a"], snippets: ["挨拶": "こんにちは\n\tよろしく\n", "住所": "東京都"])
    fixture.enterSnippets()
    fixture.launcher.selectNext()

    #expect(fixture.launcher.confirm() == .finished(.pasteClipboard))

    #expect(fixture.pasteboard.plainText == "こんにちは\n\tよろしく\n")
    #expect(fixture.pasteboard.isExcludedFromHistory)
    #expect(fixture.history.entries().map(\.text) == ["a"])
}

@MainActor
@Test func 履歴の項目と式の結果は_履歴に残さない印を付けずにクリップボードに入る() throws {
    let fixture = try Fixture(history: ["a"])

    fixture.enterHistory()
    _ = fixture.launcher.confirm()
    #expect(!fixture.pasteboard.isExcludedFromHistory)

    fixture.launcher.open()
    fixture.launcher.setQuery("1+1")
    _ = fixture.launcher.confirm()
    #expect(!fixture.pasteboard.isExcludedFromHistory)
}

@MainActor
@Test func スニペットが無いときは_管理を開く行だけが並び_確定すると管理を開くことになる() throws {
    let fixture = try Fixture()
    fixture.enterSnippets()

    #expect(fixture.launcher.mode == .snippets)
    #expect(fixture.shown == ["snippetManager"])
    #expect(fixture.launcher.emptyReason == nil)

    fixture.launcher.setQuery("a")
    #expect(fixture.shown == ["snippetManager"])

    #expect(fixture.launcher.confirm() == .finished(.openSnippetManager))
    #expect(fixture.pasteboard.changeCount == 0)
}

@MainActor
@Test func スニペットの検索に一致するものが無いときは_一致が無いことが分かる() throws {
    let fixture = try Fixture(snippets: ["挨拶": "こんにちは"])
    fixture.enterSnippets()

    fixture.launcher.setQuery("zzz")

    #expect(fixture.shown.isEmpty)
    #expect(fixture.launcher.emptyReason == .noMatch)
    #expect(fixture.launcher.confirm() == .nothing)
}

@MainActor
@Test func スニペットを開けなかったときは_一覧に入れるが_使えないことが分かる() throws {
    let fixture = try Fixture(hasSnippets: false)
    fixture.launcher.open()
    #expect(fixture.shown == ["keyword:cb", "keyword:sp"])

    fixture.enterSnippets()

    #expect(fixture.launcher.mode == .snippets)
    #expect(fixture.shown.isEmpty)
    #expect(fixture.launcher.emptyReason == .unavailable)

    fixture.launcher.setQuery("a")
    #expect(fixture.launcher.emptyReason == .unavailable)
    #expect(fixture.launcher.confirm() == .nothing)
}

@MainActor
@Test func スニペットの一覧で_入力が空のときに戻ると_最初の状態になる() throws {
    let fixture = try Fixture(snippets: ["挨拶": "こんにちは"])
    fixture.enterSnippets()

    fixture.launcher.setQuery("挨")
    #expect(!fixture.launcher.leaveMode())

    fixture.launcher.setQuery("")
    #expect(fixture.launcher.leaveMode())
    #expect(fixture.launcher.mode == .root)
}

@MainActor
@Test func 入り直したスニペットの一覧には_その間に変えた内容が並ぶ() throws {
    let fixture = try Fixture(snippets: ["挨拶": "こんにちは"])
    fixture.enterSnippets()

    let added = try fixture.snippets.add(name: "住所", body: "東京都")
    fixture.enterSnippets()
    #expect(fixture.shown == ["snippet:住所", "snippet:挨拶"])

    try fixture.snippets.remove(id: added.id)
    fixture.launcher.setQuery("")
    #expect(fixture.shown == ["snippet:挨拶"])
}

// MARK: 戻る・出し直す

@MainActor
@Test func 履歴の一覧で_入力が空のときに戻ると_最初の状態になる() throws {
    let fixture = try Fixture(history: ["a"])
    fixture.enterHistory()

    #expect(fixture.launcher.leaveMode())

    #expect(fixture.launcher.mode == .root)
    #expect(fixture.launcher.query == "")
    #expect(fixture.shown == ["keyword:cb", "keyword:sp"])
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
    #expect(fixture.shown == ["keyword:cb", "keyword:sp"])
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
