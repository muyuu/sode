import SodeCore
import SodePlugin

/// 使うプラグインの名簿。プラグインの候補をランチャーに渡し、確定された候補を、渡したプラグインに実行させる。
@MainActor
public final class PluginRegistry {
    /// 同じ強さで一致した候補は、この順に並ぶ。
    public let plugins: [any Plugin]

    private let launcher: Launcher
    private let preferences: PluginPreferences

    /// `plugins` の `id` は、重なってはいけない。
    public init(plugins: [any Plugin], launcher: Launcher, preferences: PluginPreferences) {
        precondition(Set(plugins.map(\.id)).count == plugins.count, "プラグインの id が重なっている")

        self.plugins = plugins
        self.launcher = launcher
        self.preferences = preferences
    }

    /// すべてのプラグインを始める。1 度だけ呼ぶ。
    public func start() {
        // ランチャーは、最初に候補を渡した順にプラグインを並べる。候補が届く順で並びが変わらないようにする。
        for plugin in plugins {
            launcher.setItems(pluginId: plugin.id, items: [])
        }

        for plugin in plugins {
            plugin.start(
                Host(
                    pluginID: plugin.id, launcher: launcher,
                    settings: preferences.settings(for: plugin.id)))
        }
    }

    /// ランチャーを出す直前に呼ぶ。
    public func launcherWillOpen() {
        for plugin in plugins {
            plugin.launcherWillOpen()
        }
    }

    /// `pluginID` のプラグインに、`item` を実行させる。失敗は、プラグインが投げたまま投げる。
    public func run(_ item: LauncherItem, of pluginID: String) async throws {
        guard let plugin = plugins.first(where: { $0.id == pluginID }) else {
            preconditionFailure("候補を渡していないプラグイン: \(pluginID)")
        }

        try await plugin.run(PluginItem(item))
    }
}

@MainActor
private final class Host: PluginHost {
    let settings: any PluginSettings

    private let pluginID: String
    private let launcher: Launcher

    init(pluginID: String, launcher: Launcher, settings: any PluginSettings) {
        self.pluginID = pluginID
        self.launcher = launcher
        self.settings = settings
    }

    func setItems(_ items: [PluginItem]) {
        launcher.setItems(pluginId: pluginID, items: items.map(LauncherItem.init))
    }
}

extension LauncherItem {
    fileprivate init(_ item: PluginItem) {
        let icon: LauncherIcon =
            switch item.icon {
            case .file(let path): .file(path: path)
            case .folder(let path): .folder(path: path)
            case .symbol(let name): .symbol(name: name)
            }

        self.init(
            id: item.id, name: item.name, otherNames: item.otherNames, detail: item.detail,
            icon: icon)
    }
}

extension PluginItem {
    fileprivate init(_ item: LauncherItem) {
        let icon: Icon =
            switch item.icon {
            case .file(let path): .file(path: path)
            case .folder(let path): .folder(path: path)
            case .symbol(let name): .symbol(name: name)
            }

        self.init(
            id: item.id, name: item.name, otherNames: item.otherNames, detail: item.detail,
            icon: icon)
    }
}
