# Protocol conformance kit

An executable check of [`shared/protocol/v1.md`](../../shared/protocol/v1.md).
It uses only the Python standard library (3.8+).

```powershell
# On Windows the launcher may be py -3 instead of python
python tools/protocol-conformance/conformance.py check
python tools/protocol-conformance/conformance.py loopback
```

## `check`

Validates every file in `shared/protocol/vectors/`:

- Discovery strings are parsed as exactly five colon-separated fields.
- Media-state packets match the JSON schema, including artwork and chunk rules.
- Chunk sequences are reassembled by index, tolerate out-of-order and duplicate
  chunks, and enforce the 1000-chunk cap.
- Commands are parsed case-sensitively; unknown commands are ignored.
- Every vector's expected valid/error result is asserted.

The checker also asserts that the schemas' required fields and command enum
match the codec, so the documentation and executable contract cannot drift
silently. Use `--quiet` for failures only.

## `loopback`

Starts a reference receiver and sender on loopback ports and verifies:

1. Both sides discover each other.
2. Both answer the control `HELLO` on their control ports.
3. `CONNECT_REQUEST` starts the state stream.
4. Artwork is split into out-of-order chunks and reassembled.
5. `NEXT` and `SEEK:1234` reach the sender.
6. `DISCONNECT_REQUEST` produces the JSON disconnect notification.

This is the CI self-test. It tests the kit, not the native apps.

## Probe the control handshake

Every app now answers `HELLO` on UDP 5004. Probe a running peer directly:

```powershell
python tools/protocol-conformance/conformance.py probe-control 192.168.1.100
```

A valid response reports role, deviceId, name, and the peer's dynamic data or
command port. This is the same handshake the apps' **Add by IP** dialogs use:
the Android and macOS senders look for a `receiver`, and the Windows receiver
looks for a `sender`.

## Test a real app

The fake endpoints speak the same protocol as the kit and answer the control
`HELLO` on UDP 5004, so they can also test the manual-IP flow. Use
`--control-port 0` to disable the responder or a different port to avoid a
conflict with a running app. They are useful when changing `NetworkService.kt` /
`NetworkService.cs` / `NetworkManager.swift`.

### Fake sender → real Windows receiver

```powershell
python tools/protocol-conformance/conformance.py fake-sender
```

Then start the Windows app, wait for `Protocol-Test-Phone` to appear, and
connect. The sender announces on UDP 5003, listens on 5001, sends state every
second, and logs commands from Windows. Use `--no-art` to test the "clear
artwork" path, or `--chunk-size 32` to force several artwork chunks.

### Fake receiver → real Android/macOS sender

```powershell
python tools/protocol-conformance/conformance.py fake-receiver --send NEXT
```

Start the sender app and select the discovered `Protocol-Test-PC`. The fake
receiver auto-connects, prints every state, and sends `NEXT` after the first
state. Use `--send` repeatedly for more commands:

```powershell
python tools/protocol-conformance/conformance.py fake-receiver `
  --send TOGGLE_PLAY --send "SEEK:30000"
```

### Local vs LAN

- On one machine, add `--announce-host 127.0.0.1` to both endpoints.
- On a LAN, the defaults broadcast to `255.255.255.255`.
- Ports default to 5001/5003. If the app uses different discovery ports, pass
  `--discovery-port` and `--sender-discovery-port`.
- Windows Firewall must allow inbound UDP 5001/5003 for the app under test.
- The fake receiver's data port and the fake sender's command port are
  dynamically allocated and announced, matching the real protocol.

## Limitations

- Windows consumes the vectors through `Windows/CarpeCast.Protocol.Tests`
  (`dotnet test Windows/CarpeCast.Protocol.Tests/CarpeCast.Protocol.Tests.csproj`).
- Android consumes them through `Android/app/src/test` (`cd Android` then
  `gradle :app:testDebugUnitTest`); the protocol workflow runs this on Ubuntu
  without an emulator.
- macOS consumes them through `Mac/ProtocolTests`
  (`bash Mac/run-protocol-tests.sh`); the macOS workflow runs this before
  building the app.
- The fake endpoints are not a security boundary. They are for trusted local
  testing only, like the protocol itself.
- Broadcast behavior depends on the host's network interfaces. If discovery
  fails on a multi-homed machine, use `--announce-host` explicitly or configure
  the app to dial the fake endpoint's address.
