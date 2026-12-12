using System.Text.Json;

namespace CarpeCast.Protocol;

public sealed record ControlAck(
    string Role,
    string DeviceId,
    string Name,
    string DeviceType,
    string OsVersion,
    int Port,
    IReadOnlyList<string> Caps);

public sealed record ControlParseResult
{
    public bool Success { get; init; }
    public bool IsHello { get; init; }
    public string? Error { get; init; }
    public ControlAck? Ack { get; init; }

    public static ControlParseResult Fail(string error) => new() { Error = error };
}

public static class ControlHandshakeCodec
{
    public const int ControlPort = 5004;

    public static string BuildHello()
        => """{"type":"HELLO","v":1}""";

    public static string BuildAck(
        string role,
        string deviceId,
        string name,
        string deviceType,
        string osVersion,
        int port,
        IEnumerable<string> caps)
    {
        var payload = new Dictionary<string, object?>
        {
            ["type"] = "HELLO_ACK",
            ["v"] = 1,
            ["role"] = role,
            ["deviceId"] = deviceId,
            ["name"] = name,
            ["deviceType"] = deviceType,
            ["osVersion"] = osVersion,
            ["port"] = port,
            ["caps"] = caps.ToArray()
        };
        return JsonSerializer.Serialize(payload);
    }

    public static ControlParseResult Parse(string? json)
    {
        if (json is null)
        {
            return ControlParseResult.Fail("type");
        }

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json);
        }
        catch (JsonException)
        {
            return ControlParseResult.Fail("json");
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return ControlParseResult.Fail("not-object");
            }

            if (!root.TryGetProperty("type", out var typeElement)
                || typeElement.ValueKind != JsonValueKind.String)
            {
                return ControlParseResult.Fail("type");
            }

            var type = typeElement.GetString();
            if (type is not ("HELLO" or "HELLO_ACK"))
            {
                return ControlParseResult.Fail("type");
            }

            if (!root.TryGetProperty("v", out var versionElement)
                || versionElement.ValueKind != JsonValueKind.Number
                || !versionElement.TryGetInt32(out var version)
                || version != 1)
            {
                return ControlParseResult.Fail("version");
            }

            if (type == "HELLO")
            {
                return new ControlParseResult { Success = true, IsHello = true };
            }

            if (!TryGetString(root, "role", out var role, out var error)
                || !TryGetString(root, "deviceId", out var deviceId, out error)
                || !TryGetString(root, "name", out var name, out error)
                || !TryGetString(root, "deviceType", out var deviceType, out error)
                || !TryGetString(root, "osVersion", out var osVersion, out error))
            {
                return ControlParseResult.Fail(error!);
            }

            if (role is not ("receiver" or "sender"))
            {
                return ControlParseResult.Fail("role");
            }

            if (deviceId.Length > 128 || !IsPrintableAscii(deviceId))
            {
                return ControlParseResult.Fail("type");
            }

            if (name.Length is < 1 or > 256
                || deviceType.Length is < 1 or > 32
                || osVersion.Length is < 1 or > 128)
            {
                return ControlParseResult.Fail("type");
            }

            if (!root.TryGetProperty("port", out var portElement))
            {
                return ControlParseResult.Fail("required");
            }
            if (portElement.ValueKind != JsonValueKind.Number
                || !portElement.TryGetInt32(out var port))
            {
                return ControlParseResult.Fail("type");
            }
            if (port is < 1 or > 65535)
            {
                return ControlParseResult.Fail("range");
            }

            var caps = new List<string>();
            if (root.TryGetProperty("caps", out var capsElement))
            {
                if (capsElement.ValueKind != JsonValueKind.Array)
                {
                    return ControlParseResult.Fail("caps");
                }

                foreach (var cap in capsElement.EnumerateArray())
                {
                    if (cap.ValueKind != JsonValueKind.String)
                    {
                        return ControlParseResult.Fail("caps");
                    }

                    var value = cap.GetString();
                    if (string.IsNullOrEmpty(value))
                    {
                        return ControlParseResult.Fail("caps");
                    }

                    caps.Add(value);
                }
            }

            return new ControlParseResult
            {
                Success = true,
                Ack = new ControlAck(role, deviceId, name, deviceType, osVersion, port, caps)
            };
        }
    }

    private static bool TryGetString(
        JsonElement root,
        string name,
        out string value,
        out string? error)
    {
        if (!root.TryGetProperty(name, out var element))
        {
            value = string.Empty;
            error = "required";
            return false;
        }

        if (element.ValueKind != JsonValueKind.String)
        {
            value = string.Empty;
            error = "type";
            return false;
        }

        value = element.GetString() ?? string.Empty;
        error = null;
        return true;
    }

    private static bool IsPrintableAscii(string value)
    {
        if (value.Length == 0)
        {
            return false;
        }

        foreach (var ch in value)
        {
            if (ch < '!' || ch > '~')
            {
                return false;
            }
        }

        return true;
    }
}
