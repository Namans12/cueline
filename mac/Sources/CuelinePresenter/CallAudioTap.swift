import AVFoundation
import CoreAudio
import os

/// The call's audio for Ask: a Core Audio process tap of everything the Mac plays except Cueline's own sound, read
/// through a private aggregate device (so it works with headphones too). The user still hears the call. Buffers go
/// to the sink as the tap gives them (48 kHz stereo Float32 on the Macs tried); the analyzer session converts them,
/// as it does the microphone's. Nothing is recorded or kept. Used from the main actor; the reader runs on its queue.
final class CallAudioTap {
    struct Failure: Error, CustomStringConvertible {
        let step: String
        let status: OSStatus
        var description: String { "could not \(step) (status \(status))" }
    }

    private let sink: AudioSink
    private var tapID = AudioObjectID(kAudioObjectUnknown)
    private var deviceID = AudioObjectID(kAudioObjectUnknown)
    private var procID: AudioDeviceIOProcID?
    private let queue = DispatchQueue(label: "app.cueline.presenter.call-audio", qos: .userInitiated)

    init(sink: AudioSink) { self.sink = sink }

    deinit { stop() }

    func start() throws {
        stop()
        guard #available(macOS 14.2, *) else { throw Failure(step: "tap audio before macOS 14.2", status: 0) }
        do { try open() } catch {
            speechLog.error("call audio: \(String(describing: error), privacy: .public)")
            stop()
            throw error
        }
    }

    /// Stops reading and removes the device and the tap. Safe to call again.
    func stop() {
        if let id = procID {
            AudioDeviceStop(deviceID, id)
            AudioDeviceDestroyIOProcID(deviceID, id)
            procID = nil
        }
        if deviceID != kAudioObjectUnknown {
            AudioHardwareDestroyAggregateDevice(deviceID)
            deviceID = AudioObjectID(kAudioObjectUnknown)
        }
        if tapID != kAudioObjectUnknown {
            if #available(macOS 14.2, *) { AudioHardwareDestroyProcessTap(tapID) }
            tapID = AudioObjectID(kAudioObjectUnknown)
        }
    }

    @available(macOS 14.2, *)
    private func open() throws {
        guard let own = Self.ownProcess() else { throw Failure(step: "find Cueline's own audio", status: 0) }
        let tap = CATapDescription(stereoGlobalTapButExcludeProcesses: [own])
        tap.uuid = UUID()
        tap.name = "Cueline call audio"
        tap.isPrivate = true
        tap.muteBehavior = .unmuted
        try check("create the tap", AudioHardwareCreateProcessTap(tap, &tapID))

        let output = try Self.defaultOutputUID()
        let device: [String: Any] = [
            kAudioAggregateDeviceNameKey: "Cueline call audio",
            kAudioAggregateDeviceUIDKey: UUID().uuidString,
            kAudioAggregateDeviceMainSubDeviceKey: output,
            kAudioAggregateDeviceIsPrivateKey: true,
            kAudioAggregateDeviceIsStackedKey: false,
            kAudioAggregateDeviceTapAutoStartKey: true,
            kAudioAggregateDeviceSubDeviceListKey: [[kAudioSubDeviceUIDKey: output]],
            kAudioAggregateDeviceTapListKey: [[kAudioSubTapDriftCompensationKey: true,
                                               kAudioSubTapUIDKey: tap.uuid.uuidString]],
        ]
        try check("create the device", AudioHardwareCreateAggregateDevice(device as CFDictionary, &deviceID))

        var description = AudioStreamBasicDescription()
        try check("read the tap's format", Self.get(tapID, kAudioTapPropertyFormat, &description))
        guard let format = AVAudioFormat(streamDescription: &description) else {
            throw Failure(step: "use the tap's format", status: 0)
        }
        try check("add the reader", AudioDeviceCreateIOProcIDWithBlock(&procID, deviceID, queue, Self.reader(format, sink)))
        try check("start the device", AudioDeviceStart(deviceID, procID))
    }

    /// The reader block runs on the audio queue: the buffer points at Core Audio's memory, so the sink must use it
    /// before returning (the analyzer feeder converts it at once).
    nonisolated private static func reader(_ format: AVAudioFormat, _ sink: AudioSink) -> AudioDeviceIOBlock {
        { _, input, _, _, _ in
            guard let buffer = AVAudioPCMBuffer(pcmFormat: format, bufferListNoCopy: input, deallocator: nil) else { return }
            sink.send(buffer)
        }
    }

    private func check(_ step: String, _ status: OSStatus) throws {
        guard status == noErr else { throw Failure(step: step, status: status) }
    }

    // MARK: Core Audio properties

    /// Cueline's own process as Core Audio knows it, so the tap leaves out its sound.
    static func ownProcess() -> AudioObjectID? {
        var pid = getpid()
        var object = AudioObjectID(kAudioObjectUnknown)
        var size = UInt32(MemoryLayout<AudioObjectID>.size)
        var address = Self.address(kAudioHardwarePropertyTranslatePIDToProcessObject)
        let status = AudioObjectGetPropertyData(AudioObjectID(kAudioObjectSystemObject), &address,
                                                UInt32(MemoryLayout<pid_t>.size), &pid, &size, &object)
        return status == noErr && object != kAudioObjectUnknown ? object : nil
    }

    private static func defaultOutputUID() throws -> String {
        var device = AudioObjectID(kAudioObjectUnknown)
        var status = get(AudioObjectID(kAudioObjectSystemObject), kAudioHardwarePropertyDefaultOutputDevice, &device)
        guard status == noErr, device != kAudioObjectUnknown else { throw Failure(step: "find the output device", status: status) }
        var uid: Unmanaged<CFString>?
        status = get(device, kAudioDevicePropertyDeviceUID, &uid)
        guard status == noErr, let uid else { throw Failure(step: "read the output device", status: status) }
        return uid.takeRetainedValue() as String
    }

    private static func get<T>(_ object: AudioObjectID, _ selector: AudioObjectPropertySelector, _ value: inout T) -> OSStatus {
        var address = Self.address(selector)
        var size = UInt32(MemoryLayout<T>.size)
        return withUnsafeMutablePointer(to: &value) { AudioObjectGetPropertyData(object, &address, 0, nil, &size, $0) }
    }

    private static func address(_ selector: AudioObjectPropertySelector) -> AudioObjectPropertyAddress {
        AudioObjectPropertyAddress(mSelector: selector, mScope: kAudioObjectPropertyScopeGlobal,
                                   mElement: kAudioObjectPropertyElementMain)
    }
}
