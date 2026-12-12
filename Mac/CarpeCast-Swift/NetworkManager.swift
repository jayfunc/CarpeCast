import Foundation
import AppKit

struct DiscoveredDevice: Identifiable, Hashable {
    let id = UUID()
    let ip: String
    var name: String
    var port: Int
    var type: String
    var lastSeen: Date = Date()
    var isManual: Bool = false
}

class NetworkManager: ObservableObject {
    static let shared = NetworkManager()
    
    @Published var discoveredDevices: [DiscoveredDevice] = []
    @Published var connectedDevice: DiscoveredDevice? = nil
    
    var deviceName: String {
        let saved = UserDefaults.standard.string(forKey: "deviceName")?
            .trimmingCharacters(in: .whitespacesAndNewlines) ?? ""
        return saved.isEmpty ? (Host.current().localizedName ?? "Mac") : saved
    }
    let deviceId: String = {
        let key = "deviceId"
        if let existing = UserDefaults.standard.string(forKey: key), !existing.isEmpty {
            return existing
        }
        let id = UUID().uuidString
        UserDefaults.standard.set(id, forKey: key)
        return id
    }()
    
    private var discoverySocket: UDPSocket?
    private var commandSocket: UDPSocket?
    private var broadcastSocket: UDPSocket?
    private var syncSocket: UDPSocket?
    private var controlSocket: UDPSocket?
    
    // Album art caching: only compress + send when track changes
    private var lastSentTrackKey: String = ""
    private var lastProcessedAlbumArtSource: String = ""
    private var cachedAlbumArtBase64: String = ""
    private let albumArtChunkSize = 1_000
    private var albumArtTransferId: String?
    private var albumArtRetriesRemaining = 0
    
    private var discoveryPort: UInt16 {
        let port = UInt16(UserDefaults.standard.integer(forKey: "discoveryPort"))
        return port == 0 ? 5001 : port
    }
    private var senderDiscoveryPort: UInt16 {
        let port = UInt16(UserDefaults.standard.integer(forKey: "senderDiscoveryPort"))
        return port == 0 ? 5003 : port
    }
    private var commandPort: UInt16 = 0
    
    private var broadcastTimer: Timer?
    private var syncTimer: Timer?
    private var cleanupTimer: Timer?
    
    init() {
        startDiscoveryListener()
        startCommandListener()
        startControlListener()
        startBroadcasting()
        startSyncing()
        startCleanupTimer()
        restoreTargetIfNeeded()
    }
    
    func restartNetworking() {
        discoverySocket?.close()
        commandSocket?.close()
        broadcastSocket?.close()
        syncSocket?.close()
        controlSocket?.close()
        
        broadcastTimer?.invalidate()
        syncTimer?.invalidate()
        cleanupTimer?.invalidate()
        
        startDiscoveryListener()
        startCommandListener()
        startControlListener()
        startBroadcasting()
        startSyncing()
        startCleanupTimer()
    }
    
    func connectToDevice(_ device: DiscoveredDevice) {
        UserDefaults.standard.set(device.ip, forKey: "targetConnectedDeviceIP")
        connectedDevice = device
        if syncSocket == nil {
            syncSocket = UDPSocket()
        }
        // Reset art cache so the next sync packet includes art for the new receiver
        lastSentTrackKey = ""
        lastProcessedAlbumArtSource = ""
        cachedAlbumArtBase64 = ""
        albumArtTransferId = nil
        albumArtRetriesRemaining = 0
    }
    
    func disconnect(clearTarget: Bool = true) {
        if clearTarget {
            UserDefaults.standard.removeObject(forKey: "targetConnectedDeviceIP")
            if let device = connectedDevice, let sock = syncSocket {
                let dict = buildDisconnectDictionary()
                if let data = try? JSONSerialization.data(withJSONObject: dict, options: []) {
                    sock.send(data: data, to: device.ip, port: UInt16(device.port))
                }
            }
        }
        connectedDevice = nil
        syncSocket?.close()
        syncSocket = nil
    }

    func addDeviceByIP(_ host: String, completion: @escaping (String?) -> Void) {
        let trimmed = host.trimmingCharacters(in: .whitespaces)
        var addr = in_addr()
        guard inet_pton(AF_INET, trimmed, &addr) == 1 else {
            completion("Enter a valid IP address.")
            return
        }

        DispatchQueue.global().async {
            let ack = self.queryControl(host: trimmed)
            DispatchQueue.main.async {
                guard let ack = ack else {
                    completion("Couldn't reach that PC. Check the IP and that CarpeCast is running on it.")
                    return
                }
                guard ack.role == "receiver" else {
                    completion("That device isn't a CarpeCast receiver.")
                    return
                }

                var device = DiscoveredDevice(
                    ip: trimmed,
                    name: ack.name,
                    port: ack.port,
                    type: ack.deviceType,
                    isManual: true
                )
                if let idx = self.discoveredDevices.firstIndex(where: { $0.ip == trimmed }) {
                    device.lastSeen = Date()
                    self.discoveredDevices[idx] = device
                } else {
                    self.discoveredDevices.append(device)
                }
                self.connectToDevice(device)
                completion(nil)
            }
        }
    }

    private func queryControl(
        host: String,
        timeoutMs: Int = 1500,
        attempts: Int = 3
    ) -> ControlAck? {
        let socket = UDPSocket()
        guard socket.bind(port: 0) else { return nil }
        defer { socket.close() }

        for _ in 0..<attempts {
            socket.send(string: buildControlHello(), to: host, port: 5004)
            guard let response = socket.receiveWithTimeout(timeoutMs: timeoutMs) else {
                continue
            }
            if case .ack(let ack) = parseControlMessage(response) {
                return ack
            }
        }
        return nil
    }
    
    private func startDiscoveryListener() {
        discoverySocket = UDPSocket()
        if discoverySocket?.bind(port: discoveryPort) == true {
            discoverySocket?.startReceiving { [weak self] (msg, ip) in
                guard let self = self,
                      let announce = parseReceiverAnnounce(msg).value else {
                    return
                }

                DispatchQueue.main.async {
                    var currentDevice: DiscoveredDevice
                    if let idx = self.discoveredDevices.firstIndex(where: { $0.ip == ip }) {
                        self.discoveredDevices[idx].name = announce.name
                        self.discoveredDevices[idx].port = announce.port
                        self.discoveredDevices[idx].type = announce.deviceType
                        self.discoveredDevices[idx].lastSeen = Date()
                        currentDevice = self.discoveredDevices[idx]
                    } else {
                        currentDevice = DiscoveredDevice(
                            ip: ip,
                            name: announce.name,
                            port: announce.port,
                            type: announce.deviceType
                        )
                        self.discoveredDevices.append(currentDevice)
                    }

                    // A receiver restart changes its dynamic data port. Keep the
                    // connected snapshot in sync so syncing does not keep using
                    // the stale port while announcements continue to arrive.
                    if var connected = self.connectedDevice, connected.ip == ip {
                        connected.name = announce.name
                        connected.port = announce.port
                        connected.type = announce.deviceType
                        self.connectedDevice = connected
                    }

                    // Auto-reconnect if it matches target
                    if let targetIp = UserDefaults.standard.string(forKey: "targetConnectedDeviceIP"),
                       targetIp == ip, self.connectedDevice == nil {
                        self.connectToDevice(currentDevice)
                    }
                }
            }
        } else {
            cLog("Failed to bind discovery socket")
        }
    }
    
    private func startCleanupTimer() {
        cleanupTimer = Timer.scheduledTimer(withTimeInterval: 2.0, repeats: true) { [weak self] _ in
            guard let self = self else { return }
            let now = Date()
            self.discoveredDevices.removeAll { device in
                if device.isManual { return false }
                let isLost = now.timeIntervalSince(device.lastSeen) > 10.0
                if isLost && self.connectedDevice?.ip == device.ip {
                    self.disconnect(clearTarget: false)
                }
                return isLost
            }
        }
    }

    private func restoreTargetIfNeeded() {
        guard let target = UserDefaults.standard.string(forKey: "targetConnectedDeviceIP"),
              !target.isEmpty else {
            return
        }

        DispatchQueue.global().async { [weak self] in
            for _ in 0..<15 {
                guard let self = self,
                      UserDefaults.standard.string(forKey: "targetConnectedDeviceIP") == target else {
                    return
                }

                if let ack = self.queryControl(host: target, timeoutMs: 800, attempts: 1),
                   ack.role == "receiver" {
                    DispatchQueue.main.async {
                        guard UserDefaults.standard.string(forKey: "targetConnectedDeviceIP") == target,
                              self.connectedDevice == nil else {
                            return
                        }

                        var device = DiscoveredDevice(
                            ip: target,
                            name: ack.name,
                            port: ack.port,
                            type: ack.deviceType,
                            isManual: true
                        )
                        if let index = self.discoveredDevices.firstIndex(where: { $0.ip == target }) {
                            device.lastSeen = Date()
                            self.discoveredDevices[index] = device
                        } else {
                            self.discoveredDevices.append(device)
                        }
                        self.connectToDevice(device)
                    }
                    return
                }

                Thread.sleep(forTimeInterval: 1.0)
            }
        }
    }
    
    private func startCommandListener() {
        commandSocket = UDPSocket()
        if commandSocket?.bind(port: 0) == true {
            self.commandPort = commandSocket?.localPort() ?? 0
            commandSocket?.startReceiving { [weak self] (cmd, ip) in
                guard let self = self,
                      let command = parseCommand(cmd).command else {
                    return
                }

                if command.name == ControlCommandNames.connectRequest {
                    DispatchQueue.main.async {
                        guard let device = self.discoveredDevices.first(where: { $0.ip == ip }) else {
                            cLog("CONNECT_REQUEST from undiscovered receiver \(ip)")
                            return
                        }
                        self.connectToDevice(device)
                    }
                } else if command.name == ControlCommandNames.disconnectRequest {
                    DispatchQueue.main.async {
                        self.disconnect(clearTarget: true)
                    }
                } else {
                    MediaManager.shared.sendCommand(cmd)
                }
            }
        } else {
            cLog("Failed to bind command socket")
        }
    }
    
    private func startControlListener() {
        controlSocket = UDPSocket()
        if controlSocket?.bind(port: 5004) == true {
            controlSocket?.startReceivingWithPort { [weak self] (msg, ip, port) in
                guard let self = self,
                      self.commandPort > 0,
                      case .hello = parseControlMessage(msg) else {
                    return
                }

                let ack = buildControlAck(
                    role: "sender",
                    deviceId: self.deviceId,
                    name: self.deviceName,
                    deviceType: "Desktop",
                    osVersion: "macOS",
                    port: Int(self.commandPort),
                    caps: ["playbackSpeed", "chunkedArt"]
                )
                self.controlSocket?.send(string: ack, to: ip, port: port)
            }
        } else {
            cLog("Failed to bind control socket")
        }
    }

    private func startBroadcasting() {
        broadcastSocket = UDPSocket()
        broadcastSocket?.enableBroadcast()
        
        broadcastTimer = Timer.scheduledTimer(withTimeInterval: 2.0, repeats: true) { [weak self] _ in
            guard let self = self else { return }
            let msg = buildSenderAnnounce(
                name: self.deviceName,
                commandPort: Int(self.commandPort),
                deviceType: "Desktop",
                osVersion: "macOS"
            )
            self.broadcastSocket?.send(string: msg, to: "255.255.255.255", port: self.senderDiscoveryPort)
        }
    }
    
    private func startSyncing() {
        syncTimer = Timer.scheduledTimer(withTimeInterval: 1.0, repeats: true) { [weak self] _ in
            guard let self = self, let device = self.connectedDevice, let sock = self.syncSocket else { return }
            
            let m = MediaManager.shared
            var dict = buildMediaStateDictionary(
                MediaStatePayload(
                    title: m.title,
                    artist: m.artist,
                    album: m.album,
                    isPlaying: m.isPlaying,
                    positionMs: m.position,
                    durationMs: m.duration,
                    playbackSpeed: m.playbackSpeed,
                    commandPort: Int(self.commandPort),
                    deviceName: self.deviceName,
                    deviceType: "Desktop",
                    osVersion: "macOS",
                    albumArtBase64: nil
                )
            )
            let trackKey = "\(m.title)|\(m.artist)|\(m.album)"
            let trackChanged = trackKey != self.lastSentTrackKey
            // MediaRemote can publish a new track before its artwork is available.
            // Reprocess when the artwork arrives later without treating transient
            // empty artwork on an unchanged track as a request to clear the image.
            let artworkArrived = !m.albumArtBase64.isEmpty &&
                m.albumArtBase64 != self.lastProcessedAlbumArtSource
            if trackChanged || artworkArrived {
                // Track changed - recompress art and attach it this packet
                self.lastSentTrackKey = trackKey
                self.lastProcessedAlbumArtSource = m.albumArtBase64
                self.cachedAlbumArtBase64 = ""
                self.albumArtTransferId = nil
                self.albumArtRetriesRemaining = 0
                
                NSLog("[CarpeCast] Track changed: %@, albumArtBase64 length: %d", trackKey, m.albumArtBase64.count)
                
                if !m.albumArtBase64.isEmpty,
                   let artData = Data(base64Encoded: m.albumArtBase64, options: .ignoreUnknownCharacters) {
                    
                    NSLog("[CarpeCast] Art data decoded, bytes: %d", artData.count)
                    
                    // Use CGImageSource for reliable decoding of any format (JPEG/PNG/HEIC etc.)
                    let options: [CFString: Any] = [kCGImageSourceShouldCache: false]
                    if let imageSource = CGImageSourceCreateWithData(artData as CFData, options as CFDictionary),
                       let cgImage = CGImageSourceCreateImageAtIndex(imageSource, 0, nil) {
                        
                        NSLog("[CarpeCast] CGImage created: %dx%d", cgImage.width, cgImage.height)
                        
                        let targetPixels = 500
                        let colorSpace = CGColorSpaceCreateDeviceRGB()
                        let bitmapInfo = CGBitmapInfo(rawValue: CGImageAlphaInfo.premultipliedLast.rawValue)
                        
                        if let ctx = CGContext(data: nil,
                                              width: targetPixels,
                                              height: targetPixels,
                                              bitsPerComponent: 8,
                                              bytesPerRow: 0,
                                              space: colorSpace,
                                              bitmapInfo: bitmapInfo.rawValue) {
                            ctx.interpolationQuality = .high
                            ctx.draw(cgImage, in: CGRect(x: 0, y: 0, width: targetPixels, height: targetPixels))
                            
                            if let resizedCGImage = ctx.makeImage() {
                                let bitmapRep = NSBitmapImageRep(cgImage: resizedCGImage)
                                var compression: CGFloat = 0.8
                                while compression >= 0.1 {
                                    if let jpeg = bitmapRep.representation(using: .jpeg, properties: [.compressionFactor: compression]) {
                                        let base64 = jpeg.base64EncodedString()
                                        if base64.utf8.count < 55000 {
                                            self.cachedAlbumArtBase64 = base64
                                            NSLog("[CarpeCast] Art compressed at quality %f, base64 length: %d", compression, base64.count)
                                            break
                                        }
                                    }
                                    compression -= 0.1
                                }
                            }
                        }
                    } else {
                        NSLog("[CarpeCast] Failed to create CGImageSource or CGImage from art data")
                    }
                } else {
                    NSLog("[CarpeCast] albumArtBase64 is empty or failed to decode")
                }
                
                // Small UDP packets avoid IP fragmentation, which otherwise causes the
                // receiver to discard the whole album-art payload when one fragment drops.
                if self.cachedAlbumArtBase64.isEmpty {
                    dict["albumArt"] = ""
                    NSLog("[CarpeCast] Sending empty albumArt")
                } else {
                    self.albumArtTransferId = UUID().uuidString
                    // Re-send with the same ID so a receiver that starts mid-transfer,
                    // or loses a UDP packet, can finish assembling the cached chunks.
                    self.albumArtRetriesRemaining = 3
                }
            }

            if self.albumArtRetriesRemaining > 0,
               let transferId = self.albumArtTransferId,
               !self.cachedAlbumArtBase64.isEmpty {
                let chunks = splitBase64Chunks(
                    self.cachedAlbumArtBase64,
                    chunkSize: self.albumArtChunkSize
                )
                let packets = buildChunkPackets(
                    base: dict,
                    transferId: transferId,
                    chunks: chunks
                )

                for packet in packets {
                    if let data = try? JSONSerialization.data(withJSONObject: packet, options: []) {
                        sock.send(data: data, to: device.ip, port: UInt16(device.port))
                    }
                }

                self.albumArtRetriesRemaining -= 1
                NSLog("[CarpeCast] Sending albumArt in %d chunks, total length: %d, retries remaining: %d", chunks.count, self.cachedAlbumArtBase64.count, self.albumArtRetriesRemaining)
                return
            }
            // If track has not changed, omit albumArt key entirely - Windows keeps the cached image
            
            if let data = try? JSONSerialization.data(withJSONObject: dict, options: []) {
                sock.send(data: data, to: device.ip, port: UInt16(device.port))
            }
        }
    }
}
