[English](README.md) | 简体中文

<p align="center">
  <img src="Windows/Assets/CarpeCast-logo.png" alt="CarpeCast logo" width="128">
</p>

<h1 align="center">CarpeCast 拾音</h1>

<p align="center">
  <strong>项目文档:</strong> <a href="https://carpecast.github.io/">https://carpecast.github.io/</a>
</p>

CarpeCast 拾音 是一个在局域网内将 Android 或 macOS 设备的媒体播放状态同步到 Windows 的应用。Windows 端显示正在播放的歌曲和进度，并可远程控制发送端上的播放、暂停、上一首和下一首。

## 下载

- **Windows**: [GitHub Releases](https://github.com/jayfunc/CarpeCast/releases) | [Microsoft Store](https://apps.microsoft.com/detail/9PNM741WNTGZ)
- **Android**: [GitHub Releases](https://github.com/jayfunc/CarpeCast/releases)
- **Mac (实验性，需 macOS 26 及以上)**: [GitHub Releases](https://github.com/jayfunc/CarpeCast/releases)

## 功能

- 自动发现同一局域网中的 Windows 接收端
- 同步标题、艺术家、专辑、播放状态和进度
- 在 Windows 端控制 Android 和 macOS 媒体会话：播放/暂停、上一首、下一首
- 支持从 Windows 系统媒体传输控制（SMTC）操作播放控制
- Windows 端支持最小化至系统托盘，后台静默运行
- Android 端可选择允许同步的媒体应用
- 两端均支持设备名称、端口、主题和语言等设置
- 广播发现被网络阻断时，可通过 IP 手动连接（UDP 5004 握手）

## 工作方式

1. Windows 端每两秒通过 UDP 广播自身信息。
2. Android 或 macOS 发送端发现接收端后，读取媒体会话并发送播放状态。
3. Windows 端接收并展示媒体状态；用户的控制操作再通过 UDP 发回发送端。
4. 广播发现不可用时，任一应用都可以通过 IP 连接对方；UDP 5004 的 `HELLO`/`HELLO_ACK` 握手会返回角色、稳定设备 ID 和动态端口。

所有通信仅在本地网络中进行，不依赖云服务。

## 使用

1. 将 Android 设备和 Windows 电脑连接到同一局域网。
2. 启动 Windows 端 CarpeCast，保持其处于运行状态。
3. 在 Android 端安装并打开 CarpeCast。
4. 按提示前往系统设置，为 CarpeCast 开启**通知访问权限**。
5. 在 Android 应用的“设备”页面选择发现的电脑；开始播放媒体后，Windows 端即可显示状态并控制播放。

如果电脑未被发现（例如 Wi-Fi 或 VLAN 拦截了广播），在 Android 的**设备 → 手动添加电脑**中输入电脑 IP。Windows 端也可以用同样方式手动添加发送端。若仍无法发现，请确认两端发现端口一致，并允许 Windows 防火墙放行 CarpeCast 在专用网络上的 UDP 5001、5003、5004 入站。

## 默认端口

| 用途 | 默认端口 | 说明 |
| --- | ---: | --- |
| 接收端发现 | UDP 5001 | Windows 广播接收端信息，发送端监听 |
| 发送端存在 | UDP 5003 | 发送端广播命令端口，Windows 监听 |
| 媒体状态 | 动态分配 | 发送端发往 Windows 广播的接收端数据端口 |
| 播放控制 | 动态分配 | Windows 发往发送端广播的命令端口 |
| 手动连接 | UDP 5004 | Add by IP 与设备身份使用的 `HELLO`/`HELLO_ACK` 握手 |

Windows、Android、macOS 都可在设置中修改两个发现端口；请让两端的接收端发现端口和发送端发现端口分别保持一致。数据端口和命令端口按会话动态分配并通过报文告知，不是固定端口。

## 开发与构建

### Android

**要求：** Android Studio（或 Gradle 9.5、AGP 9.1）、JDK 17，以及 Android SDK 37。应用最低支持 Android 8.0（API 26）。

在 Android Studio 中打开 `Android` 目录后即可运行或构建。命令行构建：

```powershell
cd Android
gradle assembleDebug
```

调试 APK 位于 `Android\app\build\outputs\apk\debug\CarpeCast-v<version>-debug.apk`。

### Windows

**要求：** Windows 10 1809 或更高版本、.NET 10 SDK，以及安装了 Windows App SDK 工作负载的 Visual Studio 2022。

使用 Visual Studio 打开 `Windows\CarpeCast.slnx` 并运行打包后的应用，或构建开发包：

```powershell
dotnet build Windows\CarpeCast.csproj -p:Platform=x64 -p:AppxPackage=true -p:AppxBundle=Never -p:AppxSymbolPackageEnabled=false
```

安装生成的 `Windows\AppPackages\CarpeCast_*_Test\CarpeCast_*.msix`，或使用 Visual Studio 的部署操作。应用使用包身份保存设置，因此不支持直接运行未打包的 exe。

### Mac (实验性，需 macOS 26 及以上)

**要求：** macOS 26（Tahoe）及以上，并安装 Xcode 26 Command Line Tools（macOS 26 SDK），或使用 GitHub Actions 的 macOS runner；生成 App 图标需要 Python 3 与 Pillow。

macOS 发送端是 SwiftUI 应用，支持设置持久化、菜单栏图标和手动 IP 连接。它通过 `MediaRemote` 读取全局媒体状态，并在需要时回退到 `AppleScript` 控制 Apple Music 或 Spotify。

可从 [Releases](https://github.com/jayfunc/CarpeCast/releases) 页面下载 `CarpeCast-Mac-vX.Y.Z.zip`，解压即可得到 `CarpeCast.app`。

**本地构建：**

```bash
cd Mac
python3 -c "from PIL import Image; Image.open('../Windows/Assets/CarpeCast-logo.png').resize((512,512)).save('AppIcon.icns')"
bash build.sh
cp AppIcon.icns build/CarpeCast.app/Contents/Resources/
```

**macOS Checks** 工作流会在 Mac 改动时运行 Swift 协议测试并执行同样的构建，还会上传可运行的 `CarpeCast-Mac-<sha>.zip` 产物用于手动测试；打 tag 时会把 App 打包为 zip 发布。产物为临时签名，若被 Gatekeeper 拦截，请右键应用选择“打开”，或执行 `xattr -dr com.apple.quarantine CarpeCast.app`。

*注意事项：*
* Mac 发送端通过 UDP 5001 发现 Windows 接收端；广播被阻断时使用 **Add by IP**（UDP 5004）。
* 触发 AppleScript 回退时，macOS 会请求自动化权限，请在“系统设置 -> 隐私与安全性 -> 自动化”中允许 `CarpeCast` 控制 Music/Spotify。
* 初次运行可能需要在“隐私与安全性”中允许未签名的应用运行。

### 协议一致性测试

三端共用的线协议规范位于 `shared/protocol`，黄金报文由统一的跨语言工具校验，并可被各平台测试复用：

```powershell
python tools/protocol-conformance/conformance.py check
python tools/protocol-conformance/conformance.py loopback
dotnet test Windows\CarpeCast.Protocol.Tests\CarpeCast.Protocol.Tests.csproj
cd Android; gradle :app:testDebugUnitTest
# macOS 测试 runner（由 macOS 工作流执行）
bash Mac/run-protocol-tests.sh
```

提交检查按平台拆分：**Protocol Conformance** 跑共享校验，**Windows Checks** 跑 xUnit 并编译应用，**Android Checks** 跑 JUnit 并构建 debug APK，**macOS Checks** 跑 Swift runner 并构建应用；`v*` tag 触发 Release 工作流。

## 项目结构

```text
Android/    Android 发送端，负责发现设备、读取媒体会话并执行远程命令
Mac/        macOS 发送端 (实验性)，SwiftUI 应用，通过 MediaRemote/AppleScript 抓取媒体状态
Windows/    WinUI 3 接收端，负责显示媒体状态并发送播放控制命令
shared/     跨平台线协议规范、Schema 与黄金报文
tools/      开发工具，包括协议一致性测试
```

## 发布

提交与 PR 只跑检查：共享协议一致性，以及 Windows、Android、macOS 三端平台检查；安装包只在打 tag 时构建。

1. 同步更新三处版本号：`Android/app/build.gradle.kts` 的 `appVersionName`、`Mac/CarpeCast-Swift/Info.plist` 的 `CFBundleShortVersionString`、`Windows/Package.appxmanifest` 的 `Identity Version`，提交。
2. 推送与版本一致的 tag（如 `vX.Y.Z`）。`Release` 工作流会跑完测试并发布：
   - `CarpeCast-vX.Y.Z-release.apk`（已签名）
   - `CarpeCast_X.Y.Z.0_Test_Windows.zip`（已签名 MSIX 测试包）
   - `CarpeCast-Mac-vX.Y.Z.zip`

签名通过仓库 Secrets 提供：

- Android：`ANDROID_KEYSTORE_BASE64`、`ANDROID_KEYSTORE_PASSWORD`、`ANDROID_KEY_ALIAS`、`ANDROID_KEY_PASSWORD`
- Windows：`WINDOWS_PFX_BASE64`（`Windows/CarpeCast_TemporaryKey.pfx` 的 base64），可选 `WINDOWS_PFX_PASSWORD`

Base64 编码不要换行（Windows 可用 `[Convert]::ToBase64String([IO.File]::ReadAllBytes("release.jks"))`，其他平台用 `base64 -w0 release.jks`）。本地签名 release 包时设置 `ANDROID_KEYSTORE_PATH`、`ANDROID_KEYSTORE_PASSWORD`、`ANDROID_KEY_ALIAS`、`ANDROID_KEY_PASSWORD` 即可。

## 注意事项

- Android 端必须授予通知访问权限，否则无法读取其他应用的媒体会话。
- 部分媒体应用可能不提供完整的标题、封面或播放控制能力。
- 广播发现被网络阻断时，改用 IP 手动连接（UDP 5004）。
- 避免与其他应用占用相同的 UDP 端口；修改端口后需同步更新另一端设置。

## 许可证

CarpeCast 采用 [GNU General Public License v3.0](LICENSE) 许可证。
