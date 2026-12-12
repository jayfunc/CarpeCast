namespace CarpeCast.Services;

public interface ISettingsService
{
    string DeviceName { get; set; }
    string DeviceId { get; }
    int DiscoveryPort { get; set; }
    int SenderDiscoveryPort { get; set; }
    string AppTheme { get; set; }
    string AppLanguage { get; set; }
    bool ShowOnStartup { get; set; }
    
    event System.Action<string>? ThemeChanged;

    void Initialize();
    void Save();
}
