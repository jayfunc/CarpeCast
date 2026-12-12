using System.Text.Json.Nodes;
using Xunit;

namespace CarpeCast.Protocol.Tests;

public sealed class DiscoveryTests
{
    [Fact]
    public void GoldenVectorsParseAsSpecified()
    {
        var failures = new List<string>();

        foreach (var vector in VectorData.Vectors("discovery.receiver", "discovery.sender"))
        {
            var id = VectorData.Id(vector);
            var kind = VectorData.Kind(vector);
            var prefix = kind == "discovery.receiver"
                ? DiscoveryCodec.ReceiverPrefix
                : DiscoveryCodec.SenderPrefix;
            var expect = VectorData.Expect(vector);
            var expectedValid = expect["valid"]?.GetValue<bool>()
                ?? throw new InvalidOperationException($"{id} has no expect.valid.");
            var text = vector["payload"]?.GetValue<string>()
                ?? throw new InvalidOperationException($"{id} has no string payload.");

            var parsed = DiscoveryCodec.TryParse(text, prefix, out var announce, out var error);
            if (expectedValid)
            {
                if (!parsed)
                {
                    failures.Add($"{id}: expected valid, got error '{error}'.");
                    continue;
                }

                if (expect["parsed"] is JsonObject expected)
                {
                    Compare(failures, id, "prefix", expected["prefix"], announce!.Prefix);
                    Compare(failures, id, "name", expected["name"], announce!.Name);
                    Compare(failures, id, "port", expected["port"], announce!.Port);
                    Compare(failures, id, "deviceType", expected["deviceType"], announce!.DeviceType);
                    Compare(failures, id, "osVersion", expected["osVersion"], announce!.OsVersion);
                }
            }
            else if (parsed)
            {
                failures.Add($"{id}: expected invalid, but the codec accepted it.");
            }
            else
            {
                var wanted = expect["error"]?.GetValue<string>();
                if (wanted is not null && !string.Equals(wanted, error, StringComparison.Ordinal))
                {
                    failures.Add($"{id}: expected error '{wanted}', got '{error}'.");
                }
            }
        }

        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
    }

    [Fact]
    public void BuildReceiverAnnounceSanitizesColonInName()
    {
        var wire = DiscoveryCodec.BuildReceiverAnnounce("Jay:PC", 51234, "Windows 11");

        Assert.True(DiscoveryCodec.TryParse(
            wire,
            DiscoveryCodec.ReceiverPrefix,
            out var announce,
            out var error));
        Assert.Null(error);
        Assert.NotNull(announce);
        Assert.Equal("Jay-PC", announce!.Name);
        Assert.Equal(51234, announce.Port);
        Assert.Equal("Desktop", announce.DeviceType);
    }

    [Fact]
    public void BuildSenderAnnounceRoundTrips()
    {
        var wire = DiscoveryCodec.BuildSenderAnnounce(
            "客厅平板",
            50129,
            "Tablet",
            "Android 14");

        Assert.True(DiscoveryCodec.TryParse(
            wire,
            DiscoveryCodec.SenderPrefix,
            out var announce,
            out var error));
        Assert.Null(error);
        Assert.Equal("客厅平板", announce!.Name);
        Assert.Equal(50129, announce.Port);
        Assert.Equal("Tablet", announce.DeviceType);
    }

    private static void Compare(
        List<string> failures,
        string id,
        string field,
        JsonNode? expected,
        string actual)
    {
        if (expected is null)
        {
            return;
        }

        var value = expected.GetValue<string>();
        if (!string.Equals(value, actual, StringComparison.Ordinal))
        {
            failures.Add($"{id}: {field} expected '{value}', got '{actual}'.");
        }
    }

    private static void Compare(
        List<string> failures,
        string id,
        string field,
        JsonNode? expected,
        int actual)
    {
        if (expected is null)
        {
            return;
        }

        var value = expected.GetValue<int>();
        if (value != actual)
        {
            failures.Add($"{id}: {field} expected {value}, got {actual}.");
        }
    }
}
