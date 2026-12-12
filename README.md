English | [简体中文](README.zh-CN.md)

<p align="center">
  <img src="Windows/Assets/CarpeCast-logo.png" alt="CarpeCast logo" width="128">
</p>

<h1 align="center">CarpeCast 拾音</h1>

<p align="center">
  <strong>Documentation:</strong> <a href="https://carpecast.github.io/">https://carpecast.github.io/</a>
</p>

CarpeCast is a local-network application suite that syncs media playback from an Android or macOS device to Windows. The Windows app displays the currently playing track and its progress, and can remotely play, pause, skip to the previous track, or skip to the next track on the sender device.

## Download

- **Windows**: [GitHub Releases](https://github.com/jayfunc/CarpeCast/releases) | [Microsoft Store](https://apps.microsoft.com/detail/9PNM741WNTGZ)
- **Android**: [GitHub Releases](https://github.com/jayfunc/CarpeCast/releases)
- **Mac (Experimental, macOS 26+)**: [GitHub Releases](https://github.com/jayfunc/CarpeCast/releases)

## Features

- Automatically discovers Windows receivers on the same local network
- Syncs title, artist, album, playback state, and progress
- Controls Android and macOS media sessions from Windows: play/pause, previous, and next
- Supports Windows System Media Transport Controls (SMTC)
- Windows app minimizes to the system tray to run quietly in the background
- Lets Android users choose which media applications may be synced
- Provides device name, port, theme, and language settings on both platforms
- Connects by IP (UDP 5004 handshake) when broadcast discovery is blocked

## How It Works

1. The Windows receiver broadcasts its details over UDP every two seconds.
2. After discovering a receiver, the Android or macOS sender reads media sessions and sends playback state to it.
3. Windows displays the state and sends user playback commands back to the sender over UDP.
4. If broadcast discovery is blocked, either app can connect by IP; a UDP 5004 `HELLO`/`HELLO_ACK` handshake returns the peer's role, stable device ID, and dynamic port.

All traffic stays on the local network; no cloud service is required.

## Getting Started

1. Connect the Android device and Windows PC to the same local network.
2. Start CarpeCast on Windows and leave it running.
3. Install and open CarpeCast on Android.
4. Follow the prompt to grant CarpeCast **Notification access** in Android system settings.
5. Select the discovered PC in the Android app's **Devices** page. Start playing media to see and control it from Windows.

If the PC is not discovered (for example, the Wi-Fi or VLAN blocks broadcasts), open **Devices → Add by IP** on Android and enter the PC's address. The Windows app offers the same option for a sender. If discovery still fails, make sure the discovery ports match and that Windows Firewall allows CarpeCast inbound UDP 5001, 5003, and 5004 on private networks.

## Default Ports

| Purpose | Default port | Description |
| --- | ---: | --- |
| Receiver discovery | UDP 5001 | Windows broadcasts its receiver details; senders listen |
| Sender presence | UDP 5003 | Senders broadcast their command port; Windows listens |
| Media state | Dynamic | Sent to the receiver data port announced by Windows |
| Playback commands | Dynamic | Sent to the sender command port announced by the sender |
| Manual connection | UDP 5004 | `HELLO`/`HELLO_ACK` handshake used by Add by IP and device identity |

Windows, Android, and macOS can change both discovery ports. Keep the receiver and sender discovery ports aligned on both devices. The data and command ports are allocated per session and announced on the wire; they are not fixed.

## Development and Build

### Android

**Requirements:** Android Studio (or Gradle 9.5, AGP 9.1), JDK 17, and Android SDK 37. The app supports Android 8.0 (API 26) and later.

Open the `Android` directory in Android Studio to run or build the app. To build from the command line:

```powershell
cd Android
gradle assembleDebug
```

The debug APK is written to `Android\app\build\outputs\apk\debug\CarpeCast-v<version>-debug.apk`.

### Windows

**Requirements:** Windows 10 version 1809 or later, .NET 10 SDK, and Visual Studio 2022 with the Windows App SDK workload.

Open `Windows\CarpeCast.slnx` in Visual Studio and run the packaged app, or build a development package:

```powershell
dotnet build Windows\CarpeCast.csproj -p:Platform=x64 -p:AppxPackage=true -p:AppxBundle=Never -p:AppxSymbolPackageEnabled=false
```

Install the generated `Windows\AppPackages\CarpeCast_*_Test\CarpeCast_*.msix`, or use Visual Studio's Deploy action. Running the unpackaged executable is not supported because the app uses package identity for settings.

### Mac (Experimental, macOS 26+)

**Requirements:** macOS 26 (Tahoe) or later with the Xcode 26 command line tools (macOS 26 SDK), or the GitHub Actions macOS runner; Python 3 with Pillow to generate the app icon.

The macOS sender is a SwiftUI app with persistent settings, a menu bar item, and a manual IP connection. It reads global media state through `MediaRemote` and falls back to `AppleScript` for Apple Music or Spotify when direct automation is required.

You can download the pre-built `CarpeCast-Mac-vX.Y.Z.zip` from the [Releases](https://github.com/jayfunc/CarpeCast/releases) page and extract it to get `CarpeCast.app`.

**To build locally:**

```bash
cd Mac
python3 -c "from PIL import Image; Image.open('../Windows/Assets/CarpeCast-logo.png').resize((512,512)).save('AppIcon.icns')"
bash build.sh
cp AppIcon.icns build/CarpeCast.app/Contents/Resources/
```

The **macOS Checks** workflow runs the Swift protocol tests and the same build on Mac changes, and uploads a runnable `CarpeCast-Mac-<sha>.zip` artifact for manual testing. The artifact is ad-hoc signed; if Gatekeeper blocks it, right-click the app and choose **Open**, or run `xattr -dr com.apple.quarantine CarpeCast.app`. Release tags package the app as a zip.

*Note:*
* The Mac sender discovers Windows receivers on UDP 5001. If broadcasts are blocked, use **Add by IP** (UDP 5004).
* If the AppleScript fallback is triggered, macOS prompts for automation permission. Allow `CarpeCast` to control Music/Spotify in "System Settings -> Privacy & Security -> Automation".
* On the first launch, you may need to allow the unsigned app via "Privacy & Security".

### Protocol Conformance

The wire protocol is documented in `shared/protocol`. Shared golden packets are
validated by one language-neutral kit and can be consumed by each platform's
tests:

```powershell
python tools/protocol-conformance/conformance.py check
python tools/protocol-conformance/conformance.py loopback
dotnet test Windows\CarpeCast.Protocol.Tests\CarpeCast.Protocol.Tests.csproj
cd Android; gradle :app:testDebugUnitTest
# macOS runner (runs in the macOS workflow)
bash Mac/run-protocol-tests.sh
```

Commit checks are split by platform: **Protocol Conformance** runs the shared kit, **Windows Checks** runs xUnit and compiles the app, **Android Checks** runs JUnit and builds the debug APK, and **macOS Checks** runs the Swift runner and builds the app. A `v*` tag runs the Release workflow.

## Project Layout

```text
Android/    Android sender: discovers receivers, reads media sessions, and handles remote commands
Mac/        macOS sender (Experimental): SwiftUI app with MediaRemote/AppleScript capture
Windows/    WinUI 3 receiver: displays media state and sends playback commands
shared/     Cross-platform wire protocol spec, schemas, and golden vectors
tools/      Developer tooling, including the protocol conformance kit
```

## Releasing

Commits and pull requests run checks only: the shared protocol conformance kit plus the Windows, Android, and macOS platform checks. Installers are built only for tags.

1. Bump the version in `Android/app/build.gradle.kts` (`appVersionName`), `Mac/CarpeCast-Swift/Info.plist` (`CFBundleShortVersionString`), and `Windows/Package.appxmanifest` (`Identity Version`), then push the commit.
2. Push a tag `vX.Y.Z` that matches those versions. The `Release` workflow runs the tests and publishes:
   - `CarpeCast-vX.Y.Z-release.apk` (signed)
   - `CarpeCast_X.Y.Z.0_Test_Windows.zip` (signed MSIX test package)
   - `CarpeCast-Mac-vX.Y.Z.zip`

Signing comes from repository secrets:

- Android: `ANDROID_KEYSTORE_BASE64`, `ANDROID_KEYSTORE_PASSWORD`, `ANDROID_KEY_ALIAS`, `ANDROID_KEY_PASSWORD`
- Windows: `WINDOWS_PFX_BASE64` (base64 of `Windows/CarpeCast_TemporaryKey.pfx`), optionally `WINDOWS_PFX_PASSWORD`

Encode a keystore without line breaks (`[Convert]::ToBase64String([IO.File]::ReadAllBytes("release.jks"))` on Windows, or `base64 -w0 release.jks`). Locally, set `ANDROID_KEYSTORE_PATH`, `ANDROID_KEYSTORE_PASSWORD`, `ANDROID_KEY_ALIAS`, and `ANDROID_KEY_PASSWORD` to sign a release build.

## Notes

- Android notification access is required to read media sessions from other apps.
- Some media applications may not expose complete metadata, album art, or playback controls.
- If broadcast discovery is blocked by the network, connect by IP instead (UDP 5004).
- Avoid port conflicts with other applications. When changing a port, update the corresponding setting on the other device.

## License

CarpeCast is licensed under the [GNU General Public License v3.0](LICENSE).
