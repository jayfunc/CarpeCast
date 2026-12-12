package com.jayfunc.carpecast

import org.json.JSONObject

const val RECEIVER_PREFIX = "CARPECAST_RECEIVER"
const val SENDER_PREFIX = "CARPECAST_SENDER"
const val MAX_ANNOUNCE_BYTES = 1024
const val MAX_NAME_LENGTH = 256
const val MAX_DEVICE_TYPE_LENGTH = 32
const val MAX_OS_VERSION_LENGTH = 128
const val MAX_COMMAND_BYTES = 256

object Commands {
    const val CONNECT_REQUEST = "CONNECT_REQUEST"
    const val DISCONNECT_REQUEST = "DISCONNECT_REQUEST"
    const val TOGGLE_PLAY = "TOGGLE_PLAY"
    const val PLAY = "PLAY"
    const val PAUSE = "PAUSE"
    const val NEXT = "NEXT"
    const val PREV = "PREV"
    const val SEEK = "SEEK"
    const val SEEK_PREFIX = "SEEK:"
}

data class DiscoveryAnnounce(
    val prefix: String,
    val name: String,
    val port: Int,
    val deviceType: String,
    val osVersion: String,
)

data class ParseResult<T>(val value: T?, val error: String? = null) {
    val isSuccess: Boolean get() = value != null && error == null
}

fun parseReceiverAnnounce(text: String?): ParseResult<DiscoveryAnnounce> =
    parseAnnounce(text, RECEIVER_PREFIX)

fun parseSenderAnnounce(text: String?): ParseResult<DiscoveryAnnounce> =
    parseAnnounce(text, SENDER_PREFIX)

private fun parseAnnounce(text: String?, expectedPrefix: String): ParseResult<DiscoveryAnnounce> {
    if (text == null) {
        return ParseResult(null, "type")
    }
    if (text.toByteArray(Charsets.UTF_8).size > MAX_ANNOUNCE_BYTES) {
        return ParseResult(null, "too-long")
    }
    if (text.any { it == '\r' || it == '\n' || it == '\u0000' }) {
        return ParseResult(null, "control-char")
    }

    val parts = text.split(":")
    if (parts.isEmpty() || parts[0] != expectedPrefix) {
        return ParseResult(null, "prefix")
    }
    if (parts.size != 5) {
        return ParseResult(null, "field-count")
    }

    val name = parts[1]
    if (name.isEmpty()) {
        return ParseResult(null, "name-empty")
    }
    if (name.length > MAX_NAME_LENGTH) {
        return ParseResult(null, "name-too-long")
    }
    if (name.any { it < ' ' }) {
        return ParseResult(null, "control-char")
    }

    val portText = parts[2]
    if (portText.isEmpty() || portText.any { it !in '0'..'9' }) {
        return ParseResult(null, "port-syntax")
    }
    val port = portText.toIntOrNull() ?: return ParseResult(null, "port-range")
    if (port !in 1..65535) {
        return ParseResult(null, "port-range")
    }

    val deviceType = parts[3]
    if (deviceType.isEmpty()) {
        return ParseResult(null, "device-type-empty")
    }
    if (deviceType.length > MAX_DEVICE_TYPE_LENGTH) {
        return ParseResult(null, "device-type-too-long")
    }

    val osVersion = parts[4]
    if (osVersion.isEmpty()) {
        return ParseResult(null, "os-version-empty")
    }
    if (osVersion.length > MAX_OS_VERSION_LENGTH) {
        return ParseResult(null, "os-version-too-long")
    }

    return ParseResult(
        DiscoveryAnnounce(
            prefix = parts[0],
            name = name,
            port = port,
            deviceType = deviceType,
            osVersion = osVersion,
        ),
        null,
    )
}

fun buildSenderAnnounce(
    name: String?,
    commandPort: Int,
    deviceType: String,
    osVersion: String,
): String {
    require(commandPort in 1..65535) { "commandPort out of range" }
    return "$SENDER_PREFIX:${sanitizeName(name)}:$commandPort:$deviceType:$osVersion"
}

fun sanitizeName(name: String?): String {
    if (name.isNullOrBlank()) {
        return "CarpeCast"
    }
    val sanitized = name
        .map { if (it == ':' || it < ' ') '-' else it }
        .joinToString("")
        .trim()
    return sanitized.ifEmpty { "CarpeCast" }
}

data class MediaStatePayload(
    val title: String,
    val artist: String,
    val album: String,
    val isPlaying: Boolean,
    val positionMs: Long,
    val durationMs: Long,
    val commandPort: Int,
    val deviceName: String,
    val deviceType: String,
    val osVersion: String,
    val albumArtBase64: String? = null,
    val playbackSpeed: Double = 1.0,
)

private fun buildBaseMediaStateJson(payload: MediaStatePayload): JSONObject {
    return JSONObject().apply {
        put("title", payload.title)
        put("artist", payload.artist)
        put("album", payload.album)
        put("isPlaying", payload.isPlaying)
        // PlaybackState.POSITION_UNKNOWN is -1; receivers require non-negative.
        put("position", payload.positionMs.coerceAtLeast(0L))
        put("duration", payload.durationMs.coerceAtLeast(0L))
        put(
            "playbackSpeed",
            if (payload.playbackSpeed.isFinite()) {
                payload.playbackSpeed.coerceAtLeast(0.0)
            } else {
                0.0
            },
        )
        put("commandPort", payload.commandPort)
        put("deviceName", payload.deviceName)
        put("deviceType", payload.deviceType)
        put("osVersion", payload.osVersion)
    }
}

fun buildMediaStateJson(payload: MediaStatePayload): String {
    val json = buildBaseMediaStateJson(payload)
    payload.albumArtBase64?.let { json.put("albumArt", it) }
    return json.toString()
}

fun buildMediaStateChunkJson(
    payload: MediaStatePayload,
    transferId: String,
    index: Int,
    count: Int,
    chunk: String,
): String {
    return buildBaseMediaStateJson(payload).apply {
        put("albumArtTransferId", transferId)
        put("albumArtChunkIndex", index)
        put("albumArtChunkCount", count)
        put("albumArtChunk", chunk)
    }.toString()
}

fun splitAlbumArtChunks(albumArtBase64: String, chunkSize: Int = 1000): List<String> {
    require(chunkSize > 0) { "chunkSize must be positive" }
    return albumArtBase64.chunked(chunkSize)
}

fun buildDisconnectJson(): String = JSONObject().put("command", "DISCONNECT").toString()

data class ControlCommand(val name: String, val positionMs: Long? = null)

sealed class CommandParseResult {
    data class Parsed(val command: ControlCommand) : CommandParseResult()
    object Ignored : CommandParseResult()
    data class Failure(val error: String) : CommandParseResult()
}

fun parseCommand(text: String?): CommandParseResult {
    if (text == null) {
        return CommandParseResult.Failure("type")
    }
    if (text.isEmpty()) {
        return CommandParseResult.Failure("empty")
    }
    if (text.toByteArray(Charsets.UTF_8).size > MAX_COMMAND_BYTES) {
        return CommandParseResult.Failure("too-long")
    }
    if (text.any { it == '\r' || it == '\n' || it == '\t' } || text != text.trim()) {
        return CommandParseResult.Failure("whitespace")
    }

    return when (text) {
        Commands.CONNECT_REQUEST -> parsed(Commands.CONNECT_REQUEST)
        Commands.DISCONNECT_REQUEST -> parsed(Commands.DISCONNECT_REQUEST)
        Commands.TOGGLE_PLAY -> parsed(Commands.TOGGLE_PLAY)
        Commands.PLAY -> parsed(Commands.PLAY)
        Commands.PAUSE -> parsed(Commands.PAUSE)
        Commands.NEXT -> parsed(Commands.NEXT)
        Commands.PREV -> parsed(Commands.PREV)
        else -> parseSeek(text)
    }
}

private fun parsed(name: String): CommandParseResult =
    CommandParseResult.Parsed(ControlCommand(name))

private fun parseSeek(text: String): CommandParseResult {
    if (!text.startsWith(Commands.SEEK_PREFIX)) {
        return CommandParseResult.Ignored
    }

    val positionText = text.removePrefix(Commands.SEEK_PREFIX)
    if (positionText.isEmpty() || positionText.any { it !in '0'..'9' }) {
        return CommandParseResult.Failure("seek")
    }

    val position = positionText.toLongOrNull()
        ?: return CommandParseResult.Failure("seek")
    if (position < 0) {
        return CommandParseResult.Failure("seek")
    }

    return CommandParseResult.Parsed(ControlCommand(Commands.SEEK, position))
}
