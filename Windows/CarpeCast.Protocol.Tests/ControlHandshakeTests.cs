using System.Text.Json.Nodes;
using Xunit;

namespace CarpeCast.Protocol.Tests;

public sealed class ControlHandshakeTests
{
    [Fact]
    public void GoldenVectorsParseAsSpecified()
    {
        var failures = new List<string>();

        foreach (var vector in VectorData.Vectors("control"))
        {
            var id = VectorData.Id(vector);
            var expect = VectorData.Expect(vector);
            var expectedValid = expect["valid"]?.GetValue<bool>()
                ?? throw new InvalidOperationException($"{id} has no expect.valid.");
            var payload = vector["payload"]?.ToJsonString()
                ?? throw new InvalidOperationException($"{id} has no payload.");
            var result = ControlHandshakeCodec.Parse(payload);

            if (!expectedValid)
            {
                if (result.Success)
                {
                    failures.Add($"{id}: expected invalid, but the codec accepted it.");
                    continue;
                }

                var wanted = expect["error"]?.GetValue<string>();
                if (wanted is not null
                    && !string.Equals(wanted, result.Error, StringComparison.Ordinal))
                {
                    failures.Add($"{id}: expected error '{wanted}', got '{result.Error}'.");
                }
                continue;
            }

            if (!result.Success)
            {
                failures.Add($"{id}: expected valid, got error '{result.Error}'.");
                continue;
            }

            var expectedType = expect["type"]?.GetValue<string>();
            if (expectedType == "HELLO")
            {
                if (!result.IsHello)
                {
                    failures.Add($"{id}: expected a HELLO message.");
                }
                continue;
            }

            if (result.Ack is null)
            {
                failures.Add($"{id}: expected a HELLO_ACK message.");
                continue;
            }

            var expectedRole = expect["role"]?.GetValue<string>();
            if (expectedRole is not null
                && !string.Equals(expectedRole, result.Ack.Role, StringComparison.Ordinal))
            {
                failures.Add($"{id}: role expected '{expectedRole}', got '{result.Ack.Role}'.");
            }

            var expectedDeviceId = expect["deviceId"]?.GetValue<string>();
            if (expectedDeviceId is not null
                && !string.Equals(expectedDeviceId, result.Ack.DeviceId, StringComparison.Ordinal))
            {
                failures.Add(
                    $"{id}: deviceId expected '{expectedDeviceId}', got '{result.Ack.DeviceId}'.");
            }

            var expectedPort = expect["port"]?.GetValue<int>();
            if (expectedPort is not null && expectedPort.Value != result.Ack.Port)
            {
                failures.Add($"{id}: port expected {expectedPort}, got {result.Ack.Port}.");
            }
        }

        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
    }

    [Fact]
    public void BuildAckRoundTrips()
    {
        var json = ControlHandshakeCodec.BuildAck(
            "sender",
            "6c1f4f2e-6a0e-4b8e-9d9a-2f7a2f0c9b31",
            "Pixel 9",
            "Phone",
            "Android 15",
            50124,
            new[] { "playbackSpeed", "chunkedArt" });

        var result = ControlHandshakeCodec.Parse(json);

        Assert.True(result.Success);
        Assert.NotNull(result.Ack);
        Assert.Equal("sender", result.Ack!.Role);
        Assert.Equal(50124, result.Ack.Port);
        Assert.Equal(new[] { "playbackSpeed", "chunkedArt" }, result.Ack.Caps);
    }

    [Fact]
    public void BuildHelloParses()
    {
        var result = ControlHandshakeCodec.Parse(ControlHandshakeCodec.BuildHello());

        Assert.True(result.Success);
        Assert.True(result.IsHello);
    }
}
