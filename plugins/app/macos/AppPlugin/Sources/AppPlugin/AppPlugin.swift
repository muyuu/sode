import AppKit
import SodePlugin

/// この Mac に入っているアプリを並べ、起動する。
@MainActor
public final class AppPlugin: Plugin {
    public let id = "app"
    public let title = "アプリ"

    private let standardDirectories: [URL]
    private var applications: InstalledApplications?

    private(set) var folders: ApplicationFolders?

    public convenience init() {
        self.init(standardDirectories: InstalledApplications.standardDirectories)
    }

    /// `standardDirectories` は、登録したフォルダのほかに、いつもアプリを探す場所。
    init(standardDirectories: [URL]) {
        self.standardDirectories = standardDirectories
    }

    public func start(_ host: any PluginHost) {
        let folders = ApplicationFolders(settings: host.settings)
        let applications = InstalledApplications { [standardDirectories] in
            standardDirectories + folders.folders
        }
        applications.onChange = { [weak applications] in
            guard let applications else { return }
            host.setItems(applications.applications.map(\.item))
        }
        self.folders = folders
        self.applications = applications

        // 最初にランチャーを出したときに、もう並べられるようにしておく。
        applications.reload()
    }

    public func launcherWillOpen() {
        // 入れたばかりのアプリは、打ち終える頃には並ぶ。出すのを探し終わるまで待たせない。
        applications?.reload()
    }

    /// アプリを起動する。起動済みなら前面に出す。
    public func run(_ item: PluginItem) async throws {
        // 無いものを渡すと、返ってくるエラーとは別に、macOS も「開けません」のアラートを出す。
        guard FileManager.default.fileExists(atPath: item.id) else {
            throw PluginFailure(
                message: "「\(item.name)」を開けませんでした",
                reason: "\(item.id)\n\nアプリが見つかりません。移動したか、削除されています。")
        }

        try await withCheckedThrowingContinuation {
            (continuation: CheckedContinuation<Void, any Error>) in
            NSWorkspace.shared.openApplication(
                at: URL(filePath: item.id), configuration: NSWorkspace.OpenConfiguration()
            ) { _, error in
                guard let error else {
                    continuation.resume()
                    return
                }

                continuation.resume(
                    throwing: PluginFailure(
                        message: "「\(item.name)」を開けませんでした", reason: error.localizedDescription))
            }
        }
    }

    public func makeSettingsView() -> NSView? {
        guard let folders, let applications else { return nil }

        return ApplicationFoldersView(folders: folders, applications: applications)
    }
}

extension Application {
    fileprivate var item: PluginItem {
        let path = url.path(percentEncoded: false)

        return PluginItem(id: path, name: name, otherNames: otherNames, icon: .file(path: path))
    }
}
