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

    [Fact]
    public async Task ClientReturnsAckFromResponder()
    {
        using var server = new System.Net.Sockets.UdpClient(
            new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, 0));
        var port = ((System.Net.IPEndPoint)server.Client.LocalEndPoint!).Port;
        var ackJson = ControlHandshakeCodec.BuildAck(
            "sender",
            "6c1f4f2e-6a0e-4b8e-9d9a-2f7a2f0c9b31",
            "Pixel 9",
            "Phone",
            "Android 15",
            50124,
            new[] { "chunkedArt" });

        var responder = Task.Run(async () =>
        {
            var request = await server.ReceiveAsync();
            Assert.True(ControlHandshakeCodec.Parse(
                System.Text.Encoding.UTF8.GetString(request.Buffer)).IsHello);
            var reply = System.Text.Encoding.UTF8.GetBytes(ackJson);
            await server.SendAsync(reply, reply.Length, request.RemoteEndPoint);
        });

        var ack = await ControlHandshakeClient.QueryAsync(
            System.Net.IPAddress.Loopback,
            port: port,
            timeoutMs: 2000,
            attempts: 1);

        await responder;
        Assert.NotNull(ack);
        Assert.Equal("sender", ack!.Role);
        Assert.Equal("Pixel 9", ack.Name);
        Assert.Equal(50124, ack.Port);
    }

    [Fact]
    public async Task ClientReturnsNullWhenNoResponder()
    {
        using var server = new System.Net.Sockets.UdpClient(
            new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, 0));
        var port = ((System.Net.IPEndPoint)server.Client.LocalEndPoint!).Port;

        var ack = await ControlHandshakeClient.QueryAsync(
            System.Net.IPAddress.Loopback,
            port: port,
            timeoutMs: 100,
            attempts: 1);

        Assert.Null(ack);
    }
}
