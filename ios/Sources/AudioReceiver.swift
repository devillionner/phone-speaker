import Foundation
import AVFoundation
import Network
import UIKit

/// Listens on TCP port 7777 (reached from the PC through the USB cable via usbmuxd)
/// and plays incoming raw audio: 48 kHz, stereo, signed 16-bit little-endian, interleaved.
final class AudioReceiver: ObservableObject {
    static let port: NWEndpoint.Port = 7777
    static let sampleRate: Double = 48000
    static let baseLatencyMs: Double = 50
    static let maxExtraQueueMs: Double = 120

    @Published var statusText = "Запускаю…"
    @Published var isConnected = false
    @Published var isStreaming = false
    @Published var extraDelayMs: Double {
        didSet {
            UserDefaults.standard.set(extraDelayMs, forKey: "extraDelayMs")
            updateTarget()
        }
    }

    private let engine = AVAudioEngine()
    private let player = AVAudioPlayerNode()
    private let format = AVAudioFormat(standardFormatWithSampleRate: 48000, channels: 2)!

    private let netQueue = DispatchQueue(label: "phonespeaker.net")
    private var listener: NWListener?
    private var connection: NWConnection?
    private var pending = Data()

    private let lock = NSLock()
    private var queuedFrames = 0
    private var targetFrames = 2400
    private var generation = 0
    private var lastDataTime = Date.distantPast

    private var statusTimer: Timer?

    init() {
        extraDelayMs = UserDefaults.standard.object(forKey: "extraDelayMs") as? Double ?? 0
        updateTarget()
        setupAudio()

        let nc = NotificationCenter.default
        nc.addObserver(self, selector: #selector(handleInterruption(_:)),
                       name: AVAudioSession.interruptionNotification, object: nil)
        nc.addObserver(self, selector: #selector(handleConfigChange(_:)),
                       name: .AVAudioEngineConfigurationChange, object: engine)
        nc.addObserver(self, selector: #selector(handleBecameActive(_:)),
                       name: UIApplication.didBecomeActiveNotification, object: nil)

        statusTimer = Timer.scheduledTimer(withTimeInterval: 0.5, repeats: true) { [weak self] _ in
            self?.refreshStatus()
        }
        netQueue.async { [weak self] in self?.startListener() }
    }

    // MARK: - Audio

    private func updateTarget() {
        let frames = Int((Self.baseLatencyMs + extraDelayMs) / 1000 * Self.sampleRate)
        lock.lock()
        targetFrames = frames
        lock.unlock()
    }

    private func setupAudio() {
        let session = AVAudioSession.sharedInstance()
        do {
            try session.setCategory(.playback, mode: .default, options: [.mixWithOthers])
            try session.setPreferredIOBufferDuration(0.005)
            try session.setActive(true)
        } catch {
            print("Audio session error: \(error)")
        }
        engine.attach(player)
        engine.connect(player, to: engine.mainMixerNode, format: format)
        startEngine()
    }

    private func startEngine() {
        do {
            if !engine.isRunning { try engine.start() }
            if !player.isPlaying { player.play() }
        } catch {
            print("Engine start error: \(error)")
        }
    }

    private func restartAudio() {
        lock.lock()
        generation += 1
        queuedFrames = 0
        lock.unlock()
        player.stop()
        try? AVAudioSession.sharedInstance().setActive(true)
        startEngine()
    }

    @objc private func handleConfigChange(_ note: Notification) {
        DispatchQueue.main.async { [weak self] in self?.restartAudio() }
    }

    @objc private func handleInterruption(_ note: Notification) {
        guard let info = note.userInfo,
              let raw = info[AVAudioSessionInterruptionTypeKey] as? UInt,
              let type = AVAudioSession.InterruptionType(rawValue: raw) else { return }
        if type == .ended {
            DispatchQueue.main.async { [weak self] in self?.restartAudio() }
        }
    }

    @objc private func handleBecameActive(_ note: Notification) {
        if !engine.isRunning || !player.isPlaying { restartAudio() }
    }

    // MARK: - Network

    private func startListener() {
        do {
            let params = NWParameters.tcp
            params.allowLocalEndpointReuse = true
            let newListener = try NWListener(using: params, on: Self.port)
            newListener.newConnectionHandler = { [weak self] conn in self?.accept(conn) }
            newListener.stateUpdateHandler = { [weak self] state in
                guard let self = self else { return }
                switch state {
                case .failed:
                    self.listener?.cancel()
                    self.listener = nil
                    self.netQueue.asyncAfter(deadline: .now() + 1) { self.startListener() }
                default:
                    break
                }
            }
            newListener.start(queue: netQueue)
            listener = newListener
        } catch {
            print("Listener error: \(error)")
            netQueue.asyncAfter(deadline: .now() + 1) { [weak self] in self?.startListener() }
        }
    }

    private func accept(_ conn: NWConnection) {
        connection?.cancel()
        connection = conn
        pending = Data()
        conn.stateUpdateHandler = { [weak self, weak conn] state in
            guard let self = self, let conn = conn else { return }
            switch state {
            case .ready:
                self.setConnected(true)
            case .failed, .cancelled:
                if self.connection === conn {
                    self.connection = nil
                    self.setConnected(false)
                }
            default:
                break
            }
        }
        conn.start(queue: netQueue)
        receive(on: conn)
    }

    private func receive(on conn: NWConnection) {
        conn.receive(minimumIncompleteLength: 1, maximumLength: 65536) { [weak self] data, _, isComplete, error in
            guard let self = self else { return }
            if self.connection === conn, let data = data, !data.isEmpty {
                self.handle(data)
            }
            if isComplete || error != nil {
                conn.cancel()
                return
            }
            self.receive(on: conn)
        }
    }

    private func setConnected(_ value: Bool) {
        DispatchQueue.main.async { [weak self] in
            self?.isConnected = value
            self?.refreshStatus()
        }
    }

    // MARK: - Playback of received data

    private func handle(_ data: Data) {
        pending.append(data)
        let bytesPerFrame = 4
        let frames = pending.count / bytesPerFrame
        guard frames > 0 else { return }
        let usableBytes = frames * bytesPerFrame

        guard let buffer = AVAudioPCMBuffer(pcmFormat: format, frameCapacity: AVAudioFrameCount(frames)),
              let channels = buffer.floatChannelData else { return }
        buffer.frameLength = AVAudioFrameCount(frames)
        let left = channels[0]
        let right = channels[1]

        pending.withUnsafeBytes { (raw: UnsafeRawBufferPointer) in
            for i in 0..<frames {
                let o = i * bytesPerFrame
                let l = Int16(bitPattern: UInt16(raw[o]) | (UInt16(raw[o + 1]) << 8))
                let r = Int16(bitPattern: UInt16(raw[o + 2]) | (UInt16(raw[o + 3]) << 8))
                left[i] = Float(l) / 32768
                right[i] = Float(r) / 32768
            }
        }

        if usableBytes == pending.count {
            pending = Data()
        } else {
            pending = Data(pending.dropFirst(usableBytes))
        }

        lock.lock()
        lastDataTime = Date()
        lock.unlock()

        schedule(buffer)
    }

    private func schedule(_ buffer: AVAudioPCMBuffer) {
        lock.lock()
        let queued = queuedFrames
        let target = targetFrames
        let gen = generation
        lock.unlock()

        if !player.isPlaying {
            DispatchQueue.main.async { [weak self] in self?.startEngine() }
        }

        let maxQueued = target + Int(Self.maxExtraQueueMs / 1000 * Self.sampleRate)
        if queued > maxQueued {
            return // too far behind: drop this chunk to keep latency low
        }

        if queued == 0 && target > 0,
           let silence = AVAudioPCMBuffer(pcmFormat: format, frameCapacity: AVAudioFrameCount(target)),
           let ch = silence.floatChannelData {
            silence.frameLength = AVAudioFrameCount(target)
            ch[0].initialize(repeating: 0, count: target)
            ch[1].initialize(repeating: 0, count: target)
            enqueue(silence, generation: gen)
        }
        enqueue(buffer, generation: gen)
    }

    private func enqueue(_ buffer: AVAudioPCMBuffer, generation gen: Int) {
        let n = Int(buffer.frameLength)
        lock.lock()
        queuedFrames += n
        lock.unlock()
        player.scheduleBuffer(buffer, completionCallbackType: .dataConsumed) { [weak self] _ in
            guard let self = self else { return }
            self.lock.lock()
            if self.generation == gen {
                self.queuedFrames = max(0, self.queuedFrames - n)
            }
            self.lock.unlock()
        }
    }

    // MARK: - Status

    private func refreshStatus() {
        lock.lock()
        let last = lastDataTime
        lock.unlock()
        let streaming = isConnected && Date().timeIntervalSince(last) < 1.0
        if isStreaming != streaming { isStreaming = streaming }

        let text: String
        if !isConnected {
            text = "Чекаю на ноутбук.\nПідключи кабель і запусти PhoneSpeaker.exe"
        } else if streaming {
            text = "Звук з ноутбука йде ✅"
        } else {
            text = "Ноутбук підключено, чекаю звук…"
        }
        if statusText != text { statusText = text }
    }
}
