# CarpeCast shared protocol

This directory is the single source of truth for the wire contract between the
Windows receiver and the Android/macOS senders. It does not contain app code;
the native UIs and OS integrations stay in `Android/`, `Windows/`, and `Mac/`.

## Contents

| Path | Purpose |
| --- | --- |
| `v1.md` | Normative protocol v1 specification, including known implementation deviations |
| `schema/` | JSON Schemas for parsed announcements, media state, disconnect, and commands |
| `vectors/` | Golden packets and edge cases consumed by the conformance kit and, eventually, native unit tests |

`v1.md` is normative. The vectors are the executable form of the same contract;
if they disagree, fix one deliberately and update both.

## Why v1 records deviations

The protocol was implemented independently three times. v1 documents what ships
in CarpeCast 1.0.6, including the places where the implementations differ (for
example, macOS chunks artwork while Android sends one packet, and macOS expires
senders after 10 s while Windows uses 5 s). The deviations table in `v1.md` is
the work list for alignment; the vectors describe the target, not necessarily
today's behavior.

## Run the conformance kit

```powershell
python tools/protocol-conformance/conformance.py check
python tools/protocol-conformance/conformance.py loopback
```

- `check` validates every golden vector against the spec and schemas.
- `loopback` runs a reference receiver and sender against each other over UDP.
  It covers discovery, connection, out-of-order artwork chunks, commands, and
  disconnect.

Both commands are standard-library only and run in CI.

## Add or change a vector

1. Update `v1.md` first.
2. Add or edit the packet in `vectors/*.json`.
3. Run `check` and make the reference parser pass.
4. Update the native implementations and their tests separately.

Keep vector `id`s stable; they become test names on every platform. Use the
`notes` field for behavior that is easy to misread, such as absent vs empty
`albumArt`.

## Native integration checklist

The shared kit can test the contract, but it cannot reach into app code. The
next step for each platform is to run the same vectors from its own test suite:

- **Windows (done)**: `Windows/CarpeCast.Protocol` contains the UI-free codec,
  and `NetworkService` uses it. `Windows/CarpeCast.Protocol.Tests` consumes
  `shared/protocol/vectors/*.json` directly:

  ```powershell
  dotnet test Windows/CarpeCast.Protocol.Tests/CarpeCast.Protocol.Tests.csproj
  ```

- **Android (done)**: `Android/app/src/main/java/com/jayfunc/carpecast/Protocol.kt`
  contains the sender-side codec, and `MediaSyncService` uses it. The JUnit tests
  in `Android/app/src/test` consume the shared vectors as test resources:

  ```powershell
  cd Android
  gradle :app:testDebugUnitTest
  ```

  The protocol workflow runs the same task on Ubuntu with JDK 17 and the
  Android SDK; no emulator is required.

- **macOS (done)**: `Mac/CarpeCast-Swift/Protocol.swift` contains the
  Foundation-only codec, and `NetworkManager` uses it. `Mac/ProtocolTests`
  consumes the shared vectors; the macOS workflow runs it before building the
  app:

  ```bash
  bash Mac/run-protocol-tests.sh
  ```

  The runner is Foundation-only, so it can also be compiled with a Swift
  toolchain inside a macOS VM (for example WSM) or with Swift for Windows. The
  full app still requires macOS because it uses AppKit and MediaRemote.

Until then, use the fake endpoints in
`tools/protocol-conformance/README.md` to test the real apps end to end.
