import SwiftUI
import AppKit

private enum SidebarDestination: Hashable {
    case player
    case devices
}

func resolvedColorScheme(for theme: String) -> ColorScheme? {
    switch theme {
    case "Light": return .light
    case "Dark": return .dark
    default: return nil
    }
}

struct ContentView: View {
    @AppStorage("language") private var language: String = "System"
    @AppStorage("theme") private var theme: String = "System"
    @State private var selection: SidebarDestination? = .player

    var body: some View {
        NavigationSplitView {
            List(selection: $selection) {
                Label(localized("Now Playing"), systemImage: "play.circle")
                    .tag(SidebarDestination.player)
                Label(localized("Devices"), systemImage: "desktopcomputer")
                    .tag(SidebarDestination.devices)
            }
            .navigationSplitViewColumnWidth(min: 184, ideal: 200, max: 240)
            .safeAreaInset(edge: .bottom, spacing: 0) {
                SettingsLink {
                    Label(localized("Settings"), systemImage: "gearshape")
                        .frame(maxWidth: .infinity, alignment: .leading)
                        .padding(.horizontal, 10)
                        .padding(.vertical, 6)
                }
                .buttonStyle(.plain)
                .foregroundStyle(.secondary)
                .padding(.horizontal, 8)
                .padding(.bottom, 8)
            }
        } detail: {
            switch selection ?? .player {
            case .player:
                PlayerView()
            case .devices:
                DevicesView()
            }
        }
        .frame(minWidth: 760, minHeight: 540)
        .preferredColorScheme(resolvedColorScheme(for: theme))
    }

    private func localized(_ key: String) -> String { getLocalizedString(key, language: language) }
}

struct DevicesView: View {
    private var networkManager: NetworkManager { NetworkManager.shared }
    @AppStorage("language") private var language: String = "System"
    @State private var isAddingByIP = false

    var body: some View {
        Group {
            if networkManager.discoveredDevices.isEmpty {
                ContentUnavailableView {
                    VStack(spacing: 14) {
                        ProgressView()
                        Text(localized("Waiting for Windows client to connect..."))
                            .font(.headline)
                    }
                } description: {
                    Text(localized("Make sure CarpeCast is running on your PC and both devices are on the same network."))
                } actions: {
                    Button(localized("Add by IP")) { isAddingByIP = true }
                        .buttonStyle(.borderedProminent)
                }
            } else {
                List(networkManager.discoveredDevices) { device in
                    deviceRow(device)
                }
                .listStyle(.inset)
            }
        }
        .navigationTitle(localized("Devices"))
        .toolbar {
            ToolbarItem(placement: .primaryAction) {
                Button {
                    isAddingByIP = true
                } label: {
                    Label(localized("Add by IP"), systemImage: "plus")
                }
            }
        }
        .sheet(isPresented: $isAddingByIP) {
            AddDeviceByIPView { isAddingByIP = false }
        }
    }

    private func deviceRow(_ device: DiscoveredDevice) -> some View {
        HStack(spacing: 12) {
            Image(systemName: iconName(for: device.type))
                .font(.title3)
                .foregroundStyle(.secondary)
                .frame(width: 24)

            VStack(alignment: .leading, spacing: 2) {
                Text(device.name)
                    .fontWeight(.semibold)
                Text("\(device.ip):\(device.port) · \(localized(device.type))")
                    .font(.caption)
                    .monospacedDigit()
                    .foregroundStyle(.secondary)
            }

            Spacer(minLength: 12)

            if networkManager.connectedDevice?.ip == device.ip {
                Label(localized("Connected"), systemImage: "checkmark.circle.fill")
                    .font(.caption)
                    .foregroundStyle(.green)
                Button(localized("Disconnect")) {
                    networkManager.disconnect(clearTarget: true)
                }
            } else {
                Button(localized("Connect")) {
                    networkManager.connectToDevice(device)
                }
                .buttonStyle(.borderedProminent)
            }
        }
        .padding(.vertical, 4)
    }

    private func iconName(for deviceType: String) -> String {
        switch deviceType {
        case "Phone": return "iphone"
        case "Tablet": return "ipad"
        default: return "desktopcomputer"
        }
    }

    private func localized(_ key: String) -> String { getLocalizedString(key, language: language) }
}

struct AddDeviceByIPView: View {
    private var networkManager: NetworkManager { NetworkManager.shared }
    @AppStorage("language") private var language: String = "System"
    let onClose: () -> Void

    @State private var ip = ""
    @State private var isConnecting = false
    @State private var errorMessage: String? = nil

    init(onClose: @escaping () -> Void) {
        self.onClose = onClose
    }

    var body: some View {
        VStack(alignment: .leading, spacing: 12) {
            Text(localized("Connect to PC by IP"))
                .font(.headline)
            Text(localized("PC IP address"))
                .font(.caption)
                .foregroundStyle(.secondary)
            TextField("192.168.1.100", text: $ip)
                .textFieldStyle(.roundedBorder)
                .disabled(isConnecting)
            if let errorMessage {
                Text(localized(errorMessage))
                    .font(.caption)
                    .foregroundStyle(.red)
                    .fixedSize(horizontal: false, vertical: true)
            }
            if isConnecting {
                HStack(spacing: 8) {
                    ProgressView().controlSize(.small)
                    Text(localized("Connecting…"))
                        .font(.caption)
                        .foregroundStyle(.secondary)
                }
            }
            HStack {
                Spacer()
                Button(localized("Cancel")) {
                    onClose()
                }
                .disabled(isConnecting)
                Button(localized("Connect")) {
                    connect()
                }
                .keyboardShortcut(.defaultAction)
                .disabled(isConnecting || ip.trimmingCharacters(in: .whitespaces).isEmpty)
            }
        }
        .padding(20)
        .frame(width: 380)
    }

    private func connect() {
        isConnecting = true
        errorMessage = nil
        networkManager.addDeviceByIP(ip) { error in
            isConnecting = false
            if let error {
                errorMessage = error
            } else {
                onClose()
            }
        }
    }

    private func localized(_ key: String) -> String { getLocalizedString(key, language: language) }
}

struct SettingsView: View {
    @AppStorage("deviceName") private var deviceName: String = Host.current().localizedName ?? "Mac"
    @AppStorage("discoveryPort") private var discoveryPort: Int = 5001
    @AppStorage("senderDiscoveryPort") private var senderDiscoveryPort: Int = 5003
    @AppStorage("language") private var language: String = "System"
    @AppStorage("theme") private var theme: String = "System"

    var body: some View {
        NavigationStack {
            Form {
                Section {
                    VStack(spacing: 10) {
                        Image(nsImage: NSImage(named: "AppIcon") ?? NSImage())
                            .resizable()
                            .frame(width: 72, height: 72)
                            .clipShape(RoundedRectangle(cornerRadius: 16, style: .continuous))
                        Text("CarpeCast")
                            .font(.title3)
                            .fontWeight(.bold)
                        Text("v1.0.6 (\(BuildInfo.commitHash))")
                            .font(.caption)
                            .foregroundStyle(.secondary)
                    }
                    .frame(maxWidth: .infinity)
                    .padding(.vertical, 8)
                    .listRowBackground(Color.clear)
                }

                Section(localized("General")) {
                    TextField(localized("Device Name"), text: $deviceName)
                        .onChange(of: deviceName) { _, _ in restartNetworking() }

                    Picker(localized("Language"), selection: $language) {
                        Text(localized("System")).tag("System")
                        Text("English").tag("en")
                        Text("简体中文").tag("zh-Hans")
                        Text("繁體中文").tag("zh-Hant")
                        Text("日本語").tag("ja")
                    }
                    .pickerStyle(.menu)

                    Picker(localized("Theme"), selection: $theme) {
                        Text(localized("System")).tag("System")
                        Text(localized("Light")).tag("Light")
                        Text(localized("Dark")).tag("Dark")
                    }
                    .pickerStyle(.segmented)
                }

                Section(localized("Playback Sources")) {
                    NavigationLink {
                        AllowedSourcesView()
                    } label: {
                        VStack(alignment: .leading, spacing: 2) {
                            Text(localized("Allowed Sources"))
                            Text(localized("Choose which apps can sync playback."))
                                .font(.caption)
                                .foregroundStyle(.secondary)
                        }
                    }
                }

                Section {
                    TextField(localized("Discovery Port"), value: $discoveryPort, formatter: NumberFormatter())
                        .onChange(of: discoveryPort) { _, _ in restartNetworking() }
                    TextField(localized("Sender Discovery Port"), value: $senderDiscoveryPort, formatter: NumberFormatter())
                        .onChange(of: senderDiscoveryPort) { _, _ in restartNetworking() }
                } header: {
                    Text(localized("Network Ports"))
                } footer: {
                    Text(localized("Note: Port changes require network service restart."))
                }

                Section(localized("System Permissions")) {
                    Text(localized("Please grant Automation permissions in System Settings -> Privacy & Security to allow CarpeCast to control playback."))
                        .font(.callout)
                        .foregroundStyle(.secondary)
                        .fixedSize(horizontal: false, vertical: true)
                }

                Section(localized("Troubleshooting")) {
                    Button {
                        if let logDir = FileLogger.shared.getLogDirectory() {
                            NSWorkspace.shared.open(logDir)
                        }
                    } label: {
                        VStack(alignment: .leading, spacing: 2) {
                            Text(localized("Open Logs Folder"))
                            Text(localized("View application log files for troubleshooting."))
                                .font(.caption)
                                .foregroundStyle(.secondary)
                        }
                        .frame(maxWidth: .infinity, alignment: .leading)
                        .contentShape(Rectangle())
                    }
                    .buttonStyle(.plain)

                    Button {
                        clearLogs()
                    } label: {
                        VStack(alignment: .leading, spacing: 2) {
                            Text(localized("Clear Logs"))
                            Text(localized("Delete all stored log files."))
                                .font(.caption)
                                .foregroundStyle(.secondary)
                        }
                        .frame(maxWidth: .infinity, alignment: .leading)
                        .contentShape(Rectangle())
                    }
                    .buttonStyle(.plain)
                }

                Section(localized("Recommended")) {
                    Link(localized("Download CarpeCast for Windows"), destination: URL(string: "https://github.com/jayfunc/CarpeCast")!)
                    Link(localized("Download BetterLyrics"), destination: URL(string: "https://github.com/jayfunc/BetterLyrics")!)
                }

                Section {
                    HStack {
                        Spacer()
                        Button(localized("Restart Network Service")) {
                            restartNetworking()
                        }
                    }
                }
            }
            .formStyle(.grouped)
            .navigationTitle(localized("Settings"))
        }
        .frame(width: 520)
        .preferredColorScheme(resolvedColorScheme(for: theme))
    }

    private func restartNetworking() {
        NetworkManager.shared.restartNetworking()
    }

    private func clearLogs() {
        let logDir = FileManager.default.urls(for: .applicationSupportDirectory, in: .userDomainMask).first!
            .appendingPathComponent("CarpeCast/Logs")
        do {
            let files = try FileManager.default.contentsOfDirectory(at: logDir, includingPropertiesForKeys: nil)
            for file in files {
                try FileManager.default.removeItem(at: file)
            }
        } catch {
            cLog("Failed to clear logs: \(error)")
        }
    }

    private func localized(_ key: String) -> String { getLocalizedString(key, language: language) }
}

private struct SourceApplication: Identifiable, Hashable {
    let bundleIdentifier: String
    let name: String

    var id: String { bundleIdentifier }
}

struct AllowedSourcesView: View {
    @AppStorage("allowAllSources") private var allowAllSources = true
    @AppStorage("language") private var language: String = "System"
    @State private var applications: [SourceApplication] = []
    @State private var selectedSources = Set(UserDefaults.standard.stringArray(forKey: "allowedSources") ?? [])
    @State private var searchText = ""

    private var filteredApplications: [SourceApplication] {
        guard !searchText.isEmpty else { return applications }
        return applications.filter {
            $0.name.localizedCaseInsensitiveContains(searchText) ||
            $0.bundleIdentifier.localizedCaseInsensitiveContains(searchText)
        }
    }

    var body: some View {
        List {
            Section {
                Toggle(localized("Allow All Sources"), isOn: Binding(
                    get: { allowAllSources },
                    set: updateAllowAllSources
                ))
            } footer: {
                Text(localized("When disabled, only selected apps can sync playback."))
            }

            Section {
                if filteredApplications.isEmpty && !searchText.isEmpty {
                    ContentUnavailableView.search(text: searchText)
                } else {
                    ForEach(filteredApplications) { application in
                        Toggle(application.name, isOn: Binding(
                            get: { allowAllSources || selectedSources.contains(application.bundleIdentifier) },
                            set: { isSelected in
                                updateSource(application.bundleIdentifier, isSelected: isSelected)
                            }
                        ))
                        .toggleStyle(.checkbox)
                    }
                }
            }
        }
        .listStyle(.inset)
        .searchable(text: $searchText, prompt: Text(localized("Search applications")))
        .navigationTitle(localized("Allowed Sources"))
        .toolbar {
            ToolbarItem(placement: .primaryAction) {
                Button(localized("Clear Selection"), action: clearSelection)
                    .disabled(allowAllSources || selectedSources.isEmpty)
            }
        }
        .onAppear {
            applications = installedApplications()
        }
    }

    private func updateAllowAllSources(_ isEnabled: Bool) {
        allowAllSources = isEnabled
        selectedSources = isEnabled ? [] : Set(applications.map(\.bundleIdentifier))
        saveSelectedSources()
    }

    private func updateSource(_ bundleIdentifier: String, isSelected: Bool) {
        if allowAllSources {
            allowAllSources = false
            selectedSources = Set(applications.map(\.bundleIdentifier))
        }

        if isSelected {
            selectedSources.insert(bundleIdentifier)
        } else {
            selectedSources.remove(bundleIdentifier)
        }
        saveSelectedSources()
    }

    private func clearSelection() {
        allowAllSources = false
        selectedSources.removeAll()
        saveSelectedSources()
    }

    private func saveSelectedSources() {
        UserDefaults.standard.set(Array(selectedSources), forKey: "allowedSources")
    }

    private func installedApplications() -> [SourceApplication] {
        let fileManager = FileManager.default
        let applicationDirectories = [
            URL(fileURLWithPath: "/Applications"),
            URL(fileURLWithPath: "/System/Applications"),
            fileManager.homeDirectoryForCurrentUser.appendingPathComponent("Applications")
        ]

        var discovered = [String: SourceApplication]()
        for directory in applicationDirectories {
            guard let enumerator = fileManager.enumerator(
                at: directory,
                includingPropertiesForKeys: [.isDirectoryKey],
                options: [.skipsHiddenFiles, .skipsPackageDescendants]
            ) else {
                continue
            }

            for case let url as URL in enumerator where url.pathExtension == "app" {
                guard let bundle = Bundle(url: url),
                      let bundleIdentifier = bundle.bundleIdentifier else {
                    continue
                }
                let name = bundle.object(forInfoDictionaryKey: "CFBundleDisplayName") as? String ??
                    bundle.object(forInfoDictionaryKey: "CFBundleName") as? String ??
                    url.deletingPathExtension().lastPathComponent
                discovered[bundleIdentifier] = SourceApplication(bundleIdentifier: bundleIdentifier, name: name)
            }
        }

        return discovered.values.sorted {
            $0.name.localizedCaseInsensitiveCompare($1.name) == .orderedAscending
        }
    }

    private func localized(_ key: String) -> String { getLocalizedString(key, language: language) }
}

@main
struct CarpeCastApp: App {
    @NSApplicationDelegateAdaptor(AppDelegate.self) var appDelegate
    @AppStorage("language") private var language: String = "System"

    init() {
        // Services must start at launch, not when the first view that reads them appears.
        _ = NetworkManager.shared
        _ = MediaManager.shared
    }

    var body: some Scene {
        WindowGroup(id: "main") {
            ContentView()
        }
        .defaultSize(width: 980, height: 640)
        .commands {
            CommandGroup(replacing: .appSettings) {
                SettingsLink { Text(getLocalizedString("Settings…", language: language)) }
                    .keyboardShortcut(",", modifiers: .command)
            }
        }

        Settings {
            SettingsView()
        }

        MenuBarExtra {
            MenuBarContent()
        } label: {
            Image(nsImage: menuBarIcon)
                .renderingMode(.template)
                .frame(width: 18, height: 18)
        }
        .menuBarExtraStyle(.menu)
    }

    private var menuBarIcon: NSImage {
        let image = NSImage(named: "MenuBarIcon")
            ?? NSImage(systemSymbolName: "play.circle", accessibilityDescription: "CarpeCast")
            ?? NSImage()
        image.size = NSSize(width: 18, height: 18)
        image.isTemplate = true
        return image
    }
}

private struct MenuBarContent: View {
    @AppStorage("language") private var language: String = "System"
    @Environment(\.openWindow) private var openWindow

    var body: some View {
        Button(localized("Show CarpeCast")) {
            NSApp.setActivationPolicy(.regular)
            NSApp.activate(ignoringOtherApps: true)
            openWindow(id: "main")
        }

        SettingsLink { Text(localized("Settings…")) }

        Divider()

        Button(localized("Quit")) {
            NSApplication.shared.terminate(nil)
        }
        .keyboardShortcut("q")
    }

    private func localized(_ key: String) -> String { getLocalizedString(key, language: language) }
}

class AppDelegate: NSObject, NSApplicationDelegate, NSWindowDelegate {
    weak var mainWindow: NSWindow?

    func applicationDidFinishLaunching(_ notification: Notification) {
        DispatchQueue.main.async {
            for window in NSApp.windows where window.canBecomeMain {
                window.delegate = self
                if self.mainWindow == nil {
                    self.mainWindow = window
                }
            }
        }
    }

    @objc func showWindow() {
        NSApp.setActivationPolicy(.regular)
        NSApp.activate(ignoringOtherApps: true)
        mainWindow?.makeKeyAndOrderFront(nil)
    }

    func windowShouldClose(_ sender: NSWindow) -> Bool {
        sender.orderOut(nil)
        NSApp.setActivationPolicy(.accessory)
        return false
    }

    func applicationShouldHandleReopen(_ sender: NSApplication, hasVisibleWindows flag: Bool) -> Bool {
        if !flag {
            showWindow()
        }
        return true
    }

    func applicationSupportsSecureRestorableState(_ app: NSApplication) -> Bool {
        true
    }
}
