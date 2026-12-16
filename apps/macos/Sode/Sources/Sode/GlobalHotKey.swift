import Carbon.HIToolbox

/// どのアプリが前面にあっても効くホットキー。持っている間だけ効く。
@MainActor
final class GlobalHotKey {
    struct RegistrationError: Error {
        let status: OSStatus
    }

    private let onPress: () -> Void

    // init で登録した後は、deinit で解除するまで触らない。
    nonisolated(unsafe) private var handler: EventHandlerRef?
    nonisolated(unsafe) private var hotKey: EventHotKeyRef?

    /// `keyCode` は仮想キーコード（`kVK_…`）、`modifiers` は Carbon の修飾キー（`cmdKey` など）の和。
    /// `onPress` は、押されるたびにメインスレッドで呼ばれる。
    ///
    /// このアプリが作るホットキーは 1 つだけにする。押されたホットキーを区別しない。
    init(keyCode: Int, modifiers: Int, onPress: @escaping () -> Void) throws {
        self.onPress = onPress

        // キー入力を見張る方法（NSEvent のグローバルモニターやイベントタップ）は
        // アクセシビリティの許可が要る。Carbon のホットキーは許可なしで登録できる。
        var eventType = EventTypeSpec(
            eventClass: OSType(kEventClassKeyboard), eventKind: UInt32(kEventHotKeyPressed))
        let installed = InstallEventHandler(
            GetApplicationEventTarget(),
            { _, _, userData in
                guard let userData else { return OSStatus(eventNotHandledErr) }

                let hotKey = Unmanaged<GlobalHotKey>.fromOpaque(userData).takeUnretainedValue()
                MainActor.assumeIsolated { hotKey.onPress() }

                return noErr
            },
            1, &eventType, Unmanaged.passUnretained(self).toOpaque(), &handler)
        guard installed == noErr else { throw RegistrationError(status: installed) }

        let id = EventHotKeyID(signature: OSType(0x736F_6465), id: 1)  // 'sode'
        let registered = RegisterEventHotKey(
            UInt32(keyCode), UInt32(modifiers), id, GetApplicationEventTarget(), 0, &hotKey)
        guard registered == noErr else { throw RegistrationError(status: registered) }
    }

    deinit {
        if let hotKey { UnregisterEventHotKey(hotKey) }

        // ハンドラーは self を保持せずに指している。
        if let handler { RemoveEventHandler(handler) }
    }
}
