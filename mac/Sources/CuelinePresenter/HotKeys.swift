import Carbon.HIToolbox
import PresenterCore

/// Global keys through Carbon's RegisterEventHotKey. These never take focus and the pressed key is not
/// passed on to the frontmost app. The handler hears each key go down (`true`) and come up (`false`); only Ask uses
/// the key up, every other action acts on key down.
@MainActor final class HotKeys {
    private let handler: (Action, Bool) -> Void
    private var refs: [EventHotKeyRef] = []
    private var installed = false
    private static let signature: OSType = 0x43554C4E  // 'CULN'

    init(handler: @escaping (Action, Bool) -> Void) { self.handler = handler }

    fileprivate func fire(_ id: UInt32, down: Bool) {
        let all = Action.allCases
        if Int(id) < all.count { handler(all[Int(id)], down) }
    }

    private func installHandlerOnce() {
        guard !installed else { return }
        installed = true
        var specs = [EventTypeSpec(eventClass: OSType(kEventClassKeyboard), eventKind: UInt32(kEventHotKeyPressed)),
                     EventTypeSpec(eventClass: OSType(kEventClassKeyboard), eventKind: UInt32(kEventHotKeyReleased))]
        let me = Unmanaged.passUnretained(self).toOpaque()
        InstallEventHandler(GetApplicationEventTarget(), { _, event, user in
            guard let event, let user else { return OSStatus(eventNotHandledErr) }
            var hk = EventHotKeyID()
            let status = GetEventParameter(event, EventParamName(kEventParamDirectObject), EventParamType(typeEventHotKeyID),
                                           nil, MemoryLayout<EventHotKeyID>.size, nil, &hk)
            guard status == noErr else { return status }
            let id = hk.id
            let down = GetEventKind(event) == UInt32(kEventHotKeyPressed)
            let keys = Unmanaged<HotKeys>.fromOpaque(user).takeUnretainedValue()
            MainActor.assumeIsolated { keys.fire(id, down: down) }
            return noErr
        }, specs.count, &specs, me, nil)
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
