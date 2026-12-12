#!/usr/bin/env python3
"""CarpeCast protocol v1 conformance kit.

Commands:
  check          Validate the golden vectors and schemas.
  loopback       Run a reference receiver and sender against each other.
  fake-receiver  Announce a receiver and validate real sender apps.
  fake-sender    Announce a sender and validate a real receiver app.

The kit uses only the Python standard library. It is the executable definition
of shared/protocol/v1.md; platform tests should consume the same JSON vectors.
"""

from __future__ import annotations

import argparse
import json
import re
import socket
import sys
import threading
import time
import uuid
from pathlib import Path
from typing import Any, Callable

ROOT = Path(__file__).resolve().parents[2]
PROTOCOL_DIR = ROOT / "shared" / "protocol"
SCHEMA_DIR = PROTOCOL_DIR / "schema"
VECTOR_DIR = PROTOCOL_DIR / "vectors"

RECEIVER_PREFIX = "CARPECAST_RECEIVER"
SENDER_PREFIX = "CARPECAST_SENDER"
CONTROL_PORT = 5004
ANNOUNCE_FIELDS = ["prefix", "name", "port", "deviceType", "osVersion"]
REQUIRED_STATE_FIELDS = [
    "title",
    "artist",
    "album",
    "isPlaying",
    "position",
    "duration",
    "commandPort",
    "deviceName",
    "deviceType",
    "osVersion",
]
CHUNK_FIELDS = [
    "albumArtTransferId",
    "albumArtChunkIndex",
    "albumArtChunkCount",
    "albumArtChunk",
]
COMMAND_NAMES = [
    "CONNECT_REQUEST",
    "DISCONNECT_REQUEST",
    "TOGGLE_PLAY",
    "PLAY",
    "PAUSE",
    "NEXT",
    "PREV",
    "SEEK",
]
MAX_ANNOUNCE_BYTES = 1024
MAX_CHUNK_COUNT = 1000
MAX_CHUNK_TEXT = 4096
MAX_COMMAND_BYTES = 256

BASE64_RE = re.compile(
    r"^(?:[A-Za-z0-9+/]{4})*(?:[A-Za-z0-9+/]{2}==|[A-Za-z0-9+/]{3}=)?$"
)
CHUNK_TEXT_RE = re.compile(r"^[A-Za-z0-9+/=]*$")
PRINTABLE_RE = re.compile(r"^[!-~]+$")

PNG_1X1 = (
    "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQ"
    "DwAEhQGAhKmMIQAAAABJRU5ErkJggg=="
)


class ParseError(Exception):
    def __init__(self, code: str, message: str = ""):
        super().__init__(message or code)
        self.code = code
        self.message = message or code


# ---------------------------------------------------------------------------
# Schema validation (small JSON Schema subset used by shared/protocol/schema)
# ---------------------------------------------------------------------------


def schema_errors(instance: Any, schema: dict[str, Any], path: str = "$") -> list[str]:
    errors: list[str] = []

    if "anyOf" in schema:
        if not any(not schema_errors(instance, sub, path) for sub in schema["anyOf"]):
            errors.append(f"{path}: does not match anyOf")
    if "oneOf" in schema:
        matches = sum(1 for sub in schema["oneOf"] if not schema_errors(instance, sub, path))
        if matches != 1:
            errors.append(f"{path}: matched {matches} oneOf branches")
    if "allOf" in schema:
        for sub in schema["allOf"]:
            errors.extend(schema_errors(instance, sub, path))
    if "not" in schema:
        if not schema_errors(instance, schema["not"], path):
            errors.append(f"{path}: matches a forbidden schema")

    if "const" in schema and instance != schema["const"]:
        errors.append(f"{path}: expected const {schema['const']!r}")
    if "enum" in schema and instance not in schema["enum"]:
        errors.append(f"{path}: {instance!r} is not in enum")

    expected_type = schema.get("type")
    if expected_type:
        type_ok = {
            "object": isinstance(instance, dict),
            "array": isinstance(instance, list),
            "string": isinstance(instance, str),
            "boolean": isinstance(instance, bool),
            "integer": isinstance(instance, int) and not isinstance(instance, bool),
            "number": isinstance(instance, (int, float)) and not isinstance(instance, bool),
            "null": instance is None,
        }.get(expected_type, True)
        if not type_ok:
            errors.append(f"{path}: expected {expected_type}, got {type(instance).__name__}")
            return errors

    if isinstance(instance, dict):
        for required in schema.get("required", []):
            if required not in instance:
                errors.append(f"{path}: missing required property {required!r}")
        properties = schema.get("properties", {})
        additional = schema.get("additionalProperties", True)
        for key, value in instance.items():
            if key in properties:
                errors.extend(schema_errors(value, properties[key], f"{path}.{key}"))
            elif additional is False:
                errors.append(f"{path}: unexpected property {key!r}")
        for key, dependencies in schema.get("dependentRequired", {}).items():
            if key in instance:
                for dependency in dependencies:
                    if dependency not in instance:
                        errors.append(f"{path}: {key!r} requires {dependency!r}")

    if isinstance(instance, str):
        if "minLength" in schema and len(instance) < schema["minLength"]:
            errors.append(f"{path}: shorter than minLength")
        if "maxLength" in schema and len(instance) > schema["maxLength"]:
            errors.append(f"{path}: longer than maxLength")
        if "pattern" in schema and not re.search(schema["pattern"], instance):
            errors.append(f"{path}: does not match pattern")

    if isinstance(instance, (int, float)) and not isinstance(instance, bool):
        if "minimum" in schema and instance < schema["minimum"]:
            errors.append(f"{path}: below minimum")
        if "maximum" in schema and instance > schema["maximum"]:
            errors.append(f"{path}: above maximum")

    return errors


# ---------------------------------------------------------------------------
# Wire codec
# ---------------------------------------------------------------------------


def parse_announce(text: str, expected_prefix: str) -> dict[str, Any]:
    if not isinstance(text, str):
        raise ParseError("type")
    if len(text.encode("utf-8")) > MAX_ANNOUNCE_BYTES:
        raise ParseError("too-long")
    if any(ch in text for ch in "\r\n\0"):
        raise ParseError("control-char")

    parts = text.split(":")
    if not parts or parts[0] != expected_prefix:
        raise ParseError("prefix")
    if len(parts) != 5:
        raise ParseError("field-count")

    name, port_text, device_type, os_version = parts[1], parts[2], parts[3], parts[4]
    if not name:
        raise ParseError("name-empty")
    if len(name) > 256:
        raise ParseError("name-too-long")
    if any(ord(ch) < 32 for ch in name):
        raise ParseError("control-char")
    if not port_text.isascii() or not port_text.isdigit():
        raise ParseError("port-syntax")
    port = int(port_text)
    if not 1 <= port <= 65535:
        raise ParseError("port-range")
    if not device_type:
        raise ParseError("device-type-empty")
    if len(device_type) > 32:
        raise ParseError("device-type-too-long")
    if not os_version:
        raise ParseError("os-version-empty")
    if len(os_version) > 128:
        raise ParseError("os-version-too-long")

    return {
        "prefix": parts[0],
        "name": name,
        "port": port,
        "deviceType": device_type,
        "osVersion": os_version,
    }


def parse_command(text: str) -> dict[str, Any]:
    if not isinstance(text, str):
        raise ParseError("type")
    if not text:
        raise ParseError("empty")
    if len(text.encode("utf-8")) > MAX_COMMAND_BYTES:
        raise ParseError("too-long")
    if any(ch in text for ch in "\r\n\t") or text != text.strip():
        raise ParseError("whitespace")

    if text in COMMAND_NAMES and text != "SEEK":
        return {"name": text}

    if text.startswith("SEEK:"):
        position_text = text[len("SEEK:") :]
        if not position_text.isascii() or not position_text.isdigit():
            raise ParseError("seek")
        position = int(position_text)
        if position > 2**63 - 1:
            raise ParseError("seek")
        return {"name": "SEEK", "positionMs": position}

    return {"ignored": True, "text": text}


def parse_media_state_obj(obj: Any) -> dict[str, Any]:
    if not isinstance(obj, dict):
        raise ParseError("not-object")

    if "command" in obj:
        command = obj["command"]
        if not isinstance(command, str):
            raise ParseError("type")
        if command == "DISCONNECT":
            return {
                "valid": True,
                "isDisconnect": True,
                "ignored": False,
                "payload": obj,
                "albumArt": "absent",
            }
        return {
            "valid": True,
            "isDisconnect": False,
            "ignored": True,
            "payload": obj,
            "albumArt": "absent",
        }

    for field in REQUIRED_STATE_FIELDS:
        if field not in obj:
            raise ParseError("required", f"missing {field}")

    for field in ("title", "artist", "album"):
        if not isinstance(obj[field], str):
            raise ParseError("type", f"{field} must be a string")
        if len(obj[field]) > 4096:
            raise ParseError("too-long", f"{field} is too long")

    if not isinstance(obj["isPlaying"], bool):
        raise ParseError("type", "isPlaying must be a boolean")

    for field in ("position", "duration"):
        value = obj[field]
        if not isinstance(value, (int, float)) or isinstance(value, bool):
            raise ParseError("type", f"{field} must be a number")
        if value < 0:
            raise ParseError("range", f"{field} must be non-negative")

    if "playbackSpeed" in obj:
        speed = obj["playbackSpeed"]
        if not isinstance(speed, (int, float)) or isinstance(speed, bool):
            raise ParseError("type", "playbackSpeed must be a number")
        if speed < 0:
            raise ParseError("range", "playbackSpeed must be non-negative")

    command_port = obj["commandPort"]
    if not isinstance(command_port, int) or isinstance(command_port, bool):
        raise ParseError("type", "commandPort must be an integer")
    if not 1 <= command_port <= 65535:
        raise ParseError("range", "commandPort is out of range")

    for field, limit in (("deviceName", 256), ("deviceType", 32), ("osVersion", 128)):
        value = obj[field]
        if not isinstance(value, str):
            raise ParseError("type", f"{field} must be a string")
        if not value:
            raise ParseError("required", f"{field} must not be empty")
        if len(value) > limit:
            raise ParseError("too-long", f"{field} is too long")

    chunk_present = [field for field in CHUNK_FIELDS if field in obj]
    if chunk_present:
        if len(chunk_present) != len(CHUNK_FIELDS):
            raise ParseError("chunk", "all chunk fields must accompany each other")
        if "albumArt" in obj:
            raise ParseError("chunk", "albumArt and chunk fields are mutually exclusive")

        transfer_id = obj["albumArtTransferId"]
        if not isinstance(transfer_id, str) or not PRINTABLE_RE.fullmatch(transfer_id):
            raise ParseError("chunk", "invalid albumArtTransferId")
        if len(transfer_id) > 128:
            raise ParseError("chunk", "albumArtTransferId is too long")

        count = obj["albumArtChunkCount"]
        if not isinstance(count, int) or isinstance(count, bool) or not 1 <= count <= MAX_CHUNK_COUNT:
            raise ParseError("chunk", "albumArtChunkCount is out of range")

        index = obj["albumArtChunkIndex"]
        if not isinstance(index, int) or isinstance(index, bool) or not 0 <= index < count:
            raise ParseError("chunk", "albumArtChunkIndex is out of range")

        chunk_text = obj["albumArtChunk"]
        if not isinstance(chunk_text, str):
            raise ParseError("chunk", "albumArtChunk must be a string")
        if len(chunk_text) > MAX_CHUNK_TEXT or not CHUNK_TEXT_RE.fullmatch(chunk_text):
            raise ParseError("chunk", "albumArtChunk is not a base64 slice")

        album_art_state = "chunk"
    elif "albumArt" in obj:
        album_art = obj["albumArt"]
        if not isinstance(album_art, str):
            raise ParseError("base64", "albumArt must be a string")
        if len(album_art) > 60000:
            raise ParseError("base64", "albumArt is too long")
        if not BASE64_RE.fullmatch(album_art):
            raise ParseError("base64", "albumArt is not padded base64")
        album_art_state = "empty" if album_art == "" else "present"
    else:
        album_art_state = "absent"

    return {
        "valid": True,
        "isDisconnect": False,
        "ignored": False,
        "payload": obj,
        "albumArt": album_art_state,
    }


def parse_media_state(text: str) -> dict[str, Any]:
    try:
        obj = json.loads(text)
    except json.JSONDecodeError as exc:
        raise ParseError("json", str(exc)) from exc
    return parse_media_state_obj(obj)


# ---------------------------------------------------------------------------
# Vector loading and checking
# ---------------------------------------------------------------------------


def load_schemas() -> dict[str, dict[str, Any]]:
    schemas = {}
    for name in (
        "announce-v1",
        "media-state-v1",
        "disconnect-v1",
        "command-v1",
        "control-v1",
    ):
        path = SCHEMA_DIR / f"{name}.schema.json"
        schemas[name] = json.loads(path.read_text(encoding="utf-8"))
    return schemas


def load_vector_file(path: Path) -> dict[str, Any]:
    try:
        data = json.loads(path.read_text(encoding="utf-8"))
    except Exception as exc:
        raise SystemExit(f"{path}: invalid JSON: {exc}") from exc
    if data.get("spec") != "v1":
        raise SystemExit(f"{path}: expected spec 'v1'")
    if not isinstance(data.get("vectors"), list):
        raise SystemExit(f"{path}: missing vectors list")
    return data


def load_all_vectors(vector_dir: Path) -> tuple[list[dict[str, Any]], dict[str, Any]]:
    vectors: list[dict[str, Any]] = []
    bases: dict[str, Any] = {}
    seen: set[str] = set()
    for path in sorted(vector_dir.glob("*.json")):
        data = load_vector_file(path)
        for base_id, base in data.get("bases", {}).items():
            if base_id in bases:
                raise SystemExit(f"duplicate base {base_id!r} in {path}")
            bases[base_id] = base
        for vector in data["vectors"]:
            vector_id = vector.get("id")
            if not vector_id:
                raise SystemExit(f"{path}: vector without id")
            if vector_id in seen:
                raise SystemExit(f"duplicate vector id {vector_id!r}")
            seen.add(vector_id)
            vectors.append(vector)
    return vectors, bases


def validate_schema(schemas: dict[str, Any], schema_name: str, value: Any) -> list[str]:
    return schema_errors(value, schemas[schema_name])


def expect_error_code(error: ParseError | None, expected: dict[str, Any]) -> str | None:
    if expected.get("valid"):
        if error is not None:
            return f"expected valid, got error {error.code!r}"
        return None
    wanted = expected.get("error")
    if error is None:
        return "expected invalid, but the parser accepted the packet"
    if wanted and error.code != wanted:
        return f"expected error {wanted!r}, got {error.code!r}"
    return None


def compare_fields(actual: dict[str, Any], expected: dict[str, Any] | None) -> str | None:
    for key, value in (expected or {}).items():
        if key not in actual:
            return f"missing field {key!r}"
        if actual[key] != value:
            return f"{key!r}: expected {value!r}, got {actual[key]!r}"
    return None


def check_discovery_vector(
    vector: dict[str, Any], schemas: dict[str, Any]
) -> str | None:
    prefix = RECEIVER_PREFIX if vector["kind"] == "discovery.receiver" else SENDER_PREFIX
    expected = vector["expect"]
    try:
        parsed = parse_announce(vector["payload"], prefix)
    except ParseError as exc:
        return expect_error_code(exc, expected)

    if not expected.get("valid"):
        return expect_error_code(None, expected)

    errors = validate_schema(schemas, "announce-v1", parsed)
    if errors:
        return "schema: " + "; ".join(errors)
    return compare_fields(parsed, expected.get("parsed"))


def check_media_state_vector(
    vector: dict[str, Any], schemas: dict[str, Any]
) -> str | None:
    expected = vector["expect"]
    raw = vector.get("kind") == "raw"
    payload = vector["payload"]
    try:
        result = parse_media_state(payload) if raw else parse_media_state_obj(payload)
    except ParseError as exc:
        return expect_error_code(exc, expected)

    if not expected.get("valid"):
        return expect_error_code(None, expected)

    if expected.get("ignored"):
        if not result.get("ignored"):
            return "expected the packet to be ignored"
        return None

    if "isDisconnect" in expected and result["isDisconnect"] != expected["isDisconnect"]:
        return (
            f"isDisconnect: expected {expected['isDisconnect']!r}, "
            f"got {result['isDisconnect']!r}"
        )
    if "albumArt" in expected and result["albumArt"] != expected["albumArt"]:
        return f"albumArt: expected {expected['albumArt']!r}, got {result['albumArt']!r}"

    if result["isDisconnect"]:
        errors = validate_schema(schemas, "disconnect-v1", result["payload"])
    else:
        errors = validate_schema(schemas, "media-state-v1", result["payload"])
    if errors:
        return "schema: " + "; ".join(errors)

    return compare_fields(result["payload"], expected.get("fields"))


def parse_control(obj: Any) -> dict[str, Any]:
    if not isinstance(obj, dict):
        raise ParseError("not-object")

    message_type = obj.get("type")
    if message_type not in ("HELLO", "HELLO_ACK"):
        raise ParseError("type", "unknown control message type")

    version = obj.get("v")
    if not isinstance(version, int) or isinstance(version, bool) or version != 1:
        raise ParseError("version", "unsupported control version")

    if message_type == "HELLO":
        return {"valid": True, "type": "HELLO"}

    for field in ("role", "deviceId", "name", "deviceType", "osVersion", "port"):
        if field not in obj:
            raise ParseError("required", f"missing {field}")

    role = obj["role"]
    if role not in ("receiver", "sender"):
        raise ParseError("role", "role must be receiver or sender")

    device_id = obj["deviceId"]
    if not isinstance(device_id, str) or not PRINTABLE_RE.fullmatch(device_id):
        raise ParseError("type", "deviceId must be printable ASCII")
    if len(device_id) > 128:
        raise ParseError("too-long", "deviceId is too long")

    for field, limit in (("name", 256), ("deviceType", 32), ("osVersion", 128)):
        value = obj[field]
        if not isinstance(value, str) or not value:
            raise ParseError("type", f"{field} must be a non-empty string")
        if len(value) > limit:
            raise ParseError("too-long", f"{field} is too long")

    port = obj["port"]
    if not isinstance(port, int) or isinstance(port, bool):
        raise ParseError("type", "port must be an integer")
    if not 1 <= port <= 65535:
        raise ParseError("range", "port is out of range")

    caps = obj.get("caps")
    if caps is not None:
        if not isinstance(caps, list) or any(
            not isinstance(cap, str) or not cap for cap in caps
        ):
            raise ParseError("caps", "caps must be an array of strings")

    return {
        "valid": True,
        "type": "HELLO_ACK",
        "role": role,
        "deviceId": device_id,
        "port": port,
    }


def build_control_ack(
    role: str,
    device_id: str,
    name: str,
    device_type: str,
    os_version: str,
    port: int,
    caps: list[str],
) -> dict[str, Any]:
    return {
        "type": "HELLO_ACK",
        "v": 1,
        "role": role,
        "deviceId": device_id,
        "name": name,
        "deviceType": device_type,
        "osVersion": os_version,
        "port": port,
        "caps": caps,
    }


def control_responder_loop(
    sock: socket.socket,
    stop_event: threading.Event,
    ack: dict[str, Any],
) -> None:
    while not stop_event.is_set():
        try:
            raw, addr = sock.recvfrom(65535)
        except socket.timeout:
            continue
        except OSError:
            return
        try:
            parsed = parse_control(json.loads(raw.decode("utf-8")))
        except (ValueError, ParseError):
            continue
        if parsed.get("type") != "HELLO":
            continue
        try:
            sock.sendto(json.dumps(ack).encode("utf-8"), addr)
        except OSError:
            if stop_event.is_set():
                return


def request_control_ack(
    host: str,
    port: int,
    timeout: float = 2.0,
    attempts: int = 3,
) -> tuple[dict[str, Any], tuple[str, int]] | None:
    sock = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
    sock.settimeout(timeout)
    payload = json_bytes({"type": "HELLO", "v": 1})
    try:
        for _ in range(attempts):
            try:
                sock.sendto(payload, (host, port))
                raw, addr = sock.recvfrom(65535)
            except socket.timeout:
                continue
            except OSError:
                continue
            try:
                parsed = parse_control(json.loads(raw.decode("utf-8")))
            except (ValueError, ParseError):
                continue
            if parsed.get("type") == "HELLO_ACK":
                return parsed, addr
    finally:
        sock.close()
    return None


def check_control_vector(vector: dict[str, Any], schemas: dict[str, Any]) -> str | None:
    expected = vector["expect"]
    try:
        parsed = parse_control(vector["payload"])
    except ParseError as exc:
        return expect_error_code(exc, expected)

    if not expected.get("valid"):
        return expect_error_code(None, expected)

    errors = validate_schema(schemas, "control-v1", vector["payload"])
    if errors:
        return "schema: " + "; ".join(errors)
    return compare_fields(parsed, expected)


def check_command_vector(vector: dict[str, Any], schemas: dict[str, Any]) -> str | None:
    expected = vector["expect"]
    try:
        result = parse_command(vector["payload"])
    except ParseError as exc:
        return expect_error_code(exc, expected)

    if not expected.get("valid"):
        return expect_error_code(None, expected)

    if expected.get("ignored"):
        if not result.get("ignored"):
            return "expected the command to be ignored"
        return None

    errors = validate_schema(schemas, "command-v1", result)
    if errors:
        return "schema: " + "; ".join(errors)
    return compare_fields(result, expected.get("parsed"))


def assemble_chunk_sequence(
    vector: dict[str, Any], bases: dict[str, Any]
) -> tuple[str | None, str | None]:
    base_id = vector.get("base")
    if base_id not in bases:
        return None, f"unknown base {base_id!r}"
    base = dict(bases[base_id])
    transfer_id = vector.get("transferId")
    count = vector.get("chunkCount")
    omit = set(vector.get("omitFields", []))
    entries = vector.get("chunks", [])

    if not isinstance(count, int) or isinstance(count, bool):
        return None, "chunk"
    if not 1 <= count <= MAX_CHUNK_COUNT:
        return None, "chunk"
    if not isinstance(transfer_id, str) or not transfer_id:
        return None, "chunk"

    parts: dict[int, str] = {}
    for entry in entries:
        packet = dict(base)
        packet["albumArtTransferId"] = transfer_id
        packet["albumArtChunkIndex"] = entry.get("index")
        packet["albumArtChunkCount"] = count
        packet["albumArtChunk"] = entry.get("data")
        for field in omit:
            packet.pop(field, None)
        try:
            parse_media_state_obj(packet)
        except ParseError as exc:
            return None, exc.code
        index = entry.get("index")
        data = entry.get("data")
        if index in parts and parts[index] != data:
            return None, "chunk"
        parts[index] = data

    if len(parts) != count:
        return None, "chunk"
    assembled = "".join(parts[index] for index in range(count))
    if not BASE64_RE.fullmatch(assembled):
        return None, "base64"
    return assembled, None


def check_chunk_vector(
    vector: dict[str, Any], bases: dict[str, Any]
) -> str | None:
    expected = vector["expect"]
    assembled, error_code = assemble_chunk_sequence(vector, bases)
    if expected.get("valid"):
        if error_code:
            return f"expected a complete transfer, got error {error_code!r}"
        want = expected.get("albumArt")
        if want is not None and assembled != want:
            return "assembled albumArt does not match"
        return None
    wanted = expected.get("error")
    if error_code is None:
        return "expected an invalid transfer, but assembly completed"
    if wanted and error_code != wanted:
        return f"expected error {wanted!r}, got {error_code!r}"
    return None


def check_schema_contract(schemas: dict[str, Any]) -> list[str]:
    errors: list[str] = []
    announce_required = schemas["announce-v1"].get("required", [])
    if announce_required != ANNOUNCE_FIELDS:
        errors.append(
            f"announce schema required {announce_required!r} != {ANNOUNCE_FIELDS!r}"
        )
    state_required = schemas["media-state-v1"].get("required", [])
    if state_required != REQUIRED_STATE_FIELDS:
        errors.append(
            f"media-state schema required {state_required!r} != {REQUIRED_STATE_FIELDS!r}"
        )
    command_enum = (
        schemas["command-v1"].get("properties", {}).get("name", {}).get("enum", [])
    )
    if command_enum != COMMAND_NAMES:
        errors.append(f"command schema enum {command_enum!r} != {COMMAND_NAMES!r}")
    return errors


def cmd_check(args: argparse.Namespace) -> int:
    schemas = load_schemas()
    vectors, bases = load_all_vectors(args.vectors)
    failures: list[str] = []
    vector_failures = 0

    for error in check_schema_contract(schemas):
        failures.append(f"schema contract: {error}")
        print(f"FAIL schema contract: {error}")

    kind_checks: dict[str, Callable[[dict[str, Any], dict[str, Any]], str | None]] = {
        "discovery.receiver": lambda v, s: check_discovery_vector(v, s),
        "discovery.sender": lambda v, s: check_discovery_vector(v, s),
        "media-state": lambda v, s: check_media_state_vector(v, s),
        "raw": lambda v, s: check_media_state_vector(v, s),
        "command": lambda v, s: check_command_vector(v, s),
        "control": lambda v, s: check_control_vector(v, s),
    }

    for vector in vectors:
        vector_id = vector["id"]
        kind = vector.get("kind")
        if kind == "chunk-sequence":
            error = check_chunk_vector(vector, bases)
        elif kind in kind_checks:
            error = kind_checks[kind](vector, schemas)
        else:
            error = f"unknown vector kind {kind!r}"

        if error:
            vector_failures += 1
            failures.append(f"{vector_id}: {error}")
            print(f"FAIL {vector_id}: {error}")
        elif not args.quiet:
            print(f"PASS {vector_id}")

    print()
    print(f"{len(vectors) - vector_failures}/{len(vectors)} vectors passed")
    if failures:
        print(f"{len(failures)} failure(s)")
        return 1
    print("Protocol v1 conformance: OK")
    return 0


# ---------------------------------------------------------------------------
# Reference nodes (used by loopback and the fake endpoints)
# ---------------------------------------------------------------------------


def json_bytes(obj: Any) -> bytes:
    return json.dumps(obj, ensure_ascii=False, separators=(",", ":")).encode("utf-8")


def split_chunks(text: str, size: int) -> list[str]:
    return [text[index : index + size] for index in range(0, len(text), size)]


def find_free_udp_port(host: str = "127.0.0.1") -> int:
    sock = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
    try:
        sock.bind((host, 0))
        return sock.getsockname()[1]
    finally:
        sock.close()


def open_control_socket(bind_host: str, port: int) -> socket.socket | None:
    sock = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
    sock.settimeout(0.5)
    try:
        sock.bind((bind_host, port))
    except OSError as exc:
        sock.close()
        print(
            f"warning: control port {port} unavailable ({exc}); "
            "manual connections will not work",
            file=sys.stderr,
        )
        return None
    return sock


class ReceiverNode:
    """Reference receiver: announces, accepts media state, sends commands."""

    def __init__(
        self,
        name: str,
        discovery_port: int,
        sender_discovery_port: int,
        bind_host: str = "127.0.0.1",
        announce_host: str = "127.0.0.1",
        announce_interval: float = 0.2,
        on_state: Callable[[dict[str, Any]], None] | None = None,
        on_sender: Callable[[dict[str, Any]], None] | None = None,
        control_port: int | None = None,
        device_id: str | None = None,
    ):
        self.name = name
        self.discovery_port = discovery_port
        self.sender_discovery_port = sender_discovery_port
        self.bind_host = bind_host
        self.announce_host = announce_host
        self.announce_interval = announce_interval
        self.on_state = on_state
        self.on_sender = on_sender
        self.control_port = control_port

        self.stop_event = threading.Event()
        self.lock = threading.RLock()
        self.condition = threading.Condition(self.lock)
        self.senders: dict[str, dict[str, Any]] = {}
        self.active: dict[str, Any] | None = None
        self.last_state: dict[str, Any] | None = None
        self.last_art: str | None = None
        self.transfers: dict[tuple[str, str], dict[str, Any]] = {}
        self.disconnect_event = threading.Event()
        self.threads: list[threading.Thread] = []
        self.data_sock: socket.socket | None = None
        self.sender_sock: socket.socket | None = None
        self.announce_sock: socket.socket | None = None
        self.control_sock: socket.socket | None = None
        self.device_id = device_id or str(uuid.uuid4())
        self.data_port = 0

    def start(self) -> None:
        self.data_sock = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
        self.data_sock.bind((self.bind_host, 0))
        self.data_sock.settimeout(0.5)
        self.data_port = self.data_sock.getsockname()[1]

        self.sender_sock = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
        self.sender_sock.setsockopt(socket.SOL_SOCKET, socket.SO_REUSEADDR, 1)
        self.sender_sock.bind((self.bind_host, self.sender_discovery_port))
        self.sender_sock.settimeout(0.5)

        self.announce_sock = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
        self.announce_sock.setsockopt(socket.SOL_SOCKET, socket.SO_BROADCAST, 1)

        self.threads = [
            threading.Thread(target=self._announce_loop, daemon=True),
            threading.Thread(target=self._sender_loop, daemon=True),
            threading.Thread(target=self._data_loop, daemon=True),
        ]
        if self.control_port:
            self.control_sock = open_control_socket(self.bind_host, self.control_port)
            if self.control_sock is not None:
                ack = build_control_ack(
                    "receiver",
                    self.device_id,
                    self.name,
                    "Desktop",
                    "Windows 11",
                    self.data_port,
                    ["playbackSpeed", "chunkedArt", "seek"],
                )
                self.threads.append(
                    threading.Thread(
                        target=control_responder_loop,
                        args=(self.control_sock, self.stop_event, ack),
                        daemon=True,
                    )
                )
        for thread in self.threads:
            thread.start()

    def stop(self) -> None:
        self.stop_event.set()
        for sock in (
            self.data_sock,
            self.sender_sock,
            self.announce_sock,
            self.control_sock,
        ):
            if sock is not None:
                try:
                    sock.close()
                except OSError:
                    pass
        for thread in self.threads:
            thread.join(timeout=2)

    def _announce_loop(self) -> None:
        assert self.announce_sock is not None
        message = (
            f"{RECEIVER_PREFIX}:{self.name}:{self.data_port}:Desktop:Windows 11"
        ).encode("utf-8")
        while not self.stop_event.is_set():
            try:
                self.announce_sock.sendto(
                    message, (self.announce_host, self.discovery_port)
                )
            except OSError:
                if self.stop_event.is_set():
                    return
            self.stop_event.wait(self.announce_interval)

    def _sender_loop(self) -> None:
        assert self.sender_sock is not None
        while not self.stop_event.is_set():
            try:
                raw, addr = self.sender_sock.recvfrom(65535)
            except socket.timeout:
                self._expire_senders()
                continue
            except OSError:
                return
            text = raw.decode("utf-8", errors="replace")
            try:
                parsed = parse_announce(text, SENDER_PREFIX)
            except ParseError:
                continue
            info = {
                "ip": addr[0],
                "commandPort": parsed["port"],
                "name": parsed["name"],
                "deviceType": parsed["deviceType"],
                "osVersion": parsed["osVersion"],
                "lastSeen": time.monotonic(),
            }
            with self.condition:
                self.senders[addr[0]] = info
                self.condition.notify_all()
            if self.on_sender:
                self.on_sender(info)

    def _expire_senders(self) -> None:
        now = time.monotonic()
        with self.condition:
            for ip, info in list(self.senders.items()):
                if now - info["lastSeen"] > 5.0 and (self.active or {}).get("ip") != ip:
                    del self.senders[ip]

    def _data_loop(self) -> None:
        assert self.data_sock is not None
        while not self.stop_event.is_set():
            try:
                raw, addr = self.data_sock.recvfrom(65535)
            except socket.timeout:
                continue
            except OSError:
                return
            text = raw.decode("utf-8", errors="replace")
            try:
                result = parse_media_state(text)
            except ParseError as exc:
                print(f"receiver: bad packet from {addr[0]}: {exc.code}")
                continue

            ip = addr[0]
            callback_state: dict[str, Any] | None = None
            with self.condition:
                if result["isDisconnect"]:
                    self.active = None
                    self.last_state = None
                    self.last_art = None
                    self.disconnect_event.set()
                    self.condition.notify_all()
                    callback_state = {"disconnect": True}
                elif result["ignored"]:
                    continue
                else:
                    state = result["payload"]
                    command_port = state.get("commandPort")
                    known = self.senders.get(ip)
                    if self.active is None and isinstance(command_port, int):
                        self.active = {
                            "ip": ip,
                            "commandPort": command_port,
                            "name": state.get("deviceName", "sender"),
                        }
                    elif self.active is not None and known and known.get("commandPort"):
                        self.active["commandPort"] = known["commandPort"]

                    art_state = result["albumArt"]
                    if art_state == "empty":
                        self.last_art = None
                    elif art_state == "present":
                        self.last_art = state.get("albumArt")
                    elif art_state == "chunk":
                        self._handle_chunk(ip, state)

                    self.last_state = state
                    self.condition.notify_all()
                    callback_state = dict(state)

            if callback_state is not None and self.on_state:
                self.on_state(callback_state)

    def _handle_chunk(self, ip: str, state: dict[str, Any]) -> None:
        transfer_id = state["albumArtTransferId"]
        key = (ip, transfer_id)
        count = state["albumArtChunkCount"]
        entry = self.transfers.get(key)
        if entry is None or entry["count"] != count:
            entry = {"count": count, "parts": {}}
            self.transfers[key] = entry
        entry["parts"][state["albumArtChunkIndex"]] = state["albumArtChunk"]
        if len(entry["parts"]) == count:
            assembled = "".join(entry["parts"][index] for index in range(count))
            del self.transfers[key]
            if BASE64_RE.fullmatch(assembled):
                self.last_art = assembled
                print(f"receiver: artwork reassembled ({len(assembled)} chars)")
            else:
                print(f"receiver: invalid assembled artwork from {ip}")

    def send_command(self, command: str) -> bool:
        with self.condition:
            active = dict(self.active) if self.active else None
            if active is None and self.senders:
                info = next(iter(self.senders.values()))
                active = {"ip": info["ip"], "commandPort": info["commandPort"]}
        if not active or not self.data_sock:
            return False
        self.data_sock.sendto(
            command.encode("utf-8"), (active["ip"], active["commandPort"])
        )
        return True

    def wait_for_sender(self, timeout: float = 5.0) -> dict[str, Any] | None:
        deadline = time.monotonic() + timeout
        with self.condition:
            while time.monotonic() < deadline:
                if self.senders:
                    return next(iter(self.senders.values()))
                self.condition.wait(deadline - time.monotonic())
        return None

    def wait_for_state(
        self, predicate: Callable[[dict[str, Any]], bool], timeout: float = 5.0
    ) -> dict[str, Any] | None:
        deadline = time.monotonic() + timeout
        with self.condition:
            while time.monotonic() < deadline:
                if self.last_state is not None and predicate(self.last_state):
                    return self.last_state
                self.condition.wait(deadline - time.monotonic())
        return None

    def wait_for_art(self, expected: str, timeout: float = 5.0) -> bool:
        deadline = time.monotonic() + timeout
        with self.condition:
            while time.monotonic() < deadline:
                if self.last_art == expected:
                    return True
                self.condition.wait(deadline - time.monotonic())
        return False

    def wait_for_disconnect(self, timeout: float = 5.0) -> bool:
        return self.disconnect_event.wait(timeout)


class SenderNode:
    """Reference sender: announces, sends media state, accepts commands."""

    def __init__(
        self,
        name: str,
        device_type: str,
        os_version: str,
        discovery_port: int,
        sender_discovery_port: int,
        bind_host: str = "127.0.0.1",
        announce_host: str = "127.0.0.1",
        announce_interval: float = 0.2,
        state_interval: float = 0.2,
        state_template: dict[str, Any] | None = None,
        art: str | None = None,
        chunk_size: int = 1000,
        chunk_order: list[int] | str = "sequential",
        on_command: Callable[[str], None] | None = None,
        control_port: int | None = None,
    ):
        self.name = name
        self.device_type = device_type
        self.os_version = os_version
        self.discovery_port = discovery_port
        self.sender_discovery_port = sender_discovery_port
        self.bind_host = bind_host
        self.announce_host = announce_host
        self.announce_interval = announce_interval
        self.state_interval = state_interval
        self.state_template = dict(state_template or {})
        self.art = art
        self.chunk_size = chunk_size
        self.chunk_order = chunk_order
        self.on_command = on_command
        self.control_port = control_port

        self.stop_event = threading.Event()
        self.lock = threading.Lock()
        self.condition = threading.Condition(self.lock)
        self.send_lock = threading.Lock()
        self.receivers: dict[str, dict[str, Any]] = {}
        self.target: dict[str, Any] | None = None
        self.commands: list[str] = []
        self.art_stage = "pending"
        self.threads: list[threading.Thread] = []
        self.command_sock: socket.socket | None = None
        self.discovery_sock: socket.socket | None = None
        self.announce_sock: socket.socket | None = None
        self.data_sock: socket.socket | None = None
        self.control_sock: socket.socket | None = None
        self.device_id = str(uuid.uuid4())
        self.command_port = 0

    def start(self) -> None:
        self.command_sock = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
        self.command_sock.bind((self.bind_host, 0))
        self.command_sock.settimeout(0.5)
        self.command_port = self.command_sock.getsockname()[1]

        self.discovery_sock = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
        self.discovery_sock.setsockopt(socket.SOL_SOCKET, socket.SO_REUSEADDR, 1)
        self.discovery_sock.bind((self.bind_host, self.discovery_port))
        self.discovery_sock.settimeout(0.5)

        self.announce_sock = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
        self.announce_sock.setsockopt(socket.SOL_SOCKET, socket.SO_BROADCAST, 1)

        self.data_sock = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)

        self.threads = [
            threading.Thread(target=self._announce_loop, daemon=True),
            threading.Thread(target=self._receiver_loop, daemon=True),
            threading.Thread(target=self._command_loop, daemon=True),
            threading.Thread(target=self._state_loop, daemon=True),
        ]
        if self.control_port:
            self.control_sock = open_control_socket(self.bind_host, self.control_port)
            if self.control_sock is not None:
                ack = build_control_ack(
                    "sender",
                    self.device_id,
                    self.name,
                    self.device_type,
                    self.os_version,
                    self.command_port,
                    ["playbackSpeed", "chunkedArt"],
                )
                self.threads.append(
                    threading.Thread(
                        target=control_responder_loop,
                        args=(self.control_sock, self.stop_event, ack),
                        daemon=True,
                    )
                )
        for thread in self.threads:
            thread.start()

    def stop(self) -> None:
        self.stop_event.set()
        for sock in (
            self.command_sock,
            self.discovery_sock,
            self.announce_sock,
            self.data_sock,
            self.control_sock,
        ):
            if sock is not None:
                try:
                    sock.close()
                except OSError:
                    pass
        for thread in self.threads:
            thread.join(timeout=2)

    def _announce_loop(self) -> None:
        assert self.announce_sock is not None
        message = (
            f"{SENDER_PREFIX}:{self.name}:{self.command_port}:"
            f"{self.device_type}:{self.os_version}"
        ).encode("utf-8")
        while not self.stop_event.is_set():
            try:
                self.announce_sock.sendto(
                    message, (self.announce_host, self.sender_discovery_port)
                )
            except OSError:
                if self.stop_event.is_set():
                    return
            self.stop_event.wait(self.announce_interval)

    def _receiver_loop(self) -> None:
        assert self.discovery_sock is not None
        while not self.stop_event.is_set():
            try:
                raw, addr = self.discovery_sock.recvfrom(65535)
            except socket.timeout:
                continue
            except OSError:
                return
            text = raw.decode("utf-8", errors="replace")
            try:
                parsed = parse_announce(text, RECEIVER_PREFIX)
            except ParseError:
                continue
            info = {
                "ip": addr[0],
                "dataPort": parsed["port"],
                "name": parsed["name"],
                "lastSeen": time.monotonic(),
            }
            with self.condition:
                self.receivers[addr[0]] = info
                self.condition.notify_all()

    def _command_loop(self) -> None:
        assert self.command_sock is not None
        while not self.stop_event.is_set():
            try:
                raw, addr = self.command_sock.recvfrom(65535)
            except socket.timeout:
                continue
            except OSError:
                return
            text = raw.decode("utf-8", errors="replace")
            try:
                command = parse_command(text)
            except ParseError as exc:
                print(f"sender: bad command from {addr[0]}: {exc.code}")
                continue

            if command.get("ignored"):
                continue

            name = command["name"]
            if name == "CONNECT_REQUEST":
                with self.condition:
                    receiver = self.receivers.get(addr[0])
                    if receiver is None and self.receivers:
                        receiver = next(iter(self.receivers.values()))
                    if receiver is not None:
                        self.target = dict(receiver)
                        self.art_stage = "pending"
                        self.condition.notify_all()
                self.send_state()
            elif name == "DISCONNECT_REQUEST":
                with self.condition:
                    receiver = self.receivers.get(addr[0])
                    if receiver is None and self.target is not None:
                        receiver = dict(self.target)
                    self.target = None
                    self.condition.notify_all()
                if receiver is not None and self.data_sock is not None:
                    self.data_sock.sendto(
                        json_bytes({"command": "DISCONNECT"}),
                        (receiver["ip"], receiver["dataPort"]),
                    )
            with self.condition:
                self.commands.append(text)
                self.condition.notify_all()
            if self.on_command:
                self.on_command(text)

    def _state_loop(self) -> None:
        while not self.stop_event.is_set():
            self.send_state()
            self.stop_event.wait(self.state_interval)

    def _build_state(self) -> dict[str, Any]:
        state = dict(self.state_template)
        state["commandPort"] = self.command_port
        state["deviceName"] = self.name
        state["deviceType"] = self.device_type
        state["osVersion"] = self.os_version
        state.pop("albumArt", None)
        return state

    def send_state(self) -> bool:
        with self.send_lock:
            with self.condition:
                target = dict(self.target) if self.target else None
            if target is None or self.data_sock is None:
                return False

            state = self._build_state()
            if self.art is not None and self.art_stage == "pending":
                chunks = split_chunks(self.art, self.chunk_size)
                count = len(chunks)
                order = list(range(count))
                if isinstance(self.chunk_order, list) and sorted(self.chunk_order) == order:
                    order = self.chunk_order
                elif self.chunk_order == "reverse":
                    order.reverse()
                transfer_id = str(uuid.uuid4())
                print(f"sender: sending {count} artwork chunk(s)")
                for index in order:
                    packet = dict(state)
                    packet["albumArtTransferId"] = transfer_id
                    packet["albumArtChunkIndex"] = index
                    packet["albumArtChunkCount"] = count
                    packet["albumArtChunk"] = chunks[index]
                    self.data_sock.sendto(
                        json_bytes(packet), (target["ip"], target["dataPort"])
                    )
                    time.sleep(0.01)
                self.art_stage = "chunked"
            elif self.art is None and self.art_stage == "pending":
                state["albumArt"] = ""
                self.art_stage = "chunked"

            self.data_sock.sendto(json_bytes(state), (target["ip"], target["dataPort"]))
            return True

    def wait_for_receiver(self, timeout: float = 5.0) -> dict[str, Any] | None:
        deadline = time.monotonic() + timeout
        with self.condition:
            while time.monotonic() < deadline:
                if self.receivers:
                    return next(iter(self.receivers.values()))
                self.condition.wait(deadline - time.monotonic())
        return None

    def wait_for_command(self, command: str, timeout: float = 5.0) -> bool:
        deadline = time.monotonic() + timeout
        with self.condition:
            while time.monotonic() < deadline:
                if command in self.commands:
                    return True
                self.condition.wait(deadline - time.monotonic())
        return False


# ---------------------------------------------------------------------------
# CLI commands
# ---------------------------------------------------------------------------


def cmd_loopback(args: argparse.Namespace) -> int:
    discovery_port = find_free_udp_port()
    sender_discovery_port = find_free_udp_port()
    while sender_discovery_port == discovery_port:
        sender_discovery_port = find_free_udp_port()

    state_template = {
        "title": "夜曲",
        "artist": "周杰伦",
        "album": "十一月的萧邦",
        "isPlaying": True,
        "position": 61234,
        "duration": 226000,
    }

    receiver: ReceiverNode | None = None
    sender: SenderNode | None = None
    receiver_control_port = find_free_udp_port()
    sender_control_port = find_free_udp_port()
    while sender_control_port == receiver_control_port:
        sender_control_port = find_free_udp_port()
    try:
        receiver = ReceiverNode(
            name="Loopback-PC",
            discovery_port=discovery_port,
            sender_discovery_port=sender_discovery_port,
            announce_interval=0.1,
            control_port=receiver_control_port,
        )
        sender = SenderNode(
            name="Loopback-Phone",
            device_type="Phone",
            os_version="Android 15",
            discovery_port=discovery_port,
            sender_discovery_port=sender_discovery_port,
            announce_interval=0.1,
            state_interval=0.1,
            state_template=state_template,
            art=PNG_1X1,
            chunk_size=32,
            chunk_order=[2, 0, 1],
            control_port=sender_control_port,
        )
        receiver.start()
        sender.start()

        print(f"loopback: discovery={discovery_port} sender={sender_discovery_port}")

        receiver_control = request_control_ack(
            "127.0.0.1", receiver_control_port, timeout=args.timeout
        )
        assert receiver_control is not None, "receiver did not answer HELLO"
        assert receiver_control[0]["role"] == "receiver", "receiver role mismatch"
        assert receiver_control[0]["port"] == receiver.data_port, "receiver data port mismatch"
        sender_control = request_control_ack(
            "127.0.0.1", sender_control_port, timeout=args.timeout
        )
        assert sender_control is not None, "sender did not answer HELLO"
        assert sender_control[0]["role"] == "sender", "sender role mismatch"
        assert sender_control[0]["port"] == sender.command_port, "sender command port mismatch"
        print("loopback: control handshake answered")

        seen = receiver.wait_for_sender(args.timeout)
        assert seen is not None, "receiver did not discover the sender"
        print(f"loopback: receiver discovered sender {seen['name']}")

        receiver_seen = sender.wait_for_receiver(args.timeout)
        assert receiver_seen is not None, "sender did not discover the receiver"
        print(f"loopback: sender discovered receiver {receiver_seen['name']}")

        assert receiver.send_command("CONNECT_REQUEST"), "no active sender"
        state = receiver.wait_for_state(
            lambda item: item.get("title") == "夜曲", args.timeout
        )
        assert state is not None, "receiver did not receive media state"
        print("loopback: media state received")

        assert receiver.wait_for_art(PNG_1X1, args.timeout), "artwork was not reassembled"
        print("loopback: out-of-order artwork chunks reassembled")

        receiver.send_command("NEXT")
        receiver.send_command("SEEK:1234")
        assert sender.wait_for_command("NEXT", args.timeout), "NEXT was not delivered"
        assert sender.wait_for_command("SEEK:1234", args.timeout), "SEEK was not delivered"
        print("loopback: commands delivered")

        receiver.send_command("DISCONNECT_REQUEST")
        assert receiver.wait_for_disconnect(args.timeout), "disconnect was not received"
        print("loopback: disconnect notification received")

        print("Loopback conformance: OK")
        return 0
    finally:
        if sender is not None:
            sender.stop()
        if receiver is not None:
            receiver.stop()


def cmd_fake_receiver(args: argparse.Namespace) -> int:
    receiver = ReceiverNode(
        name=args.name,
        discovery_port=args.discovery_port,
        sender_discovery_port=args.sender_discovery_port,
        bind_host=args.bind,
        announce_host=args.announce_host,
        announce_interval=args.interval,
        control_port=args.control_port or None,
        device_id=args.device_id or None,
    )
    commands_to_send = list(args.send)
    sent_commands = False
    seen_senders: set[str] = set()
    connect_attempts = 0

    def on_state(state: dict[str, Any]) -> None:
        nonlocal sent_commands
        if state.get("disconnect"):
            print("fake-receiver: disconnect")
            return
        art = receiver.last_art
        print(
            "fake-receiver: state "
            f"{state.get('title')!r} / {state.get('artist')!r} "
            f"playing={state.get('isPlaying')} "
            f"pos={state.get('position')}ms art={'yes' if art else 'no'}"
        )
        if commands_to_send and not sent_commands:
            sent_commands = True
            for command in commands_to_send:
                if receiver.send_command(command):
                    print(f"fake-receiver: sent {command}")

    def on_sender(info: dict[str, Any]) -> None:
        nonlocal connect_attempts
        if info["ip"] not in seen_senders:
            seen_senders.add(info["ip"])
            print(
                f"fake-receiver: discovered {info['name']} at {info['ip']}:"
                f"{info['commandPort']} ({info['deviceType']}, {info['osVersion']})"
            )
        # The sender may not have processed our announcement yet, so retry on
        # each announcement until state arrives. Real receivers send the
        # request once; this makes the test endpoint race-free.
        if args.connect == "auto" and receiver.last_state is None:
            if receiver.send_command("CONNECT_REQUEST"):
                connect_attempts += 1
                if connect_attempts == 1:
                    print("fake-receiver: sent CONNECT_REQUEST")

    receiver.on_state = on_state
    receiver.on_sender = on_sender
    receiver.start()
    print(
        f"fake-receiver: name={args.name} discovery={args.discovery_port} "
        f"senderDiscovery={args.sender_discovery_port} dataPort={receiver.data_port} "
        f"controlPort={args.control_port}"
    )
    print("fake-receiver: waiting for sender announcements (Ctrl+C to stop)")

    try:
        deadline = time.monotonic() + args.duration if args.duration > 0 else None
        while deadline is None or time.monotonic() < deadline:
            time.sleep(0.2)
    except KeyboardInterrupt:
        pass
    finally:
        receiver.stop()
    return 0


def cmd_fake_sender(args: argparse.Namespace) -> int:
    state_template = {
        "title": args.title,
        "artist": args.artist,
        "album": args.album,
        "isPlaying": True,
        "position": 12345,
        "duration": 180000,
    }
    art = None if args.no_art else PNG_1X1
    sender = SenderNode(
        name=args.name,
        device_type=args.device_type,
        os_version=args.os_version,
        discovery_port=args.discovery_port,
        sender_discovery_port=args.sender_discovery_port,
        bind_host=args.bind,
        announce_host=args.announce_host,
        announce_interval=args.interval,
        state_interval=args.state_interval,
        state_template=state_template,
        art=art,
        chunk_size=args.chunk_size,
        on_command=lambda command: print(f"fake-sender: command {command!r}"),
        control_port=args.control_port or None,
    )
    sender.start()
    print(
        f"fake-sender: name={args.name} commandPort={sender.command_port} "
        f"controlPort={args.control_port} "
        f"announcing to {args.announce_host}:{args.sender_discovery_port}"
    )
    print("fake-sender: waiting for a receiver (Ctrl+C to stop)")

    try:
        deadline = time.monotonic() + args.duration if args.duration > 0 else None
        while deadline is None or time.monotonic() < deadline:
            time.sleep(0.2)
    except KeyboardInterrupt:
        pass
    finally:
        sender.stop()
    return 0


def cmd_probe_control(args: argparse.Namespace) -> int:
    payload = json_bytes({"type": "HELLO", "v": 1})
    sock = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
    sock.settimeout(args.timeout)
    try:
        for attempt in range(1, args.attempts + 1):
            try:
                sock.sendto(payload, (args.host, args.port))
                raw, addr = sock.recvfrom(65535)
            except socket.timeout:
                print(f"probe-control: attempt {attempt} timed out")
                continue
            except OSError as exc:
                # Windows reports ICMP port-unreachable as WSAECONNRESET; a peer
                # may still be finishing startup, so retry.
                if isinstance(exc, ConnectionResetError) or getattr(exc, "winerror", None) == 10054:
                    print(f"probe-control: attempt {attempt} port unreachable")
                    continue
                print(f"probe-control: {exc}")
                return 1

            try:
                parsed = parse_control(json.loads(raw.decode("utf-8")))
            except (UnicodeDecodeError, json.JSONDecodeError, ParseError) as exc:
                print(f"probe-control: invalid response: {exc}")
                continue

            print(
                json.dumps(
                    {"from": f"{addr[0]}:{addr[1]}", **parsed},
                    ensure_ascii=False,
                )
            )
            return 0
    finally:
        sock.close()

    print("probe-control: no valid HELLO_ACK")
    return 1


def build_parser() -> argparse.ArgumentParser:
    parser = argparse.ArgumentParser(
        description="CarpeCast protocol v1 conformance kit"
    )
    sub = parser.add_subparsers(dest="command", required=True)

    check = sub.add_parser("check", help="validate schemas and golden vectors")
    check.add_argument("--vectors", type=Path, default=VECTOR_DIR)
    check.add_argument("--quiet", action="store_true")
    check.set_defaults(func=cmd_check)

    loopback = sub.add_parser("loopback", help="run reference receiver and sender")
    loopback.add_argument("--timeout", type=float, default=8.0)
    loopback.set_defaults(func=cmd_loopback)

    probe = sub.add_parser(
        "probe-control", help="send HELLO to a real peer on UDP 5004"
    )
    probe.add_argument("host")
    probe.add_argument("--port", type=int, default=5004)
    probe.add_argument("--timeout", type=float, default=2.0)
    probe.add_argument("--attempts", type=int, default=3)
    probe.set_defaults(func=cmd_probe_control)

    fake_receiver = sub.add_parser("fake-receiver", help="simulate a Windows receiver")
    fake_receiver.add_argument("--name", default="Protocol-Test-PC")
    fake_receiver.add_argument("--discovery-port", type=int, default=5001)
    fake_receiver.add_argument("--sender-discovery-port", type=int, default=5003)
    fake_receiver.add_argument("--bind", default="0.0.0.0")
    fake_receiver.add_argument("--announce-host", default="255.255.255.255")
    fake_receiver.add_argument("--interval", type=float, default=2.0)
    fake_receiver.add_argument(
        "--control-port",
        type=int,
        default=CONTROL_PORT,
        help="UDP port for the HELLO handshake; 0 disables it",
    )
    fake_receiver.add_argument(
        "--device-id",
        default="",
        help="Stable deviceId returned in HELLO_ACK (default: random)",
    )
    fake_receiver.add_argument("--connect", choices=["auto", "none"], default="auto")
    fake_receiver.add_argument(
        "--send",
        action="append",
        default=[],
        help="command to send after the first state (repeatable)",
    )
    fake_receiver.add_argument("--duration", type=float, default=0)
    fake_receiver.set_defaults(func=cmd_fake_receiver)

    fake_sender = sub.add_parser("fake-sender", help="simulate an Android/macOS sender")
    fake_sender.add_argument("--name", default="Protocol-Test-Phone")
    fake_sender.add_argument("--device-type", default="Phone")
    fake_sender.add_argument("--os-version", default="Android 15")
    fake_sender.add_argument("--discovery-port", type=int, default=5001)
    fake_sender.add_argument("--sender-discovery-port", type=int, default=5003)
    fake_sender.add_argument("--bind", default="0.0.0.0")
    fake_sender.add_argument("--announce-host", default="255.255.255.255")
    fake_sender.add_argument("--interval", type=float, default=1.0)
    fake_sender.add_argument(
        "--control-port",
        type=int,
        default=CONTROL_PORT,
        help="UDP port for the HELLO handshake; 0 disables it",
    )
    fake_sender.add_argument("--state-interval", type=float, default=1.0)
    fake_sender.add_argument("--chunk-size", type=int, default=1000)
    fake_sender.add_argument("--no-art", action="store_true")
    fake_sender.add_argument("--title", default="Protocol Test Track")
    fake_sender.add_argument("--artist", default="CarpeCast")
    fake_sender.add_argument("--album", default="Conformance")
    fake_sender.add_argument("--duration", type=float, default=0)
    fake_sender.set_defaults(func=cmd_fake_sender)

    return parser


def main(argv: list[str] | None = None) -> int:
    if hasattr(sys.stdout, "reconfigure"):
        sys.stdout.reconfigure(line_buffering=True)
    parser = build_parser()
    args = parser.parse_args(argv)
    return args.func(args)


if __name__ == "__main__":
    sys.exit(main())
