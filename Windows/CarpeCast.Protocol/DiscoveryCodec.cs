using System.Globalization;
using System.Text;

namespace CarpeCast.Protocol;

public sealed record DiscoveryAnnounce(
    string Prefix,
    string Name,
    int Port,
    string DeviceType,
    string OsVersion);

public static class DiscoveryCodec
{
    public const string ReceiverPrefix = "CARPECAST_RECEIVER";
    public const string SenderPrefix = "CARPECAST_SENDER";
    public const int MaxDatagramBytes = 1024;
    public const int MaxNameLength = 256;
    public const int MaxDeviceTypeLength = 32;
    public const int MaxOsVersionLength = 128;

    public static bool TryParse(
        string? text,
        string expectedPrefix,
        out DiscoveryAnnounce? announce,
        out string? error)
    {
        announce = null;
        error = null;

        if (text is null)
        {
            error = "type";
            return false;
        }

        if (Encoding.UTF8.GetByteCount(text) > MaxDatagramBytes)
        {
            error = "too-long";
            return false;
        }

        if (text.IndexOf('\r') >= 0 || text.IndexOf('\n') >= 0 || text.IndexOf('\0') >= 0)
        {
            error = "control-char";
            return false;
        }

        var parts = text.Split(':');
        if (parts.Length == 0 || !string.Equals(parts[0], expectedPrefix, StringComparison.Ordinal))
        {
            error = "prefix";
            return false;
        }

        if (parts.Length != 5)
        {
            error = "field-count";
            return false;
        }

        var name = parts[1];
        if (name.Length == 0)
        {
            error = "name-empty";
            return false;
        }

        if (name.Length > MaxNameLength)
        {
            error = "name-too-long";
            return false;
        }

        if (name.Any(ch => ch < 32))
        {
            error = "control-char";
            return false;
        }

        if (!int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out var port))
        {
            error = "port-syntax";
            return false;
        }

        if (port is < 1 or > 65535)
        {
            error = "port-range";
            return false;
        }

        var deviceType = parts[3];
        if (deviceType.Length == 0)
        {
            error = "device-type-empty";
            return false;
        }

        if (deviceType.Length > MaxDeviceTypeLength)
        {
            error = "device-type-too-long";
            return false;
        }

        var osVersion = parts[4];
        if (osVersion.Length == 0)
        {
            error = "os-version-empty";
            return false;
        }

        if (osVersion.Length > MaxOsVersionLength)
        {
            error = "os-version-too-long";
            return false;
        }

        announce = new DiscoveryAnnounce(parts[0], name, port, deviceType, osVersion);
        return true;
    }

    public static string BuildReceiverAnnounce(
        string name,
        int dataPort,
        string osVersion,
        string deviceType = "Desktop")
        => Build(ReceiverPrefix, name, dataPort, deviceType, osVersion);

    public static string BuildSenderAnnounce(
        string name,
        int commandPort,
        string deviceType,
        string osVersion)
        => Build(SenderPrefix, name, commandPort, deviceType, osVersion);

    // v1 discovery is colon-delimited, so a colon in a display name would shift
    // every following field. Keep the wire representation unambiguous.
    public static string SanitizeName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return "CarpeCast";
        }

        var chars = name
            .Select(ch => ch == ':' || char.IsControl(ch) ? '-' : ch)
            .ToArray();
        var sanitized = new string(chars).Trim();
        return sanitized.Length == 0 ? "CarpeCast" : sanitized;
    }

    private static string Build(string prefix, string name, int port, string deviceType, string osVersion)
    {
        if (port is < 1 or > 65535)
        {
            throw new ArgumentOutOfRangeException(nameof(port));
        }

        return $"{prefix}:{SanitizeName(name)}:{port}:{deviceType}:{osVersion}";
    }
}
