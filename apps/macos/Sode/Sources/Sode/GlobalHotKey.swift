import Carbon.HIToolbox
import SodeKit

/// どのアプリが前面にあっても効くホットキー。持っている間だけ効く。
@MainActor
final class GlobalHotKey {
    struct RegistrationError: Error {
        let status: OSStatus

        /// 他のアプリが、この組み合わせを自分だけで使うものとして登録している。
        var isTakenByAnotherApp: Bool { status == OSStatus(eventHotKeyExistsErr) }
    }

    private static let signature = OSType(0x736F_6465)  // 'sode'
    private static var lastID: UInt32 = 0

    private let id: UInt32
    private let onPress: () -> Void

    // init で登録した後は、deinit で解除するまで触らない。
    nonisolated(unsafe) private var handler: EventHandlerRef?
    nonisolated(unsafe) private var registration: EventHotKeyRef?

    /// `onPress` は、押されるたびにメインスレッドで呼ばれる。
    ///
    /// 登録できないときは `RegistrationError` を投げる。他のアプリが同じ組み合わせを
    /// 使っていても、ほとんどの場合は登録できる。そのときに押すと、どちらのアプリにも届く。
    init(_ hotKey: HotKey, onPress: @escaping () -> Void) throws {
        Self.lastID += 1
        id = Self.lastID
        self.onPress = onPress

        let keyCode = UInt32(hotKey.keyCode)
        let modifiers = UInt32(hotKey.modifiers.carbonFlags)
        let hotKeyID = EventHotKeyID(signature: Self.signature, id: id)

        // 他のアプリが自分だけで使うものとして登録している組み合わせは、普通に登録すると
        // 成功するのに、押しても届かない。同じ登録の仕方を試すと、そのときだけ失敗する。
        // 試した登録は残さない。残すと、同じ組み合わせを使う他のアプリに届かなくなる。
        var probe: EventHotKeyRef?
        let probed = RegisterEventHotKey(
            keyCode, modifiers, hotKeyID, GetApplicationEventTarget(),
            OptionBits(kEventHotKeyExclusive), &probe)
        if let probe { UnregisterEventHotKey(probe) }
        guard probed == noErr else { throw RegistrationError(status: probed) }

        // キー入力を見張る方法（NSEvent のグローバルモニターやイベントタップ）は
        // アクセシビリティの許可が要る。Carbon のホットキーは許可なしで登録できる。
        var eventType = EventTypeSpec(
            eventClass: OSType(kEventClassKeyboard), eventKind: UInt32(kEventHotKeyPressed))
        let installed = InstallEventHandler(
            GetApplicationEventTarget(),
            { _, event, userData in
                guard let userData else { return OSStatus(eventNotHandledErr) }

                let hotKey = Unmanaged<GlobalHotKey>.fromOpaque(userData).takeUnretainedValue()

                return MainActor.assumeIsolated { hotKey.handle(event) }
            },
            1, &eventType, Unmanaged.passUnretained(self).toOpaque(), &handler)
        guard installed == noErr else { throw RegistrationError(status: installed) }

        let registered = RegisterEventHotKey(
            keyCode, modifiers, hotKeyID, GetApplicationEventTarget(), 0, &registration)
        guard registered == noErr else { throw RegistrationError(status: registered) }
    }

    deinit {
        if let registration { UnregisterEventHotKey(registration) }

        // ハンドラーは self を保持せずに指している。
        if let handler { RemoveEventHandler(handler) }
    }

    private func handle(_ event: EventRef?) -> OSStatus {
        var pressed = EventHotKeyID()
        let status = GetEventParameter(
            event, EventParamName(kEventParamDirectObject), EventParamType(typeEventHotKeyID), nil,
            MemoryLayout<EventHotKeyID>.size, nil, &pressed)

        // ホットキーを付け替える間は、このアプリのホットキーが 2 つある。
        // 自分のものでなければ、もう一方のハンドラーに回す。
        guard status == noErr, pressed.signature == Self.signature, pressed.id == id else {
            return OSStatus(eventNotHandledErr)
        }

        onPress()

        return noErr
    }
}
