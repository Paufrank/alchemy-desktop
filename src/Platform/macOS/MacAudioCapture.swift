import Foundation
import CoreAudio
import AudioToolbox

/// System audio loopback capture via macOS 14.2+ CoreAudio Process Tap.
/// Falls back cleanly (zero crashes, zero noise) on macOS 13.0–14.1 or when permission is denied.
final class MacAudioCapture {
    private let alchemyHandle: UnsafeMutableRawPointer?
    private let lock = NSLock()

    private var tapID: AudioObjectID = AudioObjectID(kAudioObjectUnknown)
    private var aggregateID: AudioObjectID = AudioObjectID(kAudioObjectUnknown)
    private var ioProcID: AudioDeviceIOProcID?
    private var leftScratch: [Float] = [Float](repeating: 0, count: 4096)
    private var rightScratch: [Float] = [Float](repeating: 0, count: 4096)

    private(set) var isCapturing: Bool = false
    private(set) var permissionGranted: Bool = false
    private(set) var statusMessage: String = ""

    init(alchemyHandle: UnsafeMutableRawPointer?) {
        self.alchemyHandle = alchemyHandle
    }

    deinit {
        stop()
    }

    @discardableResult
    func start() -> Bool {
        lock.lock()
        defer { lock.unlock() }

        if isCapturing { return true }
        guard alchemyHandle != nil else { return false }

        if #available(macOS 14.2, *) {
            return startProcessTapLocked()
        } else {
            isCapturing = false
            permissionGranted = false
            statusMessage = "macOS 14.2+ required for CoreAudio Process Tap"
            return false
        }
    }

    func stop() {
        lock.lock()
        defer { lock.unlock() }
        stopLocked()
    }

    private func stopLocked() {
        if #available(macOS 14.2, *) {
            if aggregateID != AudioObjectID(kAudioObjectUnknown) {
                if let proc = ioProcID {
                    AudioDeviceStop(aggregateID, proc)
                    AudioDeviceDestroyIOProcID(aggregateID, proc)
                    ioProcID = nil
                }
                AudioHardwareDestroyAggregateDevice(aggregateID)
                aggregateID = AudioObjectID(kAudioObjectUnknown)
            }
            if tapID != AudioObjectID(kAudioObjectUnknown) {
                AudioHardwareDestroyProcessTap(tapID)
                tapID = AudioObjectID(kAudioObjectUnknown)
            }
        }
        isCapturing = false
    }

    @available(macOS 14.2, *)
    private func startProcessTapLocked() -> Bool {
        guard let handle = alchemyHandle else { return false }

        let tapDesc = CATapDescription(stereoGlobalTapButExcludeProcesses: [])
        let tapUUID = UUID()
        tapDesc.uuid = tapUUID
        tapDesc.muteBehavior = .unmuted
        tapDesc.isPrivate = true

        var createdTap = AudioObjectID(kAudioObjectUnknown)
        let tapErr = AudioHardwareCreateProcessTap(tapDesc, &createdTap)
        guard tapErr == noErr, createdTap != AudioObjectID(kAudioObjectUnknown) else {
            permissionGranted = false
            isCapturing = false
            statusMessage = "AudioHardwareCreateProcessTap failed (\(tapErr))"
            return false
        }
        tapID = createdTap

        guard let outputUID = readDefaultOutputDeviceUID() else {
            stopLocked()
            permissionGranted = false
            statusMessage = "Default output device UID unavailable"
            return false
        }

        let aggUID = "com.yarep.alchemydesktop.tap.\(UUID().uuidString)"
        let aggDict: [String: Any] = [
            kAudioAggregateDeviceNameKey: "Alchemy Desktop Tap",
            kAudioAggregateDeviceUIDKey: aggUID,
            kAudioAggregateDeviceMainSubDeviceKey: outputUID,
            kAudioAggregateDeviceIsPrivateKey: true,
            kAudioAggregateDeviceIsStackedKey: false,
            kAudioAggregateDeviceTapAutoStartKey: true,
            kAudioAggregateDeviceSubDeviceListKey: [
                [kAudioSubDeviceUIDKey: outputUID]
            ],
            kAudioAggregateDeviceTapListKey: [
                [
                    kAudioSubTapUIDKey: tapUUID.uuidString,
                    kAudioSubTapDriftCompensationKey: true
                ]
            ]
        ]

        var createdAgg = AudioObjectID(kAudioObjectUnknown)
        let aggErr = AudioHardwareCreateAggregateDevice(aggDict as CFDictionary, &createdAgg)
        guard aggErr == noErr, createdAgg != AudioObjectID(kAudioObjectUnknown) else {
            stopLocked()
            permissionGranted = false
            statusMessage = "AudioHardwareCreateAggregateDevice failed (\(aggErr))"
            return false
        }
        aggregateID = createdAgg

        var createdProc: AudioDeviceIOProcID?
        let procErr = AudioDeviceCreateIOProcIDWithBlock(&createdProc, aggregateID, nil) {
            [weak self] _, inInputData, _, _, _ in
            guard let self = self else { return }
            self.handleAudioInput(inInputData, handle: handle)
        }
        guard procErr == noErr, let proc = createdProc else {
            stopLocked()
            permissionGranted = false
            statusMessage = "AudioDeviceCreateIOProcIDWithBlock failed (\(procErr))"
            return false
        }
        ioProcID = proc

        let startErr = AudioDeviceStart(aggregateID, proc)
        guard startErr == noErr else {
            stopLocked()
            permissionGranted = false
            statusMessage = "AudioDeviceStart failed (\(startErr))"
            return false
        }

        isCapturing = true
        permissionGranted = true
        statusMessage = "CoreAudio Process Tap Active"
        return true
    }

    private func handleAudioInput(_ inInputData: UnsafePointer<AudioBufferList>, handle: UnsafeMutableRawPointer) {
        let abl = UnsafeMutableAudioBufferListPointer(UnsafeMutablePointer(mutating: inInputData))
        guard abl.count > 0 else { return }

        if abl.count >= 2 {
            // Non-interleaved (planar) stereo Float32
            let bL = abl[0]
            let bR = abl[1]
            guard let pL = bL.mData?.assumingMemoryBound(to: Float.self),
                  let pR = bR.mData?.assumingMemoryBound(to: Float.self) else { return }
            let frames = min(Int(bL.mDataByteSize), Int(bR.mDataByteSize)) / MemoryLayout<Float>.size
            if frames > 0 {
                alchemy_push_audio(handle, pL, pR, Int32(frames))
            }
        } else {
            // Interleaved stereo or mono Float32
            let buf = abl[0]
            guard let p = buf.mData?.assumingMemoryBound(to: Float.self) else { return }
            let ch = max(1, Int(buf.mNumberChannels))
            let totalFloats = Int(buf.mDataByteSize) / MemoryLayout<Float>.size
            let frames = totalFloats / ch
            guard frames > 0 else { return }

            if ch == 1 {
                alchemy_push_audio(handle, p, p, Int32(frames))
                return
            }

            let count = min(frames, leftScratch.count)
            leftScratch.withUnsafeMutableBufferPointer { lBuf in
                rightScratch.withUnsafeMutableBufferPointer { rBuf in
                    guard let lp = lBuf.baseAddress, let rp = rBuf.baseAddress else { return }
                    for i in 0..<count {
                        let base = i * ch
                        lp[i] = p[base]
                        rp[i] = p[base + 1]
                    }
                    alchemy_push_audio(handle, lp, rp, Int32(count))
                }
            }
        }
    }

    private func readDefaultOutputDeviceUID() -> String? {
        var devAddr = AudioObjectPropertyAddress(
            mSelector: kAudioHardwarePropertyDefaultOutputDevice,
            mScope: kAudioObjectPropertyScopeGlobal,
            mElement: kAudioObjectPropertyElementMain
        )
        var devID = AudioObjectID(kAudioObjectUnknown)
        var devSize = UInt32(MemoryLayout<AudioObjectID>.size)
        let err1 = AudioObjectGetPropertyData(
            AudioObjectID(kAudioObjectSystemObject),
            &devAddr,
            0,
            nil,
            &devSize,
            &devID
        )
        guard err1 == noErr, devID != AudioObjectID(kAudioObjectUnknown) else { return nil }

        var uidAddr = AudioObjectPropertyAddress(
            mSelector: kAudioDevicePropertyDeviceUID,
            mScope: kAudioObjectPropertyScopeGlobal,
            mElement: kAudioObjectPropertyElementMain
        )
        var cfUID: Unmanaged<CFString>?
        var uidSize = UInt32(MemoryLayout<Unmanaged<CFString>?>.size)
        let err2 = AudioObjectGetPropertyData(devID, &uidAddr, 0, nil, &uidSize, &cfUID)
        guard err2 == noErr, let retained = cfUID?.takeRetainedValue() else { return nil }
        return retained as String
    }
}
