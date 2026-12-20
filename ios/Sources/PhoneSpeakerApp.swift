import SwiftUI

@main
struct PhoneSpeakerApp: App {
    @StateObject private var receiver = AudioReceiver()

    var body: some Scene {
        WindowGroup {
            ContentView(receiver: receiver)
        }
    }
}

struct ContentView: View {
    @ObservedObject var receiver: AudioReceiver

    var body: some View {
        VStack(spacing: 28) {
            Image(systemName: receiver.isStreaming ? "speaker.wave.3.fill" : "speaker.slash.fill")
                .font(.system(size: 64))
                .foregroundColor(receiver.isStreaming ? .green : .secondary)

            Text(receiver.statusText)
                .font(.headline)
                .multilineTextAlignment(.center)

            VStack(alignment: .leading, spacing: 8) {
                Text("Затримка звуку: \(Int(receiver.extraDelayMs)) мс")
                    .font(.subheadline)
                Slider(value: $receiver.extraDelayMs, in: 0...500, step: 10)
                Text("Якщо звук випереджає картинку — збільш затримку.")
                    .font(.footnote)
                    .foregroundColor(.secondary)
            }

            Text("Можна перемкнутися в spacedesk — звук гратиме у фоні.")
                .font(.footnote)
                .foregroundColor(.secondary)
                .multilineTextAlignment(.center)
        }
        .padding(32)
    }
}
