import Foundation

/// ランチャーを出すホットキーの設定。今の組み合わせと、それが効いているかを持つ。
@MainActor
public final class HotKeySetting {
    /// 組み合わせをホットキーとして登録する。登録できたら、登録を表すものを返す。
    /// 返したものが持たれている間だけ、ホットキーが効く。登録できなければエラーを投げる。
    public typealias Register = @MainActor (HotKey) throws -> Any

    /// ホットキーを変えられなかった理由。
    public enum ChangeError: Error {
        /// ホットキーにできない組み合わせ。
        case invalid(HotKey.Problem)

        /// macOS のショートカットが使っている組み合わせ。登録はできるが、押しても届かない。
        case usedBySystem

        /// 登録できなかった。`Register` が投げたエラーを持つ。
        case notRegistered(any Error)
    }

    private let store: HotKeyStore
    private let systemShortcuts: @MainActor () -> [HotKey]
    private let register: Register

    private var registration: Any?

    /// 設定されているホットキー。
    public private(set) var hotKey: HotKey

    /// 設定されているホットキーが、今効くか。
    public var isActive: Bool { registration != nil }

    /// `hotKey` が変わった後に呼ばれる。
    public var onChange: (() -> Void)?

    /// 保存してあるホットキーで作る。`activate()` を呼ぶまで、ホットキーは効かない。
    ///
    /// `systemShortcuts` は、macOS のショートカットのうち、今有効なものを返す。
    public init(
        store: HotKeyStore, systemShortcuts: @escaping @MainActor () -> [HotKey],
        register: @escaping Register
    ) {
        self.store = store
        self.systemShortcuts = systemShortcuts
        self.register = register

        hotKey = store.load()
    }

    /// 設定されているホットキーを効くようにする。もう効いているときは何もしない。
    /// 登録できないときは、`Register` のエラーを投げる。設定は変わらない。
    public func activate() throws {
        guard registration == nil else { return }

        registration = try register(hotKey)
    }

    /// 設定は変えずに、ホットキーを効かなくする。`activate()` で戻す。
    ///
    /// 止めている間は、今のホットキーの組み合わせも、普通のキー入力としてこのアプリに届く。
    public func suspend() {
        registration = nil
    }

    /// ホットキーを `newHotKey` に変えて、保存する。変えた後は、止めていたときでも効く。
    ///
    /// 変えられないときは、設定は変わらず、前のホットキーが効いていればそのまま効く。
    public func change(to newHotKey: HotKey) throws(ChangeError) {
        if let problem = newHotKey.problem { throw .invalid(problem) }

        // 同じ組み合わせは、1 つのアプリから二重には登録できない。
        if newHotKey == hotKey, isActive { return }

        if systemShortcuts().contains(newHotKey) { throw .usedBySystem }

        do {
            // 前の登録は、新しい登録を代入したときに外れる。
            registration = try register(newHotKey)
        } catch {
            throw .notRegistered(error)
        }

        guard newHotKey != hotKey else { return }

        hotKey = newHotKey
        store.save(newHotKey)
        onChange?()
    }
}
