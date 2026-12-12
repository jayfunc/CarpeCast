using System.Text.Json.Nodes;
using Xunit;

namespace CarpeCast.Protocol.Tests;

public sealed class MediaStateTests
{
    [Fact]
    public void GoldenVectorsParseAsSpecified()
    {
        var failures = new List<string>();

        foreach (var vector in VectorData.Vectors("media-state", "raw"))
        {
            var id = VectorData.Id(vector);
            var expect = VectorData.Expect(vector);
            var expectedValid = expect["valid"]?.GetValue<bool>()
                ?? throw new InvalidOperationException($"{id} has no expect.valid.");
            var result = MediaStateCodec.Parse(VectorData.PayloadText(vector));

            if (!expectedValid)
            {
                var wanted = expect["error"]?.GetValue<string>();
                if (!result.Success)
                {
                    if (wanted is not null
                        && !string.Equals(wanted, result.Error, StringComparison.Ordinal))
                    {
                        failures.Add($"{id}: expected error '{wanted}', got '{result.Error}'.");
                    }
                    continue;
                }

                // Artwork is display-only. The Windows receiver reports a bad
                // base64 payload as a warning so title/artist still update,
                // while the strict shared vectors still classify it as invalid.
                if (string.Equals(wanted, "base64", StringComparison.Ordinal)
                    && string.Equals(result.AlbumArtError, "base64", StringComparison.Ordinal))
                {
                    continue;
                }

                failures.Add($"{id}: expected invalid, but the codec accepted it.");
                continue;
            }

            if (result.AlbumArtError is not null)
            {
                failures.Add($"{id}: unexpected album art error '{result.AlbumArtError}'.");
            }

            if (!result.Success)
            {
                failures.Add($"{id}: expected valid, got error '{result.Error}'.");
                continue;
            }

            var expectedIgnored = expect["ignored"]?.GetValue<bool>() ?? false;
            if (expectedIgnored != result.IsIgnored)
            {
                failures.Add(
                    $"{id}: ignored expected {expectedIgnored}, got {result.IsIgnored}.");
            }

            if (expect["isDisconnect"] is JsonValue disconnectValue)
            {
                var expectedDisconnect = disconnectValue.GetValue<bool>();
                if (expectedDisconnect != result.IsDisconnect)
                {
                    failures.Add(
                        $"{id}: isDisconnect expected {expectedDisconnect}, " +
                        $"got {result.IsDisconnect}.");
                }
            }

            var packet = result.Packet;
            if (packet is null)
            {
                failures.Add($"{id}: successful parse returned no packet.");
                continue;
            }

            if (expect["albumArt"] is JsonValue artValue)
            {
                var expectedArt = artValue.GetValue<string>();
                var actualArt = packet.AlbumArtTransferId is not null
                    ? "chunk"
                    : packet.AlbumArt is null
                        ? "absent"
                        : packet.AlbumArt.Length == 0
                            ? "empty"
                            : "present";
                if (!string.Equals(expectedArt, actualArt, StringComparison.Ordinal))
                {
                    failures.Add(
                        $"{id}: albumArt expected '{expectedArt}', got '{actualArt}'.");
                }
            }

            if (expect["fields"] is JsonObject fields)
            {
                foreach (var field in fields)
                {
                    CompareField(failures, id, packet, field.Key, field.Value);
                }
            }
        }

        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
    }

    [Fact]
    public void PlaybackSpeedDefaultsToOne()
    {
        const string json = """
            {"title":"夜曲","artist":"周杰伦","album":"十一月的萧邦","isPlaying":true,"position":0,"duration":0,"commandPort":50124,"deviceName":"Pixel 9","deviceType":"Phone","osVersion":"Android 15"}
            """;

        var result = MediaStateCodec.Parse(json);

        Assert.True(result.Success);
        Assert.Equal(1.0, result.Packet!.PlaybackSpeed);
    }

    [Fact]
    public void InvalidArtworkDoesNotDropMetadata()
    {
        const string json = """
            {"title":"夜曲","artist":"周杰伦","album":"十一月的萧邦","isPlaying":true,"position":0,"duration":0,"commandPort":50124,"deviceName":"Pixel 9","deviceType":"Phone","osVersion":"Android 15","albumArt":"!!!!"}
            """;

        var result = MediaStateCodec.Parse(json);

        Assert.True(result.Success);
        Assert.Equal("base64", result.AlbumArtError);
        Assert.Null(result.Packet!.AlbumArt);
        Assert.Equal("夜曲", result.Packet.Title);
    }

    [Theory]
    [InlineData("", true)]
    [InlineData("AA==", true)]
    [InlineData("AAA=", true)]
    [InlineData("AAAA", true)]
    [InlineData("AAA", false)]
    [InlineData("AA=", false)]
    [InlineData("====", false)]
    [InlineData("A=AA", false)]
    [InlineData("AAAAAA==", true)]
    [InlineData("not base64!", false)]
    public void Base64ValidationMatchesTheSpec(string value, bool expected)
    {
        Assert.Equal(expected, MediaStateCodec.IsValidBase64(value));
    }

    private static void CompareField(
        List<string> failures,
        string id,
        MediaStatePacket packet,
        string field,
        JsonNode? expected)
    {
        if (expected is null)
        {
            return;
        }

        switch (field)
        {
            case "title":
                CompareString(failures, id, field, expected, packet.Title);
                break;
            case "artist":
                CompareString(failures, id, field, expected, packet.Artist);
                break;
            case "album":
                CompareString(failures, id, field, expected, packet.Album);
                break;
            case "isPlaying":
                CompareBool(failures, id, field, expected, packet.IsPlaying);
                break;
            case "position":
                CompareDouble(failures, id, field, expected, packet.Position);
                break;
            case "duration":
                CompareDouble(failures, id, field, expected, packet.Duration);
                break;
            case "playbackSpeed":
                CompareDouble(failures, id, field, expected, packet.PlaybackSpeed);
                break;
            case "commandPort":
                CompareInt(failures, id, field, expected, packet.CommandPort);
                break;
            case "deviceName":
                CompareString(failures, id, field, expected, packet.DeviceName);
                break;
            case "deviceType":
                CompareString(failures, id, field, expected, packet.DeviceType);
                break;
            case "osVersion":
                CompareString(failures, id, field, expected, packet.OsVersion);
                break;
            case "albumArtChunkCount":
                CompareInt(failures, id, field, expected, packet.AlbumArtChunkCount);
                break;
            case "albumArtChunkIndex":
                CompareInt(failures, id, field, expected, packet.AlbumArtChunkIndex);
                break;
            default:
                failures.Add($"{id}: unsupported expected field '{field}'.");
                break;
        }
    }

    private static void CompareString(
        List<string> failures,
        string id,
        string field,
        JsonNode expected,
        string actual)
    {
        var value = expected.GetValue<string>();
        if (!string.Equals(value, actual, StringComparison.Ordinal))
        {
            failures.Add($"{id}: {field} expected '{value}', got '{actual}'.");
        }
    }

    private static void CompareBool(
        List<string> failures,
        string id,
        string field,
        JsonNode expected,
        bool actual)
    {
        var value = expected.GetValue<bool>();
        if (value != actual)
        {
            failures.Add($"{id}: {field} expected {value}, got {actual}.");
        }
    }

    private static void CompareDouble(
        List<string> failures,
        string id,
        string field,
        JsonNode expected,
        double actual)
    {
        var value = expected.GetValue<double>();
        if (Math.Abs(value - actual) > 0.0001)
        {
            failures.Add($"{id}: {field} expected {value}, got {actual}.");
        }
    }

    private static void CompareInt(
        List<string> failures,
        string id,
        string field,
        JsonNode expected,
        int? actual)
    {
        var value = expected.GetValue<int>();
        if (actual != value)
        {
            failures.Add($"{id}: {field} expected {value}, got {actual?.ToString() ?? "null"}.");
        }
    }
}
