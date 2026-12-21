import AVFoundation
import CoreAudio
import os

/// The call's audio for Ask: a Core Audio process tap of everything the Mac plays except Cueline's own sound, read
/// through a private aggregate device that holds only the tap (so it works with headphones too). The user still hears the call. Buffers go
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

        // Tap only: no sub-device, so no device's own input streams (a headset's microphone) are ever started,
        // and the tap is the device's clock.
        let device: [String: Any] = [
            kAudioAggregateDeviceNameKey: "Cueline call audio",
            kAudioAggregateDeviceUIDKey: UUID().uuidString,
            kAudioAggregateDeviceIsPrivateKey: true,
            kAudioAggregateDeviceIsStackedKey: false,
            kAudioAggregateDeviceTapAutoStartKey: true,
            kAudioAggregateDeviceSubDeviceListKey: [] as [Any],
            kAudioAggregateDeviceTapListKey: [[kAudioSubTapUIDKey: tap.uuid.uuidString]],
        ]
        try check("create the device", AudioHardwareCreateAggregateDevice(device as CFDictionary, &deviceID))

        let (pick, format) = try tapStream()
        let counter = Counter(rate: format.sampleRate)
        self.counter = counter
        try check("add the reader", AudioDeviceCreateIOProcIDWithBlock(&procID, deviceID, queue,
                                                                       Self.reader(pick, format, sink, counter)))
        try check("start the device", AudioDeviceStart(deviceID, procID))
    }

    /// Finds the tap's stream among the device's input streams: the tap list comes after any sub-device's streams,
    /// so it is the last input stream, and its format must match the tap's. Its format is the one the buffers use.
    private func tapStream() throws -> (BufferPick, AVAudioFormat) {
        var tapFormat = AudioStreamBasicDescription()
        try check("read the tap's format", Self.get(tapID, kAudioTapPropertyFormat, &tapFormat))
        let streams = Self.objects(deviceID, kAudioDevicePropertyStreams, kAudioObjectPropertyScopeInput)
        var formats: [AudioStreamBasicDescription] = []
        for stream in streams {
            var f = AudioStreamBasicDescription()
            try check("read a stream's format", Self.get(stream, kAudioStreamPropertyVirtualFormat, &f))
            formats.append(f)
        }
        guard var last = formats.last, last.mChannelsPerFrame == tapFormat.mChannelsPerFrame,
              last.mSampleRate == tapFormat.mSampleRate, let format = AVAudioFormat(streamDescription: &last) else {
            throw Failure(step: "find the tap's stream among \(streams.count) input streams", status: 0)
        }
        let buffers = { (f: AudioStreamBasicDescription) -> Int in
            f.mFormatFlags & kAudioFormatFlagIsNonInterleaved != 0 ? Int(f.mChannelsPerFrame) : 1
        }
        let first = formats.dropLast().map(buffers).reduce(0, +)
        let pick = BufferPick(first: first, count: buffers(last))
        streamInfo = "input streams \(streams.count) ("
            + formats.map { "\($0.mChannelsPerFrame) ch \(Int($0.mSampleRate)) Hz" }.joined(separator: ", ")
            + "), tap buffers from index \(first), \(format.isInterleaved ? "interleaved" : "one per channel")"
        return (pick, format)
    }

    /// What the device offers and which buffers are read (for --hear-check).
    private(set) var streamInfo = ""
    private var counter: Counter?
    /// Seconds of call audio the tap has delivered since it started (for --hear-check).
    var secondsHeard: Double { counter?.seconds ?? 0 }

    final class Counter: @unchecked Sendable {
        private let lock = NSLock()
        private var frames = 0.0
        private let rate: Double
        init(rate: Double) { self.rate = rate }
        func add(_ n: AVAudioFrameCount) { lock.lock(); frames += Double(n); lock.unlock() }
        var seconds: Double { lock.lock(); defer { lock.unlock() }; return frames / rate }
    }

    /// The buffers of the tap's stream in each callback, copied into a list of their own.
    final class BufferPick: @unchecked Sendable {
        let first: Int
        let list: UnsafeMutableAudioBufferListPointer
        init(first: Int, count: Int) { self.first = first; list = AudioBufferList.allocate(maximumBuffers: count) }
        deinit { free(list.unsafeMutablePointer) }
    }

    /// The reader block runs on the audio queue: the buffer points at Core Audio's memory, so the sink must use it
    /// before returning (the analyzer feeder converts it at once).
    nonisolated private static func reader(_ pick: BufferPick, _ format: AVAudioFormat, _ sink: AudioSink,
                                           _ counter: Counter) -> AudioDeviceIOBlock {
        { _, input, _, _, _ in
            let all = UnsafeMutableAudioBufferListPointer(UnsafeMutablePointer(mutating: input))
            guard all.count >= pick.first + pick.list.count else { return }
            for i in 0..<pick.list.count { pick.list[i] = all[pick.first + i] }
            guard let buffer = AVAudioPCMBuffer(pcmFormat: format, bufferListNoCopy: pick.list.unsafePointer,
                                                deallocator: nil) else { return }
            counter.add(buffer.frameLength)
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

    /// Whether the default input device (the microphone) is running for any app, for --hear-check.
    static func defaultInputRunning() -> Bool? {
        var device = AudioObjectID(kAudioObjectUnknown)
        var running: UInt32 = 0
        guard get(AudioObjectID(kAudioObjectSystemObject), kAudioHardwarePropertyDefaultInputDevice, &device) == noErr,
              get(device, kAudioDevicePropertyDeviceIsRunningSomewhere, &running) == noErr else { return nil }
        return running != 0
    }

    private static func objects(_ object: AudioObjectID, _ selector: AudioObjectPropertySelector,
                                _ scope: AudioObjectPropertyScope) -> [AudioObjectID] {
        var address = AudioObjectPropertyAddress(mSelector: selector, mScope: scope, mElement: kAudioObjectPropertyElementMain)
        var size: UInt32 = 0
        guard AudioObjectGetPropertyDataSize(object, &address, 0, nil, &size) == noErr, size > 0 else { return [] }
        var ids = [AudioObjectID](repeating: 0, count: Int(size) / MemoryLayout<AudioObjectID>.size)
        guard AudioObjectGetPropertyData(object, &address, 0, nil, &size, &ids) == noErr else { return [] }
        return Array(ids.prefix(Int(size) / MemoryLayout<AudioObjectID>.size))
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
