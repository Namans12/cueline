import Carbon.HIToolbox
import PresenterCore

/// Global keys through Carbon's RegisterEventHotKey. These never take focus and the pressed key is not
/// passed on to the frontmost app.
@MainActor final class HotKeys {
    private let handler: (Action) -> Void
    private var refs: [EventHotKeyRef] = []
    private var installed = false
    private static let signature: OSType = 0x43554C4E  // 'CULN'

    init(handler: @escaping (Action) -> Void) { self.handler = handler }

    fileprivate func fire(_ id: UInt32) {
        let all = Action.allCases
        if Int(id) < all.count { handler(all[Int(id)]) }
    }

    private func installHandlerOnce() {
        guard !installed else { return }
        installed = true
        var spec = EventTypeSpec(eventClass: OSType(kEventClassKeyboard), eventKind: UInt32(kEventHotKeyPressed))
        let me = Unmanaged.passUnretained(self).toOpaque()
        InstallEventHandler(GetApplicationEventTarget(), { _, event, user in
            guard let event, let user else { return OSStatus(eventNotHandledErr) }
            var hk = EventHotKeyID()
            let status = GetEventParameter(event, EventParamName(kEventParamDirectObject), EventParamType(typeEventHotKeyID),
                                           nil, MemoryLayout<EventHotKeyID>.size, nil, &hk)
            guard status == noErr else { return status }
            let id = hk.id
            let keys = Unmanaged<HotKeys>.fromOpaque(user).takeUnretainedValue()
            MainActor.assumeIsolated { keys.fire(id) }
            return noErr
        }, 1, &spec, me, nil)
    }

    func unregisterAll() {
        for r in refs { UnregisterEventHotKey(r) }
        refs = []
    }

    /// Replaces all registered keys. Returns the actions whose combo the system refused.
    @discardableResult
    func register(_ keys: [Action: KeyCombo]) -> [Action] {
        installHandlerOnce()
        unregisterAll()
        var refused: [Action] = []
        for (index, action) in Action.allCases.enumerated() {
            guard let combo = keys[action] else { continue }
            var ref: EventHotKeyRef?
            let id = EventHotKeyID(signature: Self.signature, id: UInt32(index))
            let status = RegisterEventHotKey(combo.keyCode, combo.carbonModifiers, id, GetApplicationEventTarget(), 0, &ref)
            if status == noErr, let ref { refs.append(ref) } else { refused.append(action) }
        }
        return refused
    }
}
