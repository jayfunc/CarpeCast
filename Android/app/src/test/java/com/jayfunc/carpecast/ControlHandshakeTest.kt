package com.jayfunc.carpecast

import org.json.JSONObject
import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Assert.fail
import org.junit.Test

class ControlHandshakeTest {
    @Test
    fun goldenVectorsMatchCodec() {
        val failures = mutableListOf<String>()
        val root = JSONObject(
            javaClass.classLoader!!
                .getResourceAsStream("control.json")!!
                .bufferedReader()
                .use { it.readText() }
        )
        val vectors = root.getJSONArray("vectors")

        for (index in 0 until vectors.length()) {
            val vector = vectors.getJSONObject(index)
            val id = vector.getString("id")
            val expect = vector.getJSONObject("expect")
            val expectedValid = expect.getBoolean("valid")
            val result = parseControlMessage(vector.getJSONObject("payload").toString())

            if (!expectedValid) {
                val failure = result as? ControlParseResult.Failure
                if (failure == null) {
                    failures += "$id: expected invalid, but the parser accepted it."
                } else if (expect.has("error") && expect.getString("error") != failure.error) {
                    failures += "$id: expected error '${expect.getString("error")}', got '${failure.error}'."
                }
                continue
            }

            if (expect.optString("type") == "HELLO") {
                if (result !is ControlParseResult.Hello) {
                    failures += "$id: expected HELLO."
                }
                continue
            }

            val ack = (result as? ControlParseResult.Ack)?.ack
            if (ack == null) {
                failures += "$id: expected HELLO_ACK."
                continue
            }
            if (expect.has("role") && expect.getString("role") != ack.role) {
                failures += "$id: role mismatch."
            }
            if (expect.has("deviceId") && expect.getString("deviceId") != ack.deviceId) {
                failures += "$id: deviceId mismatch."
            }
            if (expect.has("port") && expect.getInt("port") != ack.port) {
                failures += "$id: port mismatch."
            }
        }

        if (failures.isNotEmpty()) {
            fail(failures.joinToString(System.lineSeparator()))
        }
    }

    @Test
    fun helloRoundTrip() {
        val parsed = parseControlMessage(buildControlHelloJson())

        assertTrue(parsed is ControlParseResult.Hello)
    }

    @Test
    fun ackParsesAllFields() {
        val json = buildControlAckJson(
            role = "sender",
            deviceId = "6c1f4f2e-6a0e-4b8e-9d9a-2f7a2f0c9b31",
            name = "Pixel 9",
            deviceType = "Phone",
            osVersion = "Android 15",
            port = 50124,
            caps = listOf("playbackSpeed", "chunkedArt"),
        )

        val parsed = parseControlMessage(json) as ControlParseResult.Ack

        assertEquals("sender", parsed.ack.role)
        assertEquals("Pixel 9", parsed.ack.name)
        assertEquals(50124, parsed.ack.port)
        assertEquals(listOf("playbackSpeed", "chunkedArt"), parsed.ack.caps)
    }

    @Test
    fun missingPortIsRequired() {
        val json = JSONObject()
            .put("type", "HELLO_ACK")
            .put("v", 1)
            .put("role", "receiver")
            .put("deviceId", "device-id")
            .put("name", "PC")
            .put("deviceType", "Desktop")
            .put("osVersion", "Windows 11")
            .toString()

        val parsed = parseControlMessage(json) as ControlParseResult.Failure

        assertEquals("required", parsed.error)
    }

    @Test
    fun invalidRoleIsRejected() {
        val json = JSONObject()
            .put("type", "HELLO_ACK")
            .put("v", 1)
            .put("role", "phone")
            .put("deviceId", "device-id")
            .put("name", "Pixel")
            .put("deviceType", "Phone")
            .put("osVersion", "Android 15")
            .put("port", 50124)
            .toString()

        val parsed = parseControlMessage(json) as ControlParseResult.Failure

        assertEquals("role", parsed.error)
    }

    @Test
    fun unsupportedVersionIsRejected() {
        val json = JSONObject()
            .put("type", "HELLO")
            .put("v", 2)
            .toString()

        val parsed = parseControlMessage(json) as ControlParseResult.Failure

        assertEquals("version", parsed.error)
    }
}
