package com.jayfunc.carpecast

import org.json.JSONArray
import org.json.JSONObject

data class ControlAck(
    val role: String,
    val deviceId: String,
    val name: String,
    val deviceType: String,
    val osVersion: String,
    val port: Int,
    val caps: List<String>,
)

sealed class ControlParseResult {
    object Hello : ControlParseResult()
    data class Ack(val ack: ControlAck) : ControlParseResult()
    data class Failure(val error: String) : ControlParseResult()
}

fun buildControlHelloJson(): String {
    return JSONObject()
        .put("type", "HELLO")
        .put("v", 1)
        .toString()
}

fun buildControlAckJson(
    role: String,
    deviceId: String,
    name: String,
    deviceType: String,
    osVersion: String,
    port: Int,
    caps: List<String>,
): String {
    return JSONObject().apply {
        put("type", "HELLO_ACK")
        put("v", 1)
        put("role", role)
        put("deviceId", deviceId)
        put("name", name)
        put("deviceType", deviceType)
        put("osVersion", osVersion)
        put("port", port)
        put("caps", JSONArray(caps))
    }.toString()
}

fun parseControlMessage(text: String): ControlParseResult {
    val obj = try {
        JSONObject(text)
    } catch (e: Exception) {
        return ControlParseResult.Failure("json")
    }

    val type = obj.opt("type")
    if (type !is String || (type != "HELLO" && type != "HELLO_ACK")) {
        return ControlParseResult.Failure("type")
    }

    val version = obj.opt("v")
    if (version !is Number || version.toDouble() != 1.0) {
        return ControlParseResult.Failure("version")
    }

    if (type == "HELLO") {
        return ControlParseResult.Hello
    }

    val role = obj.optStringOrNull("role")
        ?: return ControlParseResult.Failure("required")
    if (role != "receiver" && role != "sender") {
        return ControlParseResult.Failure("role")
    }

    val deviceId = obj.optStringOrNull("deviceId")
        ?: return ControlParseResult.Failure("required")
    if (deviceId.length > 128 || !isPrintableAscii(deviceId)) {
        return ControlParseResult.Failure("type")
    }

    val name = obj.optStringOrNull("name")
        ?: return ControlParseResult.Failure("required")
    val deviceType = obj.optStringOrNull("deviceType")
        ?: return ControlParseResult.Failure("required")
    val osVersion = obj.optStringOrNull("osVersion")
        ?: return ControlParseResult.Failure("required")
    if (name.isEmpty() || name.length > 256
        || deviceType.isEmpty() || deviceType.length > 32
        || osVersion.isEmpty() || osVersion.length > 128) {
        return ControlParseResult.Failure("type")
    }

    val portValue = obj.opt("port")
    if (portValue !is Number) {
        return ControlParseResult.Failure("required")
    }
    val port = portValue.toDouble()
    if (port % 1.0 != 0.0 || port < 1 || port > 65535) {
        return ControlParseResult.Failure("range")
    }

    val caps = mutableListOf<String>()
    val capsValue = obj.opt("caps")
    if (capsValue != null) {
        if (capsValue !is JSONArray) {
            return ControlParseResult.Failure("caps")
        }
        for (index in 0 until capsValue.length()) {
            val cap = capsValue.opt(index)
            if (cap !is String || cap.isEmpty()) {
                return ControlParseResult.Failure("caps")
            }
            caps += cap
        }
    }

    return ControlParseResult.Ack(
        ControlAck(
            role = role,
            deviceId = deviceId,
            name = name,
            deviceType = deviceType,
            osVersion = osVersion,
            port = port.toInt(),
            caps = caps,
        )
    )
}

private fun JSONObject.optStringOrNull(key: String): String? {
    val value = opt(key)
    return value as? String
}

private fun isPrintableAscii(value: String): Boolean {
    if (value.isEmpty()) {
        return false
    }
    return value.all { it in '!'..'~' }
}
