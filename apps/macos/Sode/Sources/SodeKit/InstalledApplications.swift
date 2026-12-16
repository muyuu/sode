import Foundation

/// この Mac に入っているアプリ。
///
/// `applications` は、最後に `refresh()` で探したときのもの。入れたアプリや消したアプリは、
/// 次の `refresh()` で反映される。
@MainActor
public final class InstalledApplications: ApplicationCatalog {
    /// 名前の順。
    public private(set) var applications: [Application] = []

    private let directories: [URL]
    private var refreshing: Task<Void, Never>?

    /// `directories` と、その下位のフォルダにあるアプリを対象にする。
    /// アプリそのものの場所を入れると、そのアプリだけを対象にする。
    ///
    /// 作った直後の `applications` は空。`reload()` か `refresh()` を呼ぶ。
    public init(directories: [URL] = InstalledApplications.standardDirectories) {
        self.directories = directories
    }

    /// macOS がアプリを置く場所と、ユーザーがアプリを入れる場所。
    public static var standardDirectories: [URL] {
        [
            URL.homeDirectory.appending(path: "Applications", directoryHint: .isDirectory),
            URL(filePath: "/Applications", directoryHint: .isDirectory),
            URL(filePath: "/System/Applications", directoryHint: .isDirectory),
            URL(filePath: "/System/Library/CoreServices/Applications", directoryHint: .isDirectory),

            // CoreServices の直下は、ユーザーが開くものではないアプリがほとんど。
            URL(filePath: "/System/Library/CoreServices/Finder.app", directoryHint: .isDirectory),
        ]
    }

    public func reload() {
        Task { await refresh() }
    }

    /// アプリを探し直して、`applications` を置き換える。探し終えると戻る。
    ///
    /// 探すのはメインスレッドの外で行う。探している間に呼ぶと、探し直さずに、それが終わるのを待つ。
    public func refresh() async {
        if let refreshing {
            await refreshing.value
            return
        }

        let task = Task { [directories] in
            let found = await Task.detached { Self.scan(directories) }.value

            applications = found
            refreshing = nil
        }
        refreshing = task

        await task.value
    }

    /// `directories` からアプリを探して、名前の順に返す。
    nonisolated static func scan(_ directories: [URL]) -> [Application] {
        var found: [Application] = []
        var seen: Set<URL> = []

        func visit(_ url: URL, depth: Int) {
            if url.pathExtension == "app" {
                // Safari のように、置き場所にあるのがリンクのアプリがある。
                // リンクの先を別の置き場所として探しても、2 つ並べない。
                guard seen.insert(url.resolvingSymlinksInPath()).inserted else { return }

                found.append(application(at: url))
                return
            }

            guard depth <= maxFolderDepth else { return }

            let children =
                (try? FileManager.default.contentsOfDirectory(
                    at: url, includingPropertiesForKeys: nil, options: [.skipsHiddenFiles])) ?? []
            for child in children {
                visit(child, depth: depth + 1)
            }
        }

        for directory in directories {
            visit(directory, depth: 0)
        }

        return found.sorted { $0.name.localizedStandardCompare($1.name) == .orderedAscending }
    }

    // 「ユーティリティ」や、ベンダーごとのフォルダの中まで。それより深いところにあるのは、
    // 開発ツールが抱える部品など、ランチャーから開くものではないことが多い。
    private nonisolated static let maxFolderDepth = 2

    private nonisolated static func application(at url: URL) -> Application {
        let fileName = url.deletingPathExtension().lastPathComponent

        var name = FileManager.default.displayName(atPath: url.path(percentEncoded: false))
        if name.hasSuffix(".app") {
            name.removeLast(".app".count)
        }

        // バンドルの Info.plist を直接読む。Bundle を作ると、アプリの数だけプロセスに残り続ける。
        let infoURL = url.appending(path: "Contents/Info.plist", directoryHint: .notDirectory)
        let info =
            (try? Data(contentsOf: infoURL))
            .flatMap { try? PropertyListSerialization.propertyList(from: $0, format: nil) }
            as? [String: Any]

        var otherNames: [String] = []
        let candidates = [fileName, info?["CFBundleDisplayName"], info?["CFBundleName"]]
        for case let candidate as String in candidates
        where !candidate.isEmpty && candidate != name && !otherNames.contains(candidate) {
            otherNames.append(candidate)
        }

        return Application(url: url, name: name, otherNames: otherNames)
    }
}
