import SodePlugin

/// スリープや再起動などの OS の操作を並べ、行う。
@MainActor
public final class SystemPlugin: Plugin {
    public let id = "system"
    public let title = "OS の操作"

    private let control = SystemControl()

    public init() {}

    public func start(_ host: any PluginHost) {
        host.setItems(
            SystemCommand.allCases.map { command in
                PluginItem(
                    id: command.rawValue, name: command.name, otherNames: command.otherNames,
                    icon: .symbol(name: command.symbolName))
            })
    }

    public func run(_ item: PluginItem) async throws {
        guard let command = SystemCommand(rawValue: item.id) else { return }

        do {
            try control.perform(command)
        } catch {
            throw PluginFailure(
                message: "「\(command.name)」を行えませんでした", reason: String(describing: error))
        }
    }
}
