using System.Text.Json;

namespace CarpeCast.Protocol;

public sealed record MediaStatePacket
{
    public string Title { get; init; } = string.Empty;
    public string Artist { get; init; } = string.Empty;
    public string Album { get; init; } = string.Empty;
    public bool IsPlaying { get; init; }
    public double Position { get; init; }
    public double Duration { get; init; }
    public double PlaybackSpeed { get; init; } = 1.0;
    public int CommandPort { get; init; }
    public string DeviceName { get; init; } = string.Empty;
    public string DeviceType { get; init; } = string.Empty;
    public string OsVersion { get; init; } = string.Empty;

    public string? AlbumArt { get; init; }
    public string? AlbumArtTransferId { get; init; }
    public int? AlbumArtChunkIndex { get; init; }
    public int? AlbumArtChunkCount { get; init; }
    public string? AlbumArtChunk { get; init; }
    public string? Command { get; init; }
}

public sealed record MediaStateParseResult
{
    public bool Success { get; init; }
    public string? Error { get; init; }
    public MediaStatePacket? Packet { get; init; }
    public bool IsDisconnect { get; init; }
    public bool IsIgnored { get; init; }
    public string? AlbumArtError { get; init; }

    public static MediaStateParseResult Fail(string error) => new() { Error = error };
}

public static class MediaStateCodec
{
    public const int MaxTitleLength = 4096;
    public const int MaxDeviceNameLength = 256;
    public const int MaxDeviceTypeLength = 32;
    public const int MaxOsVersionLength = 128;
    public const int MaxAlbumArtBase64Length = 60000;
    public const int MaxChunkCount = 1000;
    public const int MaxChunkTextLength = 4096;

    public static MediaStateParseResult Parse(string? json)
    {
        if (json is null)
        {
            return MediaStateParseResult.Fail("type");
        }

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json);
        }
        catch (JsonException)
        {
            return MediaStateParseResult.Fail("json");
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return MediaStateParseResult.Fail("not-object");
            }

            if (root.TryGetProperty("command", out var commandElement))
            {
                if (commandElement.ValueKind != JsonValueKind.String)
                {
                    return MediaStateParseResult.Fail("type");
                }

                var command = commandElement.GetString();
                var commandPacket = new MediaStatePacket { Command = command };
                if (string.Equals(command, "DISCONNECT", StringComparison.Ordinal))
                {
                    return new MediaStateParseResult
                    {
                        Success = true,
                        IsDisconnect = true,
                        Packet = commandPacket
                    };
                }

                return new MediaStateParseResult
                {
                    Success = true,
                    IsIgnored = true,
                    Packet = commandPacket
                };
            }

            if (!TryGetString(root, "title", out var title, out var error))
            {
                return MediaStateParseResult.Fail(error!);
            }
            if (!TryGetString(root, "artist", out var artist, out error))
            {
                return MediaStateParseResult.Fail(error!);
            }
            if (!TryGetString(root, "album", out var album, out error))
            {
                return MediaStateParseResult.Fail(error!);
            }
            if (!TryGetBool(root, "isPlaying", out var isPlaying, out error))
            {
                return MediaStateParseResult.Fail(error!);
            }
            if (!TryGetNonNegativeDouble(root, "position", out var position, out error))
            {
                return MediaStateParseResult.Fail(error!);
            }
            if (!TryGetNonNegativeDouble(root, "duration", out var duration, out error))
            {
                return MediaStateParseResult.Fail(error!);
            }

            var playbackSpeed = 1.0;
            if (root.TryGetProperty("playbackSpeed", out var speedElement))
            {
                if (speedElement.ValueKind != JsonValueKind.Number
                    || !speedElement.TryGetDouble(out playbackSpeed))
                {
                    return MediaStateParseResult.Fail("type");
                }
                if (playbackSpeed < 0)
                {
                    return MediaStateParseResult.Fail("range");
                }
            }

            if (!TryGetInt(root, "commandPort", out var commandPort, out error))
            {
                return MediaStateParseResult.Fail(error!);
            }
            if (commandPort is < 1 or > 65535)
            {
                return MediaStateParseResult.Fail("range");
            }
            if (!TryGetString(root, "deviceName", out var deviceName, out error))
            {
                return MediaStateParseResult.Fail(error!);
            }
            if (!TryGetString(root, "deviceType", out var deviceType, out error))
            {
                return MediaStateParseResult.Fail(error!);
            }
            if (!TryGetString(root, "osVersion", out var osVersion, out error))
            {
                return MediaStateParseResult.Fail(error!);
            }

            if (title.Length > MaxTitleLength
                || artist.Length > MaxTitleLength
                || album.Length > MaxTitleLength
                || deviceName.Length > MaxDeviceNameLength
                || deviceType.Length > MaxDeviceTypeLength
                || osVersion.Length > MaxOsVersionLength)
            {
                return MediaStateParseResult.Fail("too-long");
            }

            if (deviceName.Length == 0 || deviceType.Length == 0 || osVersion.Length == 0)
            {
                return MediaStateParseResult.Fail("required");
            }

            string? albumArt = null;
            string? albumArtError = null;
            var hasAlbumArt = root.TryGetProperty("albumArt", out var albumArtElement);
            if (hasAlbumArt)
            {
                if (albumArtElement.ValueKind != JsonValueKind.String)
                {
                    albumArtError = "base64";
                }
                else
                {
                    albumArt = albumArtElement.GetString() ?? string.Empty;
                    if (albumArt.Length > MaxAlbumArtBase64Length || !IsValidBase64(albumArt))
                    {
                        albumArt = null;
                        albumArtError = "base64";
                    }
                }
            }

            var hasTransferId = root.TryGetProperty("albumArtTransferId", out var transferIdElement);
            var hasIndex = root.TryGetProperty("albumArtChunkIndex", out var indexElement);
            var hasCount = root.TryGetProperty("albumArtChunkCount", out var countElement);
            var hasChunk = root.TryGetProperty("albumArtChunk", out var chunkElement);

            if (hasTransferId || hasIndex || hasCount || hasChunk)
            {
                if (!(hasTransferId && hasIndex && hasCount && hasChunk))
                {
                    return MediaStateParseResult.Fail("chunk");
                }
                if (hasAlbumArt)
                {
                    return MediaStateParseResult.Fail("chunk");
                }
                if (transferIdElement.ValueKind != JsonValueKind.String)
                {
                    return MediaStateParseResult.Fail("chunk");
                }

                var transferId = transferIdElement.GetString() ?? string.Empty;
                if (transferId.Length is < 1 or > 128 || !IsPrintableAscii(transferId))
                {
                    return MediaStateParseResult.Fail("chunk");
                }
                if (!TryGetIntElement(countElement, out var chunkCount)
                    || chunkCount is < 1 or > MaxChunkCount)
                {
                    return MediaStateParseResult.Fail("chunk");
                }
                if (!TryGetIntElement(indexElement, out var chunkIndex)
                    || chunkIndex < 0
                    || chunkIndex >= chunkCount)
                {
                    return MediaStateParseResult.Fail("chunk");
                }
                if (chunkElement.ValueKind != JsonValueKind.String)
                {
                    return MediaStateParseResult.Fail("chunk");
                }

                var chunkText = chunkElement.GetString() ?? string.Empty;
                if (chunkText.Length > MaxChunkTextLength || !IsChunkText(chunkText))
                {
                    return MediaStateParseResult.Fail("chunk");
                }

                return new MediaStateParseResult
                {
                    Success = true,
                    Packet = new MediaStatePacket
                    {
                        Title = title,
                        Artist = artist,
                        Album = album,
                        IsPlaying = isPlaying,
                        Position = position,
                        Duration = duration,
                        PlaybackSpeed = playbackSpeed,
                        CommandPort = commandPort,
                        DeviceName = deviceName,
                        DeviceType = deviceType,
                        OsVersion = osVersion,
                        AlbumArtTransferId = transferId,
                        AlbumArtChunkIndex = chunkIndex,
                        AlbumArtChunkCount = chunkCount,
                        AlbumArtChunk = chunkText
                    }
                };
            }

            return new MediaStateParseResult
            {
                Success = true,
                AlbumArtError = albumArtError,
                Packet = new MediaStatePacket
                {
                    Title = title,
                    Artist = artist,
                    Album = album,
                    IsPlaying = isPlaying,
                    Position = position,
                    Duration = duration,
                    PlaybackSpeed = playbackSpeed,
                    CommandPort = commandPort,
                    DeviceName = deviceName,
                    DeviceType = deviceType,
                    OsVersion = osVersion,
                    AlbumArt = albumArt
                }
            };
        }
    }

    public static bool IsValidBase64(string value)
    {
        if (value.Length == 0)
        {
            return true;
        }
        if (value.Length % 4 != 0)
        {
            return false;
        }

        var padding = value.EndsWith("==", StringComparison.Ordinal)
            ? 2
            : value.EndsWith('=')
                ? 1
                : 0;
        var dataLength = value.Length - padding;

        for (var i = 0; i < dataLength; i++)
        {
            var ch = value[i];
            if (!char.IsAsciiLetterOrDigit(ch) && ch != '+' && ch != '/')
            {
                return false;
            }
        }

        for (var i = dataLength; i < value.Length; i++)
        {
            if (value[i] != '=')
            {
                return false;
            }
        }

        return true;
    }

    public static bool IsChunkText(string value)
    {
        foreach (var ch in value)
        {
            if (!char.IsAsciiLetterOrDigit(ch) && ch != '+' && ch != '/' && ch != '=')
            {
                return false;
            }
        }

        return true;
    }

    public static bool IsPrintableAscii(string value)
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

    private static bool TryGetBool(
        JsonElement root,
        string name,
        out bool value,
        out string? error)
    {
        if (!root.TryGetProperty(name, out var element))
        {
            value = false;
            error = "required";
            return false;
        }
        if (element.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
        {
            value = false;
            error = "type";
            return false;
        }

        value = element.GetBoolean();
        error = null;
        return true;
    }

    private static bool TryGetNonNegativeDouble(
        JsonElement root,
        string name,
        out double value,
        out string? error)
    {
        if (!root.TryGetProperty(name, out var element))
        {
            value = 0;
            error = "required";
            return false;
        }
        if (element.ValueKind != JsonValueKind.Number || !element.TryGetDouble(out value))
        {
            value = 0;
            error = "type";
            return false;
        }
        if (value < 0)
        {
            error = "range";
            return false;
        }

        error = null;
        return true;
    }

    private static bool TryGetInt(
        JsonElement root,
        string name,
        out int value,
        out string? error)
    {
        if (!root.TryGetProperty(name, out var element))
        {
            value = 0;
            error = "required";
            return false;
        }
        if (!TryGetIntElement(element, out value))
        {
            error = "type";
            return false;
        }

        error = null;
        return true;
    }

    private static bool TryGetIntElement(JsonElement element, out int value)
    {
        value = 0;
        return element.ValueKind == JsonValueKind.Number && element.TryGetInt32(out value);
    }
}
