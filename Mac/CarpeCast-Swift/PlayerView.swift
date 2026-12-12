import SwiftUI
import AppKit

struct PlayerView: View {
    private var mediaManager: MediaManager { MediaManager.shared }
    @AppStorage("language") private var language: String = "System"
    @State private var isDragging = false
    @State private var dragPosition: Double = 0.0

    var body: some View {
        ZStack {
            artworkBackground

            VStack {
                Spacer()
                info
                progress
                controls
            }
        }
        .navigationTitle(localized("Now Playing"))
        .navigationSubtitle(mediaManager.artist)
    }

    private var artworkBackground: some View {
        GeometryReader { geo in
            ZStack {
                if let image = artworkImage {
                    Image(nsImage: image)
                        .resizable()
                        .aspectRatio(contentMode: .fill)
                        .frame(width: geo.size.width, height: geo.size.height)
                        .clipped()
                        .mask(
                            LinearGradient(
                                gradient: Gradient(colors: [.white, .white, .clear]),
                                startPoint: .top,
                                endPoint: .bottom
                            )
                        )
                        .opacity(0.85)
                        .id(mediaManager.albumArtBase64)
                        .transition(.opacity)
                } else {
                    Image(systemName: "music.note")
                        .resizable()
                        .aspectRatio(contentMode: .fit)
                        .frame(width: 110, height: 110)
                        .foregroundStyle(.quaternary)
                        .frame(width: geo.size.width, height: geo.size.height)
                }
            }
            .frame(width: geo.size.width, height: geo.size.height)
            .animation(.smooth(duration: 0.5), value: mediaManager.albumArtBase64)
        }
        .ignoresSafeArea()
    }

    private var info: some View {
        VStack(alignment: .leading, spacing: 6) {
            if let sourceApplication {
                Button {
                    NSWorkspace.shared.open(sourceApplication.url)
                } label: {
                    HStack(spacing: 6) {
                        Image(nsImage: sourceApplication.icon)
                            .resizable()
                            .frame(width: 16, height: 16)
                        Text(sourceApplication.name)
                            .font(.caption)
                            .fontWeight(.semibold)
                    }
                    .padding(.horizontal, 12)
                    .padding(.vertical, 7)
                }
                .buttonStyle(.plain)
                .glassEffect(.regular, in: .capsule)
                .padding(.bottom, 8)
            }

            Text(displayTitle)
                .font(.largeTitle)
                .fontWeight(.bold)
                .lineLimit(1)
                .contentTransition(.interpolate)

            Text(displayArtist)
                .font(.title3)
                .foregroundStyle(.secondary)
                .lineLimit(1)
                .contentTransition(.interpolate)

            Text(displayAlbum)
                .font(.subheadline)
                .foregroundStyle(.tertiary)
                .lineLimit(1)
                .contentTransition(.interpolate)
        }
        .frame(maxWidth: .infinity, alignment: .leading)
        .padding(.horizontal, 36)
        .animation(.smooth(duration: 0.35), value: mediaManager.title)
    }

    private var progress: some View {
        VStack(spacing: 6) {
            Slider(
                value: Binding(
                    get: { isDragging ? dragPosition : mediaManager.position },
                    set: { dragPosition = $0 }
                ),
                in: 0...max(mediaManager.duration, 1)
            ) { editing in
                isDragging = editing
                if !editing {
                    mediaManager.sendCommand("SEEK:\(dragPosition)")
                }
            }

            HStack {
                Text(formatTime(ms: isDragging ? dragPosition : mediaManager.position))
                Spacer()
                Text(formatTime(ms: mediaManager.duration))
            }
            .font(.caption.monospacedDigit())
            .foregroundStyle(.secondary)
        }
        .frame(maxWidth: .infinity)
        .padding(.horizontal, 36)
        .padding(.top, 16)
    }

    private var controls: some View {
        GlassEffectContainer(spacing: 18) {
            HStack(spacing: 18) {
                Button {
                    mediaManager.sendCommand("PREV")
                } label: {
                    Image(systemName: "backward.fill")
                        .font(.system(size: 20, weight: .semibold))
                        .frame(width: 44, height: 44)
                }
                .buttonStyle(.glass)
                .buttonBorderShape(.circle)

                Button {
                    mediaManager.sendCommand("PLAY")
                } label: {
                    Image(systemName: mediaManager.isPlaying ? "pause.fill" : "play.fill")
                        .font(.system(size: 26, weight: .bold))
                        .contentTransition(.symbolEffect(.replace))
                        .frame(width: 56, height: 56)
                }
                .buttonStyle(.glassProminent)
                .buttonBorderShape(.circle)

                Button {
                    mediaManager.sendCommand("NEXT")
                } label: {
                    Image(systemName: "forward.fill")
                        .font(.system(size: 20, weight: .semibold))
                        .frame(width: 44, height: 44)
                }
                .buttonStyle(.glass)
                .buttonBorderShape(.circle)
            }
        }
        .animation(.smooth(duration: 0.25), value: mediaManager.isPlaying)
        .padding(.top, 20)
        .padding(.bottom, 40)
    }

    private var displayTitle: String {
        mediaManager.title.isEmpty ? localized("Not Playing") : mediaManager.title
    }

    private var displayArtist: String {
        mediaManager.artist.isEmpty ? localized("Artist") : mediaManager.artist
    }

    private var displayAlbum: String {
        mediaManager.album.isEmpty ? localized("Album") : mediaManager.album
    }

    private var artworkImage: NSImage? {
        guard let base64 = mediaManager.albumArtBase64.components(separatedBy: ",").last,
              let data = Data(base64Encoded: base64, options: .ignoreUnknownCharacters) else {
            return nil
        }
        return NSImage(data: data)
    }

    private func formatTime(ms: Double) -> String {
        let totalSeconds = Int(ms / 1000)
        let minutes = totalSeconds / 60
        let seconds = totalSeconds % 60
        return String(format: "%d:%02d", minutes, seconds)
    }

    private var sourceApplication: (name: String, icon: NSImage, url: URL)? {
        guard let bundleIdentifier = mediaManager.sourceBundleIdentifier,
              let url = NSWorkspace.shared.urlForApplication(withBundleIdentifier: bundleIdentifier),
              let bundle = Bundle(url: url) else {
            return nil
        }

        let name = bundle.object(forInfoDictionaryKey: "CFBundleDisplayName") as? String ??
            bundle.object(forInfoDictionaryKey: "CFBundleName") as? String ??
            url.deletingPathExtension().lastPathComponent
        return (name, NSWorkspace.shared.icon(forFile: url.path), url)
    }

    private func localized(_ key: String) -> String { getLocalizedString(key, language: language) }
}
