import Foundation

let receiverPrefix = "CARPECAST_RECEIVER"
let senderPrefix = "CARPECAST_SENDER"
let maxAnnounceBytes = 1024
let maxNameLength = 256
let maxDeviceTypeLength = 32
let maxOsVersionLength = 128
let maxCommandBytes = 256

enum ControlCommandNames {
    static let connectRequest = "CONNECT_REQUEST"
    static let disconnectRequest = "DISCONNECT_REQUEST"
    static let togglePlay = "TOGGLE_PLAY"
    static let play = "PLAY"
    static let pause = "PAUSE"
    static let next = "NEXT"
    static let previous = "PREV"
    static let seek = "SEEK"
    static let seekPrefix = "SEEK:"
}

struct DiscoveryAnnounce: Equatable {
    let prefix: String
    let name: String
    let port: Int
    let deviceType: String
    let osVersion: String
}

struct ProtocolParseResult<Value> {
    let value: Value?
    let error: String?

    var isSuccess: Bool {
        value != nil && error == nil
    }
}

private func success<T>(_ value: T) -> ProtocolParseResult<T> {
    ProtocolParseResult<T>(value: value, error: nil)
}

private func failure<T>(_ error: String) -> ProtocolParseResult<T> {
    ProtocolParseResult<T>(value: nil, error: error)
}

func parseReceiverAnnounce(_ text: String?) -> ProtocolParseResult<DiscoveryAnnounce> {
    parseAnnounce(text, expectedPrefix: receiverPrefix)
}

func parseSenderAnnounce(_ text: String?) -> ProtocolParseResult<DiscoveryAnnounce> {
    parseAnnounce(text, expectedPrefix: senderPrefix)
}

private func parseAnnounce(
    _ text: String?,
    expectedPrefix: String
) -> ProtocolParseResult<DiscoveryAnnounce> {
    guard let text = text else {
        return failure("type")
    }
    guard text.utf8.count <= maxAnnounceBytes else {
        return failure("too-long")
    }
    if text.contains("\r") || text.contains("\n") || text.contains("\0") {
        return failure("control-char")
    }

    let parts = text.components(separatedBy: ":")
    guard !parts.isEmpty, parts[0] == expectedPrefix else {
        return failure("prefix")
    }
    guard parts.count == 5 else {
        return failure("field-count")
    }

    let name = parts[1]
    guard !name.isEmpty else {
        return failure("name-empty")
    }
    guard name.count <= maxNameLength else {
        return failure("name-too-long")
    }
    guard !name.unicodeScalars.contains(where: { $0.value < 32 }) else {
        return failure("control-char")
    }

    let portText = parts[2]
    guard !portText.isEmpty,
          portText.allSatisfy({ "0123456789".contains($0) }) else {
        return failure("port-syntax")
    }
    guard let port = Int(portText), (1...65535).contains(port) else {
        return failure("port-range")
    }

    let deviceType = parts[3]
    guard !deviceType.isEmpty else {
        return failure("device-type-empty")
    }
    guard deviceType.count <= maxDeviceTypeLength else {
        return failure("device-type-too-long")
    }

    let osVersion = parts[4]
    guard !osVersion.isEmpty else {
        return failure("os-version-empty")
    }
    guard osVersion.count <= maxOsVersionLength else {
        return failure("os-version-too-long")
    }

    return success(
        DiscoveryAnnounce(
            prefix: parts[0],
            name: name,
            port: port,
            deviceType: deviceType,
            osVersion: osVersion
        )
    )
}

func buildSenderAnnounce(
    name: String?,
    commandPort: Int,
    deviceType: String,
    osVersion: String
) -> String {
    "\(senderPrefix):\(sanitizeName(name)):\(commandPort):\(deviceType):\(osVersion)"
}

func sanitizeName(_ name: String?) -> String {
    guard let name = name?.trimmingCharacters(in: .whitespacesAndNewlines),
          !name.isEmpty else {
        return "CarpeCast"
    }

    var sanitized = ""
    for character in name {
        if character == ":" || character.unicodeScalars.contains(where: { $0.value < 32 }) {
            sanitized.append("-")
        } else {
            sanitized.append(character)
        }
    }

    let trimmed = sanitized.trimmingCharacters(in: .whitespacesAndNewlines)
    return trimmed.isEmpty ? "CarpeCast" : trimmed
}

struct MediaStatePayload {
    let title: String
    let artist: String
    let album: String
    let isPlaying: Bool
    let positionMs: Double
    let durationMs: Double
    let playbackSpeed: Double
    let commandPort: Int
    let deviceName: String
    let deviceType: String
    let osVersion: String
    let albumArtBase64: String?
}

func buildMediaStateDictionary(_ payload: MediaStatePayload) -> [String: Any] {
    let position = payload.positionMs.isFinite ? max(0.0, payload.positionMs) : 0.0
    let duration = payload.durationMs.isFinite ? max(0.0, payload.durationMs) : 0.0
    let playbackSpeed = payload.playbackSpeed.isFinite
        ? max(0.0, payload.playbackSpeed)
        : 0.0

    var dictionary: [String: Any] = [
        "title": payload.title,
        "artist": payload.artist,
        "album": payload.album,
        "isPlaying": payload.isPlaying,
        "position": position,
        "duration": duration,
        "playbackSpeed": playbackSpeed,
        "commandPort": payload.commandPort,
        "deviceName": payload.deviceName,
        "deviceType": payload.deviceType,
        "osVersion": payload.osVersion
    ]
    if let albumArtBase64 = payload.albumArtBase64 {
        dictionary["albumArt"] = albumArtBase64
    }
    return dictionary
}

func buildDisconnectDictionary() -> [String: Any] {
    ["command": "DISCONNECT"]
}

func splitBase64Chunks(_ value: String, chunkSize: Int) -> [String] {
    guard chunkSize > 0, !value.isEmpty else {
        return []
    }

    let bytes = Array(value.utf8)
    var chunks: [String] = []
    var index = 0
    while index < bytes.count {
        let end = min(index + chunkSize, bytes.count)
        chunks.append(String(decoding: bytes[index..<end], as: UTF8.self))
        index = end
    }
    return chunks
}

func buildChunkPackets(
    base: [String: Any],
    transferId: String,
    chunks: [String]
) -> [[String: Any]] {
    guard !chunks.isEmpty else {
        return []
    }

    return chunks.enumerated().map { pair -> [String: Any] in
        var packet = base
        packet["albumArtTransferId"] = transferId
        packet["albumArtChunkIndex"] = pair.offset
        packet["albumArtChunkCount"] = chunks.count
        packet["albumArtChunk"] = pair.element
        return packet
    }
}

struct ControlCommand {
    let name: String
    let positionMs: Int64?
}

struct CommandParseResult {
    let command: ControlCommand?
    let ignored: Bool
    let error: String?
}

private func parsedCommand(_ name: String, positionMs: Int64? = nil) -> CommandParseResult {
    CommandParseResult(
        command: ControlCommand(name: name, positionMs: positionMs),
        ignored: false,
        error: nil
    )
}

private func ignoredCommand() -> CommandParseResult {
    CommandParseResult(command: nil, ignored: true, error: nil)
}

private func failedCommand(_ error: String) -> CommandParseResult {
    CommandParseResult(command: nil, ignored: false, error: error)
}

func parseCommand(_ text: String?) -> CommandParseResult {
    guard let text = text else {
        return failedCommand("type")
    }
    if text.isEmpty {
        return failedCommand("empty")
    }
    if text.utf8.count > maxCommandBytes {
        return failedCommand("too-long")
    }
    if text.contains("\r")
        || text.contains("\n")
        || text.contains("\t")
        || text.trimmingCharacters(in: .whitespacesAndNewlines) != text {
        return failedCommand("whitespace")
    }

    if text == ControlCommandNames.connectRequest {
        return parsedCommand(ControlCommandNames.connectRequest)
    }
    if text == ControlCommandNames.disconnectRequest {
        return parsedCommand(ControlCommandNames.disconnectRequest)
    }
    if text == ControlCommandNames.togglePlay {
        return parsedCommand(ControlCommandNames.togglePlay)
    }
    if text == ControlCommandNames.play {
        return parsedCommand(ControlCommandNames.play)
    }
    if text == ControlCommandNames.pause {
        return parsedCommand(ControlCommandNames.pause)
    }
    if text == ControlCommandNames.next {
        return parsedCommand(ControlCommandNames.next)
    }
    if text == ControlCommandNames.previous {
        return parsedCommand(ControlCommandNames.previous)
    }

    return parseSeek(text)
}

private func parseSeek(_ text: String) -> CommandParseResult {
    guard text.hasPrefix(ControlCommandNames.seekPrefix) else {
        return ignoredCommand()
    }

    let positionText = String(text.dropFirst(ControlCommandNames.seekPrefix.count))
    guard !positionText.isEmpty,
          positionText.allSatisfy({ "0123456789".contains($0) }) else {
        return failedCommand("seek")
    }
    guard let position = Int64(positionText), position >= 0 else {
        return failedCommand("seek")
    }

    return parsedCommand(ControlCommandNames.seek, positionMs: position)
}
