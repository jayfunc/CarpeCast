English | [简体中文](README.zh-CN.md)

<p align="center">
  <img src="Windows/Assets/StoreLogo.scale-200.png" alt="CarpeCast logo" width="128">
</p>

<h1 align="center">CarpeCast 拾音</h1>

<p align="center">
  <strong>Documentation:</strong> <a href="https://carpecast.github.io/">https://carpecast.github.io/</a>
</p>

CarpeCast is a local-network application suite that syncs media playback from an Android or macOS device to Windows. The Windows app displays the currently playing track and its progress, and can remotely play, pause, skip to the previous track, or skip to the next track on the sender device.

## Download

- **Windows**: [GitHub Releases](https://github.com/jayfunc/CarpeCast/releases) | [Microsoft Store](https://apps.microsoft.com/detail/9PNM741WNTGZ)
- **Android**: [GitHub Releases](https://github.com/jayfunc/CarpeCast/releases)
- **Mac (Experimental)**: [GitHub Releases](https://github.com/jayfunc/CarpeCast/releases)

## Features

- Automatically discovers Windows receivers on the same local network
- Syncs title, artist, album, playback state, and progress
- Controls Android and macOS media sessions from Windows: play/pause, previous, and next
- Supports Windows System Media Transport Controls (SMTC)
- Windows app minimizes to the system tray to run quietly in the background
- Lets Android users choose which media applications may be synced
- Provides device name, port, theme, and language settings on both platforms

## How It Works

1. The Windows receiver broadcasts its details over UDP every two seconds.
2. After discovering a receiver, the Android or macOS sender reads media sessions and sends playback state to it.
3. Windows displays the state and sends user playback commands back to the sender over UDP.

All traffic stays on the local network; no cloud service is required.

## Getting Started

1. Connect the Android device and Windows PC to the same local network.
2. Start CarpeCast on Windows and leave it running.
3. Install and open CarpeCast on Android.
4. Follow the prompt to grant CarpeCast **Notification access** in Android system settings.
5. Select the discovered PC in the Android app's **Devices** page. Start playing media to see and control it from Windows.

If the devices are not discovered, make sure their discovery ports match and that Windows Firewall allows CarpeCast to use private networks.

## Default Ports

| Purpose | Default port | Description |
| --- | ---: | --- |
| Receiver discovery | UDP 5001 | Windows broadcasts its receiver details; senders listen |
| Sender presence | UDP 5003 | Senders broadcast their command port; Windows listens |
| Media state | Dynamic | Sent to the receiver data port announced by Windows |
| Playback commands | Dynamic | Sent to the sender command port announced by the sender |

Windows, Android, and macOS can change both discovery ports. Keep the receiver and sender discovery ports aligned on both devices. The data and command ports are allocated per session and announced on the wire; they are not fixed.

## Development and Build

### Android

**Requirements:** Android Studio (or Gradle 9.5, AGP 9.1), JDK 17, and Android SDK 37. The app supports Android 8.0 (API 26) and later.

Open the `Android` directory in Android Studio to run or build the app. To build from the command line:

```powershell
cd Android
gradle assembleDebug
```

The debug APK is written to `Android\app\build\outputs\apk\debug\app-debug.apk`.

### Windows

**Requirements:** Windows 10 version 1809 or later, .NET 10 SDK, and Visual Studio 2022 with the Windows App SDK workload.

Open `Windows\CarpeCast.slnx` in Visual Studio to run the app, or use:

```powershell
dotnet build Windows\CarpeCast.csproj
dotnet run --project Windows\CarpeCast.csproj
```

### Mac (Experimental)

**Requirements:** GitHub account (for cloud building) or a local macOS environment with `swiftc` and Python 3.

The Mac sender includes a complete graphical user interface (GUI) with persistent settings and uses a **Dual-Engine capture strategy**. This ensures media data is reliably captured and synced to Windows, even when focus is stolen by virtual machines like Parallels Desktop:
1. **Low-Level Engine (`MediaRemote` API)**: A Swift helper binary globally captures track information from any active player (e.g., Chrome, standard media apps).
2. **Direct Engine (`AppleScript` Automation)**: If the OS focus is occupied by a VM, the Python main process automatically falls back to AppleScript to communicate directly with `Apple Music` or `Spotify`, force-extracting the current track and precise millisecond timeline.

You can download the pre-built `CarpeCast-Mac.zip` from the [Releases](https://github.com/jayfunc/CarpeCast/releases) page and extract it to get `CarpeCast.app`.

**To build the application yourself via Cloud CI:**
1. Push the `Mac` directory and the `.github` workflows to your GitHub repository.
2. GitHub Actions will automatically compile the Swift helper using `swiftc` and use `pyinstaller` to package the Python GUI and official Logo into a native macOS `.app` bundle.
3. Download the `CarpeCast-Mac.zip` artifact from the **Actions** tab.

*Note:*
* The Mac sender will automatically discover Windows receivers on your local network via UDP port 5001.
* If the AppleScript fallback engine is triggered, macOS will prompt for automation permissions. Ensure you allow `CarpeCast` to control Music/Spotify in "System Settings -> Privacy & Security -> Automation".
* On the first launch, you may need to allow the unsigned app to run via "Privacy & Security".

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

The protocol workflow runs the shared kit, Windows xUnit, and Android JUnit on
Ubuntu; the macOS workflow runs the Swift runner before building the app.

## Project Layout

```text
Android/    Android sender: discovers receivers, reads media sessions, and handles remote commands
Mac/        macOS sender (Experimental): Python (Tkinter) + Swift dual-engine global media capture
Windows/    WinUI 3 receiver: displays media state and sends playback commands
shared/     Cross-platform wire protocol spec, schemas, and golden vectors
tools/      Developer tooling, including the protocol conformance kit
```

## Releasing

Commits and pull requests run checks only: protocol conformance, Android unit tests, and the macOS build. Installers are built only for tags.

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
- Avoid port conflicts with other applications. When changing a port, update the corresponding setting on the other device.

## License

CarpeCast is licensed under the [GNU General Public License v3.0](LICENSE).
