package com.jayfunc.carpecast

import org.json.JSONObject
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertTrue
import org.junit.Assert.fail
import org.junit.Test

class ProtocolTest {
    private val png1x1 =
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQ" +
            "DwAEhQGAhKmMIQAAAABJRU5ErkJggg=="

    @Test
    fun receiverDiscoveryVectors() {
        val failures = mutableListOf<String>()

        for (vector in loadVectors("discovery.json")) {
            if (vector.getString("kind") != "discovery.receiver") {
                continue
            }

            val id = vector.getString("id")
            val expect = vector.getJSONObject("expect")
            val expectedValid = expect.getBoolean("valid")
            val payload = vector.getString("payload")
            val result = parseReceiverAnnounce(payload)

            if (expectedValid) {
                val announce = result.value
                if (announce == null) {
                    failures += "$id: expected valid, got '${result.error}'."
                    continue
                }

                val parsed = expect.optJSONObject("parsed")
                if (parsed != null) {
                    compare(failures, id, "prefix", parsed.optString("prefix"), announce.prefix)
                    compare(failures, id, "name", parsed.optString("name"), announce.name)
                    compare(failures, id, "port", parsed.getInt("port"), announce.port)
                    compare(failures, id, "deviceType", parsed.optString("deviceType"), announce.deviceType)
                    compare(failures, id, "osVersion", parsed.optString("osVersion"), announce.osVersion)
                }
            } else if (result.isSuccess) {
                failures += "$id: expected invalid, but the parser accepted it."
            } else {
                compareError(failures, id, expect, result.error)
            }
        }

        assertNoFailures(failures)
    }

    @Test
    fun senderDiscoveryVectors() {
        val failures = mutableListOf<String>()

        for (vector in loadVectors("discovery.json")) {
            if (vector.getString("kind") != "discovery.sender") {
                continue
            }

            val id = vector.getString("id")
            val expect = vector.getJSONObject("expect")
            val expectedValid = expect.getBoolean("valid")
            val payload = vector.getString("payload")
            val result = parseSenderAnnounce(payload)

            if (expectedValid) {
                val announce = result.value
                if (announce == null) {
                    failures += "$id: expected valid, got '${result.error}'."
                    continue
                }

                if (vector.getString("source") == "android") {
                    val built = buildSenderAnnounce(
                        announce.name,
                        announce.port,
                        announce.deviceType,
                        announce.osVersion,
                    )
                    if (built != payload) {
                        failures += "$id: builder emitted '$built', expected '$payload'."
                    }
                }
            } else if (result.isSuccess) {
                failures += "$id: expected invalid, but the parser accepted it."
            } else {
                compareError(failures, id, expect, result.error)
            }
        }

        assertNoFailures(failures)
    }

    @Test
    fun commandVectors() {
        val failures = mutableListOf<String>()

        for (vector in loadVectors("commands.json")) {
            if (vector.getString("kind") != "command") {
                continue
            }

            val id = vector.getString("id")
            val expect = vector.getJSONObject("expect")
            val expectedValid = expect.getBoolean("valid")
            val result = parseCommand(vector.getString("payload"))

            if (!expectedValid) {
                val failure = result as? CommandParseResult.Failure
                if (failure == null) {
                    failures += "$id: expected invalid, but the parser accepted it."
                } else {
                    compareError(failures, id, expect, failure.error)
                }
                continue
            }

            if (expect.optBoolean("ignored", false)) {
                if (result != CommandParseResult.Ignored) {
                    failures += "$id: expected the command to be ignored."
                }
                continue
            }

            val parsed = result as? CommandParseResult.Parsed
            if (parsed == null) {
                failures += "$id: expected a parsed command."
                continue
            }

            val expectedCommand = expect.optJSONObject("parsed")
            if (expectedCommand != null) {
                val expectedName = expectedCommand.optString("name")
                if (expectedName.isNotEmpty() && expectedName != parsed.command.name) {
                    failures += "$id: name expected '$expectedName', got '${parsed.command.name}'."
                }
                if (expectedCommand.has("positionMs")) {
                    val expectedPosition = expectedCommand.getLong("positionMs")
                    if (parsed.command.positionMs != expectedPosition) {
                        failures +=
                            "$id: positionMs expected $expectedPosition, got ${parsed.command.positionMs}."
                    }
                }
            }
        }

        assertNoFailures(failures)
    }

    @Test
    fun mediaStateBuilderContract() {
        val base = MediaStatePayload(
            title = "夜曲",
            artist = "周杰伦",
            album = "十一月的萧邦",
            isPlaying = true,
            positionMs = 61234,
            durationMs = 226000,
            commandPort = 50124,
            deviceName = "Pixel 9",
            deviceType = "Phone",
            osVersion = "Android 15",
            albumArtBase64 = null,
            playbackSpeed = 1.5,
        )

        val withoutArt = JSONObject(buildMediaStateJson(base))
        assertEquals("夜曲", withoutArt.getString("title"))
        assertEquals("周杰伦", withoutArt.getString("artist"))
        assertEquals("十一月的萧邦", withoutArt.getString("album"))
        assertTrue(withoutArt.getBoolean("isPlaying"))
        assertEquals(61234L, withoutArt.getLong("position"))
        assertEquals(226000L, withoutArt.getLong("duration"))
        assertEquals(50124, withoutArt.getInt("commandPort"))
        assertEquals("Pixel 9", withoutArt.getString("deviceName"))
        assertEquals("Phone", withoutArt.getString("deviceType"))
        assertEquals("Android 15", withoutArt.getString("osVersion"))
        assertEquals(1.5, withoutArt.getDouble("playbackSpeed"), 0.0001)
        assertFalse(withoutArt.has("albumArt"))
        assertFalse(withoutArt.has("albumArtTransferId"))

        val emptyArt = JSONObject(buildMediaStateJson(base.copy(albumArtBase64 = "")))
        assertTrue(emptyArt.has("albumArt"))
        assertEquals("", emptyArt.getString("albumArt"))

        val withArt = JSONObject(buildMediaStateJson(base.copy(albumArtBase64 = png1x1)))
        assertEquals(png1x1, withArt.getString("albumArt"))
        assertFalse(withArt.has("albumArtTransferId"))

        val clamped = JSONObject(
            buildMediaStateJson(
                base.copy(positionMs = -5, durationMs = -1, playbackSpeed = -1.0)
            )
        )
        assertEquals(0L, clamped.getLong("position"))
        assertEquals(0L, clamped.getLong("duration"))
        assertEquals(0.0, clamped.getDouble("playbackSpeed"), 0.0001)
    }

    @Test
    fun albumArtChunksCarryBaseAndChunkFields() {
        val chunks = splitAlbumArtChunks(png1x1, chunkSize = 32)
        assertEquals(3, chunks.size)
        assertEquals(png1x1, chunks.joinToString(""))

        val payload = MediaStatePayload(
            title = "夜曲",
            artist = "周杰伦",
            album = "十一月的萧邦",
            isPlaying = true,
            positionMs = 61234,
            durationMs = 226000,
            commandPort = 50124,
            deviceName = "Pixel 9",
            deviceType = "Phone",
            osVersion = "Android 15",
            playbackSpeed = 1.25,
        )
        val chunkJson = JSONObject(
            buildMediaStateChunkJson(
                payload = payload,
                transferId = "test-transfer",
                index = 1,
                count = chunks.size,
                chunk = chunks[1],
            )
        )

        assertEquals("夜曲", chunkJson.getString("title"))
        assertEquals(1.25, chunkJson.getDouble("playbackSpeed"), 0.0001)
        assertFalse(chunkJson.has("albumArt"))
        assertEquals("test-transfer", chunkJson.getString("albumArtTransferId"))
        assertEquals(1, chunkJson.getInt("albumArtChunkIndex"))
        assertEquals(3, chunkJson.getInt("albumArtChunkCount"))
        assertEquals(chunks[1], chunkJson.getString("albumArtChunk"))
    }

    @Test
    fun senderAnnounceSanitizesColonInName() {
        val wire = buildSenderAnnounce("Jay:Phone", 50124, "Phone", "Android 15")
        val parsed = parseSenderAnnounce(wire)

        assertTrue(parsed.isSuccess)
        assertNotNull(parsed.value)
        assertEquals("Jay-Phone", parsed.value!!.name)
    }

    @Test
    fun disconnectJsonIsSpecCompliant() {
        val json = JSONObject(buildDisconnectJson())

        assertEquals("DISCONNECT", json.getString("command"))
        assertEquals(1, json.length())
    }

    private fun loadVectors(name: String): List<JSONObject> {
        val stream = javaClass.classLoader?.getResourceAsStream(name)
            ?: error("Missing protocol vector resource '$name'.")
        val text = stream.bufferedReader().use { it.readText() }
        val array = JSONObject(text).getJSONArray("vectors")
        return (0 until array.length()).map { array.getJSONObject(it) }
    }

    private fun compareError(
        failures: MutableList<String>,
        id: String,
        expect: JSONObject,
        actual: String?,
    ) {
        val wanted = expect.optString("error")
        if (wanted.isNotEmpty() && wanted != actual) {
            failures += "$id: expected error '$wanted', got '$actual'."
        }
    }

    private fun compare(
        failures: MutableList<String>,
        id: String,
        field: String,
        expected: String,
        actual: String,
    ) {
        if (expected.isNotEmpty() && expected != actual) {
            failures += "$id: $field expected '$expected', got '$actual'."
        }
    }

    private fun compare(
        failures: MutableList<String>,
        id: String,
        field: String,
        expected: Int,
        actual: Int,
    ) {
        if (expected != actual) {
            failures += "$id: $field expected $expected, got $actual."
        }
    }

    private fun assertNoFailures(failures: List<String>) {
        if (failures.isNotEmpty()) {
            fail(failures.joinToString(System.lineSeparator()))
        }
    }
}
