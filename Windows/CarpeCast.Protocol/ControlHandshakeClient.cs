using System.Net;
using System.Net.Sockets;
using System.Text;

namespace CarpeCast.Protocol;

public static class ControlHandshakeClient
{
    public static async Task<ControlAck?> QueryAsync(
        IPAddress address,
        int port = ControlHandshakeCodec.ControlPort,
        int timeoutMs = 1500,
        int attempts = 3,
        CancellationToken cancellationToken = default)
    {
        var endpoint = new IPEndPoint(address, port);
        var hello = Encoding.UTF8.GetBytes(ControlHandshakeCodec.BuildHello());

        using var client = new UdpClient(0);
        for (var attempt = 0; attempt < attempts; attempt++)
        {
            try
            {
                await client.SendAsync(hello, hello.Length, endpoint);
            }
            catch (SocketException)
            {
                return null;
            }

            using var timeoutCts =
                CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(timeoutMs);
            try
            {
                var result = await client.ReceiveAsync(timeoutCts.Token);
                var parsed = ControlHandshakeCodec.Parse(
                    Encoding.UTF8.GetString(result.Buffer));
                if (parsed.Success && parsed.Ack != null)
                {
                    return parsed.Ack;
                }
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
            }
            catch (SocketException)
            {
            }
        }

        return null;
    }
}
