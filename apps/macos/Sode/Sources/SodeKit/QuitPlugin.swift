import SodePlugin

/// ランチャーから sode を終了する。
@MainActor
public final class QuitPlugin: Plugin {
    public let id = "sode"
    public let title = "sode"

    private let quit: @MainActor () -> Void

    /// `quit` は sode を終わらせる。終われないときは、理由を自分で見せて戻る。
    public init(quit: @escaping @MainActor () -> Void) {
        self.quit = quit
    }

    public func start(_ host: any PluginHost) {
        host.setItems([
            PluginItem(
                id: "quit", name: "sode を終了",
                otherNames: ["sodeを終了する", "終了する", "Quit sode", "Exit sode"],
                icon: .symbol(name: "xmark.circle"))
        ])
    }

    public func run(_ item: PluginItem) async throws {
        quit()
    }
}
