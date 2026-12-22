import Foundation

/// この Mac に入っているアプリ。
///
/// `applications` は、最後に `refresh()` で探したときのもの。入れたアプリや消したアプリは、
/// 次の `refresh()` で反映される。
@MainActor
final class InstalledApplications {
    /// 探す場所からアプリを探せなかった理由。
    enum FolderProblem: Equatable, Sendable {
        /// フォルダが無い。外付けのディスクが外れているときも、これになる。
        case notFound

        /// フォルダはあるが、読めない。macOS がアクセスを許可していないときも、これになる。
        case notReadable
    }

    /// 1 つの探す場所から見つけたもの。
    struct FolderScan: Equatable, Sendable {
        struct Found: Equatable, Sendable {
            let application: Application

            /// リンクを解いた後の、アプリの場所。
            let target: URL
        }

        var found: [Found] = []
        var problem: FolderProblem?
    }

    /// 名前の順。
    private(set) var applications: [Application] = [] {
        didSet {
            if applications != oldValue { onChange?() }
        }
    }

    /// `applications` が変わるたびに呼ばれる。
    var onChange: (() -> Void)?

    private let directories: @MainActor () -> [URL]
    private let scan: @Sendable (URL) async -> FolderScan

    private var scans: [URL: FolderScan] = [:]
    private var refreshing: Task<Void, Never>?
    private var needsAnotherScan = false

    /// `directories` が返す場所と、その下位のフォルダにあるアプリを対象にする。
    /// アプリそのものの場所を返すと、そのアプリだけを対象にする。`directories` は、探すたびに呼ばれる。
    ///
    /// 同じアプリが複数の場所にあるときは、先の場所のものを並べる。
    ///
    /// 作った直後の `applications` は空。`reload()` か `refresh()` を呼ぶ。
    convenience init(directories: @escaping @MainActor () -> [URL]) {
        self.init(
            directories: directories,
            scan: { directory in await Task.detached { Self.scan(directory) }.value })
    }

    init(
        directories: @escaping @MainActor () -> [URL],
        scan: @escaping @Sendable (URL) async -> FolderScan
    ) {
        self.directories = directories
        self.scan = scan
    }

    /// macOS がアプリを置く場所と、ユーザーがアプリを入れる場所。
    static var standardDirectories: [URL] {
        [
            URL.homeDirectory.appending(path: "Applications", directoryHint: .isDirectory),
            URL(filePath: "/Applications", directoryHint: .isDirectory),
            URL(filePath: "/System/Applications", directoryHint: .isDirectory),
            URL(filePath: "/System/Library/CoreServices/Applications", directoryHint: .isDirectory),

            // CoreServices の直下は、ユーザーが開くものではないアプリがほとんど。
            URL(filePath: "/System/Library/CoreServices/Finder.app", directoryHint: .isDirectory),
        ]
    }

    /// 最後に探したときに、`directory` から探せなかった理由。探せたときと、まだ探していないときは `nil`。
    func problem(with directory: URL) -> FolderProblem? {
        scans[directory]?.problem
    }

    /// アプリの探し直しを始める。終わるのを待たずに戻る。
    func reload() {
        Task { await refresh() }
    }

    /// アプリを探し直して、`applications` を置き換える。探し終えると戻る。
    ///
    /// 探すのはメインスレッドの外で行う。`applications` は、場所を 1 つ探し終えるごとに変わる。
    /// 探している間に呼ぶと、それが終わってから、もう一度だけ探し直す。
    func refresh() async {
        if let refreshing {
            needsAnotherScan = true
            await refreshing.value
            return
        }

        let task = Task {
            repeat {
                needsAnotherScan = false
                await scanAll()
            } while needsAnotherScan

            refreshing = nil
        }
        refreshing = task

        await task.value
    }

    private func scanAll() async {
        let directories = directories()

        let removed = Set(scans.keys).subtracting(directories)
        if !removed.isEmpty {
            for directory in removed { scans[directory] = nil }
            merge(in: directories)
        }

        // 許可を尋ねている間のフォルダや、応答の無いディスクは、いつまでも読み終わらないことがある。
        // 全部が終わるのを待つと、その間、他の場所のアプリも並ばない。
        for directory in directories {
            let result = await scan(directory)
            guard result != scans[directory] else { continue }

            scans[directory] = result
            merge(in: directories)
        }
    }

    private func merge(in directories: [URL]) {
        applications = Self.merge(directories.compactMap { scans[$0] })
    }

    /// 同じアプリを 1 つにまとめて、名前の順に並べる。先の場所で見つけたものを残す。
    nonisolated static func merge(_ scans: [FolderScan]) -> [Application] {
        // Safari のように、置き場所にあるのがリンクのアプリがある。
        // リンクの先を別の置き場所として探しても、2 つ並べない。
        var seen: Set<URL> = []
        let unique = scans.flatMap(\.found).filter { seen.insert($0.target).inserted }

        return unique.map(\.application)
            .sorted { $0.name.localizedStandardCompare($1.name) == .orderedAscending }
    }

    /// `directory` からアプリを探す。
    nonisolated static func scan(_ directory: URL) -> FolderScan {
        var result = FolderScan()

        func visit(_ url: URL, depth: Int) {
            if url.pathExtension == "app" {
                result.found.append(
                    .init(application: application(at: url), target: url.resolvingSymlinksInPath()))
                return
            }

            guard depth <= maxFolderDepth else { return }

            let children: [URL]
            do {
                children = try FileManager.default.contentsOfDirectory(
                    at: url, includingPropertiesForKeys: Array(folderKeys),
                    options: [.skipsHiddenFiles])
            } catch {
                if depth == 0 {
                    let isMissing = (error as? CocoaError)?.code == .fileReadNoSuchFile
                    result.problem = isMissing ? .notFound : .notReadable
                }
                return
            }

            for child in children where mayContainApplication(child) {
                visit(child, depth: depth + 1)
            }
        }

        visit(directory, depth: 0)

        return result
    }

    // 「ユーティリティ」や、ベンダーごとのフォルダの中まで。それより深いところにあるのは、
    // 開発ツールが抱える部品など、ランチャーから開くものではないことが多い。
    // リンクが循環していても、この深さで止まる。
    private nonisolated static let maxFolderDepth = 2

    private nonisolated static let folderKeys: Set<URLResourceKey> = [
        .isDirectoryKey, .isSymbolicLinkKey, .isPackageKey,
    ]

    /// `url` が、アプリか、中を探すフォルダか。
    private nonisolated static func mayContainApplication(_ url: URL) -> Bool {
        if url.pathExtension == "app" { return true }

        guard let values = try? url.resourceValues(forKeys: folderKeys) else { return false }

        // リンクの先は、開いてみるまでフォルダか分からない。
        if values.isSymbolicLink == true { return true }

        // 写真のライブラリのようなパッケージの中を読むと、macOS がユーザーに許可を尋ねる。
        return values.isDirectory == true && values.isPackage != true
    }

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

        let bundleNames = [info?["CFBundleDisplayName"], info?["CFBundleName"]]
            .compactMap { $0 as? String }
        let knownNames = (info?["CFBundleIdentifier"] as? String)
            .map(KnownApplicationNames.of(bundleIdentifier:))

        var otherNames: [String] = []
        for candidate in [fileName] + bundleNames + (knownNames ?? [])
        where !candidate.isEmpty && candidate != name && !otherNames.contains(candidate) {
            otherNames.append(candidate)
        }

        return Application(url: url, name: name, otherNames: otherNames)
    }
}
