import Foundation
import SodeCore
import Testing

@Test func 開いたアプリは_開き直しても_よく開く順に並ぶ() throws {
    let store = try TemporaryStore()
    let candidates = ["Notes", "Notion", "Mail"].map { AppCandidate(id: "id:\($0)", names: [$0]) }
    let now = Date()

    try AppUsage.open(path: store.appUsagePath).record(id: "id:Notion", openedAt: now)

    let reopened = try AppUsage.open(path: store.appUsagePath)
    #expect(reopened.rank(query: "no", candidates: candidates, now: now) == [1, 0])
}

@Test func 履歴の保存先は_アプリを開いた記録として開けない() throws {
    let store = try TemporaryStore()
    _ = try History.open(path: store.path)

    #expect {
        try AppUsage.open(path: store.path)
    } throws: { error in
        if case AppUsageError.StorageCorrupted = error { true } else { false }
    }
}
