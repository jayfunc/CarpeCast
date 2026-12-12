import SwiftUI
import AppKit

struct PlayerView: View {
    private var mediaManager: MediaManager { MediaManager.shared }
    @AppStorage("language") private var language: String = "System"
    @State private var isDragging = false
    @State private var dragPosition: Double = 0.0

    var body: some View {
        GeometryReader { geo in
            HStack(alignment: .center, spacing: 32) {
                cover(side: coverSide(available: geo.size))
                details
                    .frame(maxWidth: .infinity, alignment: .leading)
            }
            .frame(maxWidth: 920)
            .frame(maxWidth: .infinity, maxHeight: .infinity)
            .padding(36)
        }
        .background(artworkBackground)
        .navigationTitle(localized("Now Playing"))
        .navigationSubtitle(mediaManager.artist)
    }

    private var artworkBackground: some View {
        GeometryReader { geo in
            ZStack {
                if let image = artworkImage {
                    Image(nsImage: image)
                        .resizable()
                        .scaledToFill()
                        .frame(width: geo.size.width, height: geo.size.height)
                        .clipped()
                        .blur(radius: 60)
                        .opacity(0.65)
                        .id(artworkKey)
                        .transition(.opacity)
                } else {
                    Color(nsColor: .windowBackgroundColor)
                }

                Rectangle()
                    .fill(.ultraThinMaterial)
            }
            .animation(.smooth(duration: 0.5), value: artworkKey)
        }
        .ignoresSafeArea()
    }

    private func cover(side: CGFloat) -> some View {
        ZStack {
            if let image = artworkImage {
                Image(nsImage: image)
                    .resizable()
                    .interpolation(.high)
                    .aspectRatio(contentMode: .fit)
            } else {
                RoundedRectangle(cornerRadius: 18, style: .continuous)
                    .fill(.quaternary)
                Image(systemName: "music.note")
                    .font(.system(size: side * 0.28))
                    .foregroundStyle(.tertiary)
            }
        }
        .frame(width: side, height: side)
        .background(Color.black.opacity(0.15))
        .clipShape(RoundedRectangle(cornerRadius: 18, style: .continuous))
        .overlay(
            RoundedRectangle(cornerRadius: 18, style: .continuous)
                .strokeBorder(.white.opacity(0.12), lineWidth: 1)
        )
        .shadow(color: .black.opacity(0.4), radius: 28, x: 0, y: 14)
        .animation(.smooth(duration: 0.4), value: artworkKey)
    }

    private var details: some View {
        VStack(alignment: .leading, spacing: 0) {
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
                .padding(.bottom, 16)
            }

            Text(displayTitle)
                .font(.largeTitle.weight(.bold))
                .lineLimit(2)
                .minimumScaleFactor(0.7)
                .contentTransition(.interpolate)

            Text(displayArtist)
                .font(.title3)
                .foregroundStyle(.secondary)
                .lineLimit(1)
                .padding(.top, 4)
                .contentTransition(.interpolate)

            Text(displayAlbum)
                .font(.subheadline)
                .foregroundStyle(.tertiary)
                .lineLimit(1)
                .padding(.top, 2)
                .contentTransition(.interpolate)

            progress
                .padding(.top, 24)

            controls
                .padding(.top, 26)
        }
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
    }

    private func coverSide(available: CGSize) -> CGFloat {
        let maxPoint = min(320, max(180, min(available.width * 0.38, available.height * 0.52)))
        guard let rep = artworkImage?.representations.first else {
            return maxPoint
        }
        let pixels = max(rep.pixelsWide, rep.pixelsHigh)
        guard pixels > 0 else {
            return maxPoint
        }
        return min(maxPoint, max(140, CGFloat(pixels) / 2))
    }

    private var artworkKey: Int {
        mediaManager.albumArtBase64.hashValue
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
        ArtworkImageCache.shared.image(for: mediaManager.albumArtBase64)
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

private final class ArtworkImageCache {
    static let shared = ArtworkImageCache()

    private var source = ""
    private var cached: NSImage?

    func image(for source: String) -> NSImage? {
        if source == self.source {
            return cached
        }
        self.source = source

        guard let base64 = source.components(separatedBy: ",").last,
              !base64.isEmpty,
              let data = Data(base64Encoded: base64, options: .ignoreUnknownCharacters) else {
            cached = nil
            return nil
        }

        cached = NSImage(data: data)
        return cached
    }
}
