using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CarpeCast.Services;
using System;

namespace CarpeCast.ViewModels;

public partial class SettingsViewModel : ObservableObject
{
    private readonly ISettingsService _settingsService;
    private bool _isInitialized;

    private readonly double _initialDiscoveryPort;
    private readonly double _initialSenderDiscoveryPort;
    private readonly int _initialThemeIndex;
    private readonly int _initialLanguageIndex;

    public SettingsViewModel(ISettingsService settingsService)
    {
        _settingsService = settingsService;
        
        DeviceName = _settingsService.DeviceName;
        DiscoveryPort = _settingsService.DiscoveryPort;
        SenderDiscoveryPort = _settingsService.SenderDiscoveryPort;

        SelectedThemeIndex = _settingsService.AppTheme switch
        {
            "Light" => 1,
            "Dark" => 2,
            _ => 0
        };

        SelectedLanguageIndex = _settingsService.AppLanguage switch
        {
            "en-US" or "en" => 1,
            "zh-Hans" or "zh-CN" => 2,
            "zh-Hant" => 3,
            "ja" => 4,
            _ => 0
        };
        ShowOnStartup = _settingsService.ShowOnStartup;

        _initialDiscoveryPort = DiscoveryPort;
        _initialSenderDiscoveryPort = SenderDiscoveryPort;
        _initialThemeIndex = SelectedThemeIndex;
        _initialLanguageIndex = SelectedLanguageIndex;

        _isInitialized = true;
    }

    [ObservableProperty]
    public partial string DeviceName { get; set; }

    [ObservableProperty]
    public partial double DiscoveryPort { get; set; }

    [ObservableProperty]
    public partial double SenderDiscoveryPort { get; set; }

    [ObservableProperty]
    public partial int SelectedThemeIndex { get; set; }

    [ObservableProperty]
    public partial int SelectedLanguageIndex { get; set; }

    [ObservableProperty]
    public partial bool ShowOnStartup { get; set; }

    [ObservableProperty]
    public partial bool StartWithWindows { get; set; }

    [ObservableProperty]
    public partial bool IsStartupAvailable { get; set; } = true;

    [ObservableProperty]
    public partial bool IsStartupBlocked { get; set; }

    private Windows.ApplicationModel.StartupTask? _startupTask;
    private bool _isStartupInitialized;
    private bool _isApplyingStartup;

    public async System.Threading.Tasks.Task LoadStartupStateAsync()
    {
        try
        {
            _startupTask = await Windows.ApplicationModel.StartupTask.GetAsync("CarpeCastStartup");
            IsStartupBlocked = _startupTask.State is
                Windows.ApplicationModel.StartupTaskState.DisabledByUser or
                Windows.ApplicationModel.StartupTaskState.DisabledByPolicy;
            IsStartupAvailable = _startupTask.State !=
                Windows.ApplicationModel.StartupTaskState.DisabledByPolicy;
            StartWithWindows = _startupTask.State ==
                Windows.ApplicationModel.StartupTaskState.Enabled;
            _isStartupInitialized = true;
        }
        catch
        {
            IsStartupAvailable = false;
        }
    }

    partial void OnStartWithWindowsChanged(bool value)
    {
        if (!_isStartupInitialized || _isApplyingStartup || _startupTask == null)
        {
            return;
        }

        _ = ApplyStartupStateAsync(value);
    }

    private async System.Threading.Tasks.Task ApplyStartupStateAsync(bool enable)
    {
        _isApplyingStartup = true;
        try
        {
            if (enable)
            {
                var state = await _startupTask!.RequestEnableAsync();
                IsStartupBlocked = state is
                    Windows.ApplicationModel.StartupTaskState.DisabledByUser or
                    Windows.ApplicationModel.StartupTaskState.DisabledByPolicy;
                IsStartupAvailable = state !=
                    Windows.ApplicationModel.StartupTaskState.DisabledByPolicy;
                StartWithWindows = state ==
                    Windows.ApplicationModel.StartupTaskState.Enabled;
            }
            else
            {
                _startupTask!.Disable();
                StartWithWindows = false;
            }
        }
        catch
        {
            StartWithWindows = false;
        }
        finally
        {
            _isApplyingStartup = false;
        }
    }

    [ObservableProperty]
    public partial bool IsRestartRequired { get; set; }

    public string VersionPrefix
    {
        get
        {
            string version = "1.0.0";
            try
            {
                var v = Windows.ApplicationModel.Package.Current.Id.Version;
                version = $"{v.Major}.{v.Minor}.{v.Build}";
            }
            catch
            {
                var v = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version;
                if (v != null) version = $"{v.Major}.{v.Minor}.{v.Build}";
            }
            return $"v{version} ({VersionInfo.Date} - ";
        }
    }
    public string CommitHash => VersionInfo.Hash;
    public Uri CommitUri => new Uri($"https://github.com/jayfunc/CarpeCast/commit/{VersionInfo.Hash}");

    partial void OnDeviceNameChanged(string value) => SaveSettings();
    partial void OnDiscoveryPortChanged(double value) => SaveSettings();
    partial void OnSenderDiscoveryPortChanged(double value) => SaveSettings();
    partial void OnSelectedThemeIndexChanged(int value) => SaveSettings();
    partial void OnSelectedLanguageIndexChanged(int value) => SaveSettings();
    partial void OnShowOnStartupChanged(bool value) => SaveSettings();

    private void SaveSettings()
    {
        if (!_isInitialized) return;

        _settingsService.DeviceName = DeviceName;
        _settingsService.DiscoveryPort = (int)DiscoveryPort;
        _settingsService.SenderDiscoveryPort = (int)SenderDiscoveryPort;
        
        _settingsService.AppTheme = SelectedThemeIndex switch
        {
            1 => "Light",
            2 => "Dark",
            _ => "System"
        };
        
        _settingsService.AppLanguage = SelectedLanguageIndex switch
        {
            1 => "en-US",
            2 => "zh-Hans",
            3 => "zh-Hant",
            4 => "ja",
            _ => ""
        };
        _settingsService.ShowOnStartup = ShowOnStartup;
        
        _settingsService.Save();

        IsRestartRequired = 
            DiscoveryPort != _initialDiscoveryPort ||
            SenderDiscoveryPort != _initialSenderDiscoveryPort ||
            SelectedLanguageIndex != _initialLanguageIndex;
    }

    [RelayCommand]
    private void RestoreDefaultName()
    {
        DeviceName = Environment.MachineName;
    }

    [RelayCommand]
    private async System.Threading.Tasks.Task OpenStartupSettings()
    {
        await Windows.System.Launcher.LaunchUriAsync(new Uri("ms-settings:startupapps"));
    }

    [RelayCommand]
    private async System.Threading.Tasks.Task OpenBetterLyrics()
    {
        await Windows.System.Launcher.LaunchUriAsync(new Uri("https://github.com/jayfunc/BetterLyrics"));
    }

    [RelayCommand]
    private async System.Threading.Tasks.Task DownloadAndroid()
    {
        await Windows.System.Launcher.LaunchUriAsync(new Uri("https://github.com/jayfunc/CarpeCast"));
    }

    [RelayCommand]
    private void SaveAndRestart()
    {
        Microsoft.Windows.AppLifecycle.AppInstance.Restart("");
    }

    [RelayCommand]
    private async System.Threading.Tasks.Task OpenLogFolder()
    {
        try
        {
            var logFolder = await Windows.Storage.ApplicationData.Current.LocalFolder.CreateFolderAsync("Logs", Windows.Storage.CreationCollisionOption.OpenIfExists);
            await Windows.System.Launcher.LaunchFolderAsync(logFolder);
        }
        catch { }
    }

    [RelayCommand]
    private async System.Threading.Tasks.Task ClearLogs()
    {
        try
        {
            var logFolder = await Windows.Storage.ApplicationData.Current.LocalFolder.CreateFolderAsync("Logs", Windows.Storage.CreationCollisionOption.OpenIfExists);
            var files = await logFolder.GetFilesAsync();
            foreach (var file in files)
            {
                await file.DeleteAsync();
            }
        }
        catch { }
    }
}
