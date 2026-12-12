import Foundation

#if canImport(Darwin)
import Darwin
#elseif canImport(Glibc)
import Glibc
#elseif canImport(ucrt)
import ucrt
#endif

let png1x1 =
    "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQ" +
    "DwAEhQGAhKmMIQAAAABJRU5ErkJggg=="

var failures: [String] = []

func check(_ condition: Bool, _ message: @autoclosure () -> String) {
    if !condition {
        failures.append(message())
    }
}

func intValue(_ value: Any?) -> Int? {
    (value as? NSNumber)?.intValue
}

func int64Value(_ value: Any?) -> Int64? {
    (value as? NSNumber)?.int64Value
}

func loadVectors(named name: String, from directory: URL) throws -> [[String: Any]] {
    let data = try Data(contentsOf: directory.appendingPathComponent(name))
    guard let root = try JSONSerialization.jsonObject(with: data) as? [String: Any],
          let rawVectors = root["vectors"] as? [Any] else {
        throw NSError(
            domain: "CarpeCast.ProtocolTests",
            code: 1,
            userInfo: [NSLocalizedDescriptionKey: "Invalid vector file \(name)"]
        )
    }
    return rawVectors.compactMap { $0 as? [String: Any] }
}

func runDiscoveryTests(directory: URL) throws {
    let vectors = try loadVectors(named: "discovery.json", from: directory)

    for vector in vectors {
        guard let kind = vector["kind"] as? String,
              let id = vector["id"] as? String,
              let payload = vector["payload"] as? String,
              let expect = vector["expect"] as? [String: Any],
              let expectedValid = expect["valid"] as? Bool else {
            failures.append("discovery: malformed vector.")
            continue
        }

        guard kind == "discovery.receiver" || kind == "discovery.sender" else {
            continue
        }

        let result: ProtocolParseResult<DiscoveryAnnounce>
        if kind == "discovery.receiver" {
            result = parseReceiverAnnounce(payload)
        } else {
            result = parseSenderAnnounce(payload)
        }

        if expectedValid {
            guard let announce = result.value else {
                failures.append("\(id): expected valid, got '\(result.error ?? "nil")'.")
                continue
            }

            if let parsed = expect["parsed"] as? [String: Any] {
                check(parsed["prefix"] as? String == announce.prefix, "\(id): prefix mismatch.")
                check(parsed["name"] as? String == announce.name, "\(id): name mismatch.")
                check(intValue(parsed["port"]) == announce.port, "\(id): port mismatch.")
                check(
                    parsed["deviceType"] as? String == announce.deviceType,
                    "\(id): deviceType mismatch."
                )
                check(
                    parsed["osVersion"] as? String == announce.osVersion,
                    "\(id): osVersion mismatch."
                )
            }

            if kind == "discovery.sender" {
                let built = buildSenderAnnounce(
                    name: announce.name,
                    commandPort: announce.port,
                    deviceType: announce.deviceType,
                    osVersion: announce.osVersion
                )
                check(built == payload, "\(id): builder emitted '\(built)', expected '\(payload)'.")
            }
        } else if result.isSuccess {
            failures.append("\(id): expected invalid, but the parser accepted it.")
        } else if let expectedError = expect["error"] as? String,
                  (result.error ?? "") != expectedError {
            failures.append(
                "\(id): expected error '\(expectedError)', got '\(result.error ?? "nil")'."
            )
        }
    }
}

func runCommandTests(directory: URL) throws {
    let vectors = try loadVectors(named: "commands.json", from: directory)

    for vector in vectors {
        guard let kind = vector["kind"] as? String,
              let id = vector["id"] as? String,
              let payload = vector["payload"] as? String,
              let expect = vector["expect"] as? [String: Any],
              let expectedValid = expect["valid"] as? Bool else {
            failures.append("command: malformed vector.")
            continue
        }

        guard kind == "command" else {
            continue
        }

        let result = parseCommand(payload)

        if !expectedValid {
            if let expectedError = expect["error"] as? String {
                check(
                    result.error == expectedError,
                    "\(id): expected error '\(expectedError)', got '\(result.error ?? "nil")'."
                )
            } else {
                failures.append("\(id): expected invalid, but no error was specified.")
            }
            continue
        }

        if expect["ignored"] as? Bool == true {
            check(result.ignored, "\(id): expected the command to be ignored.")
            continue
        }

        guard let command = result.command else {
            failures.append("\(id): expected a parsed command.")
            continue
        }

        if let parsed = expect["parsed"] as? [String: Any] {
            check(parsed["name"] as? String == command.name, "\(id): command name mismatch.")
            if let expectedPosition = int64Value(parsed["positionMs"]) {
                check(
                    command.positionMs == expectedPosition,
                    "\(id): positionMs expected \(expectedPosition), got \(command.positionMs ?? -1)."
                )
            }
        }
    }
}

func makePayload(
    positionMs: Double = 61234,
    durationMs: Double = 226000,
    albumArtBase64: String? = nil,
    playbackSpeed: Double = 1.0
) -> MediaStatePayload {
    MediaStatePayload(
        title: "夜曲",
        artist: "周杰伦",
        album: "十一月的萧邦",
        isPlaying: true,
        positionMs: positionMs,
        durationMs: durationMs,
        playbackSpeed: playbackSpeed,
        commandPort: 50124,
        deviceName: "Jay's MacBook Air",
        deviceType: "Desktop",
        osVersion: "macOS",
        albumArtBase64: albumArtBase64
    )
}

func runControlTests(directory: URL) throws {
    let vectors = try loadVectors(named: "control.json", from: directory)

    for vector in vectors {
        guard let id = vector["id"] as? String,
              let payload = vector["payload"] as? [String: Any],
              let expect = vector["expect"] as? [String: Any],
              let expectedValid = expect["valid"] as? Bool else {
            failures.append("control: malformed vector.")
            continue
        }

        guard let data = try? JSONSerialization.data(withJSONObject: payload, options: []),
              let text = String(data: data, encoding: .utf8) else {
            failures.append("\(id): could not serialize vector.")
            continue
        }

        let result = parseControlMessage(text)

        if !expectedValid {
            guard case .failure(let error) = result else {
                failures.append("\(id): expected invalid, but the parser accepted it.")
                continue
            }
            if let expectedError = expect["error"] as? String, error != expectedError {
                failures.append(
                    "\(id): expected error '\(expectedError)', got '\(error)'."
                )
            }
            continue
        }

        switch result {
        case .hello:
            if (expect["type"] as? String) != "HELLO" {
                failures.append("\(id): unexpected HELLO.")
            }
        case .ack(let ack):
            check(ack.role == (expect["role"] as? String ?? ack.role), "\(id): role mismatch.")
            check(
                ack.deviceId == (expect["deviceId"] as? String ?? ack.deviceId),
                "\(id): deviceId mismatch."
            )
            check(
                ack.port == (intValue(expect["port"]) ?? ack.port),
                "\(id): port mismatch."
            )
        case .failure(let error):
            failures.append("\(id): expected valid, got '\(error)'.")
        }
    }

    let hello = parseControlMessage(buildControlHello())
    guard case .hello = hello else {
        failures.append("control builder: HELLO did not round-trip.")
        return
    }

    let ackJson = buildControlAck(
        role: "sender",
        deviceId: "6c1f4f2e-6a0e-4b8e-9d9a-2f7a2f0c9b31",
        name: "Pixel 9",
        deviceType: "Phone",
        osVersion: "Android 15",
        port: 50124,
        caps: ["playbackSpeed", "chunkedArt"]
    )
    guard case .ack(let ack) = parseControlMessage(ackJson) else {
        failures.append("control builder: ACK did not round-trip.")
        return
    }
    check(ack.role == "sender", "control builder: role mismatch.")
    check(ack.port == 50124, "control builder: port mismatch.")
}

func runBuilderTests() {
    let base = buildMediaStateDictionary(makePayload())
    check(base["title"] as? String == "夜曲", "builder: title mismatch.")
    check(base["artist"] as? String == "周杰伦", "builder: artist mismatch.")
    check(base["album"] as? String == "十一月的萧邦", "builder: album mismatch.")
    check(base["isPlaying"] as? Bool == true, "builder: isPlaying mismatch.")
    check(intValue(base["position"]) == 61234, "builder: position mismatch.")
    check(intValue(base["duration"]) == 226000, "builder: duration mismatch.")
    check(
        (base["playbackSpeed"] as? NSNumber)?.doubleValue == 1.0,
        "builder: playbackSpeed mismatch."
    )
    check(intValue(base["commandPort"]) == 50124, "builder: commandPort mismatch.")
    check(base["deviceType"] as? String == "Desktop", "builder: deviceType mismatch.")
    check(base["osVersion"] as? String == "macOS", "builder: osVersion mismatch.")
    check(base["albumArt"] == nil, "builder: albumArt should be absent.")
    check(base["albumArtTransferId"] == nil, "builder: chunk fields should be absent.")

    let emptyArt = buildMediaStateDictionary(makePayload(albumArtBase64: ""))
    check(emptyArt["albumArt"] as? String == "", "builder: empty albumArt should be present.")

    let withArt = buildMediaStateDictionary(makePayload(albumArtBase64: png1x1))
    check(withArt["albumArt"] as? String == png1x1, "builder: albumArt mismatch.")

    let clamped = buildMediaStateDictionary(
        makePayload(positionMs: -5, durationMs: -1, playbackSpeed: -1)
    )
    check(intValue(clamped["position"]) == 0, "builder: negative position should clamp to 0.")
    check(intValue(clamped["duration"]) == 0, "builder: negative duration should clamp to 0.")
    check(
        (clamped["playbackSpeed"] as? NSNumber)?.doubleValue == 0.0,
        "builder: negative playbackSpeed should clamp to 0."
    )

    let faster = buildMediaStateDictionary(makePayload(playbackSpeed: 1.5))
    check(
        (faster["playbackSpeed"] as? NSNumber)?.doubleValue == 1.5,
        "builder: playbackSpeed mismatch."
    )
}

func runChunkTests() {
    let chunks = splitBase64Chunks(png1x1, chunkSize: 32)
    check(chunks.count == 3, "chunks: expected 3 chunks.")
    check(chunks.joined() == png1x1, "chunks: rejoined value mismatch.")

    let base = buildMediaStateDictionary(makePayload())
    let packets = buildChunkPackets(
        base: base,
        transferId: "test-transfer",
        chunks: chunks
    )
    check(packets.count == 3, "chunks: expected 3 packets.")
    check(intValue(packets[0]["albumArtChunkIndex"]) == 0, "chunks: index 0 mismatch.")
    check(intValue(packets[1]["albumArtChunkIndex"]) == 1, "chunks: index 1 mismatch.")
    check(intValue(packets[2]["albumArtChunkCount"]) == 3, "chunks: count mismatch.")
    check(
        packets[0]["albumArtChunk"] as? String == chunks[0],
        "chunks: chunk text mismatch."
    )
    check(
        packets[0]["albumArtTransferId"] as? String == "test-transfer",
        "chunks: transferId mismatch."
    )
    check(packets[0]["albumArt"] == nil, "chunks: albumArt should be absent.")
}

func runMiscTests() {
    let disconnect = buildDisconnectDictionary()
    check(disconnect["command"] as? String == "DISCONNECT", "disconnect: command mismatch.")
    check(disconnect.count == 1, "disconnect: unexpected fields.")

    let wire = buildSenderAnnounce(
        name: "Jay:Mac",
        commandPort: 50125,
        deviceType: "Desktop",
        osVersion: "macOS"
    )
    let parsed = parseSenderAnnounce(wire)
    check(parsed.value?.name == "Jay-Mac", "sanitize: colon in name was not replaced.")
}

let arguments = CommandLine.arguments
let vectorDirectory: URL
if arguments.count > 1 {
    vectorDirectory = URL(fileURLWithPath: arguments[1], isDirectory: true)
} else {
    vectorDirectory = URL(fileURLWithPath: "../shared/protocol/vectors", isDirectory: true)
}

do {
    try runDiscoveryTests(directory: vectorDirectory)
    try runCommandTests(directory: vectorDirectory)
    try runControlTests(directory: vectorDirectory)
} catch {
    print("Protocol tests: failed to read vectors: \(error)")
    exit(1)
}

runBuilderTests()
runChunkTests()
runMiscTests()

if failures.isEmpty {
    print("Protocol tests: OK")
    exit(0)
}

print("Protocol tests failed:")
for failure in failures {
    print("  \(failure)")
}
exit(1)
