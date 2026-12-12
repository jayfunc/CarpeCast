using System;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using CarpeCast.Models;
using CarpeCast.Protocol;
using Microsoft.Extensions.Logging;

namespace CarpeCast.Services;

public class NetworkService : INetworkService
{
    private static readonly TimeSpan AlbumArtTransferMaxAge = TimeSpan.FromSeconds(15);

    private readonly ISettingsService _settings;
    private readonly ILogger<NetworkService> _logger;
    private CancellationTokenSource? _cts;
    private UdpClient? _dataClient;
    private UdpClient? _discoveryClient;
    private UdpClient? _controlClient;
    private TaskCompletionSource<bool>? _dataReady;
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, DeviceModel> _senderCache = new();
    private readonly AlbumArtAssembler _albumArtAssembler = new();

    public IPEndPoint? ActiveEndpoint { get; set; }

    public event EventHandler<MediaStateReceivedEventArgs>? MediaStateReceived;
    public event EventHandler<SenderDiscoveredEventArgs>? SenderDiscovered;
    public event EventHandler<SenderDiscoveredEventArgs>? SenderLost;

    public NetworkService(ISettingsService settings, ILogger<NetworkService> logger)
    {
        _settings = settings;
        _logger = logger;
    }

    public void StartListening()
    {
        _logger.LogInformation("NetworkService is starting to listen...");
        StopListening();
        _cts = new CancellationTokenSource();
        _dataReady = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously);

        StartBroadcastTask(_cts.Token);
        StartDataListenerTask(_cts.Token);
        StartDiscoveryListenerTask(_cts.Token);
        StartAlbumArtCleanupTask(_cts.Token);
        StartControlListenerTask(_cts.Token);
    }

    public void StopListening()
    {
        _cts?.Cancel();
        _cts?.Dispose();
        _cts = null;
        _dataReady?.TrySetResult(false);
        _dataReady = null;

        _dataClient?.Close();
        _dataClient?.Dispose();
        _dataClient = null;

        _discoveryClient?.Close();
        _discoveryClient?.Dispose();
        _discoveryClient = null;

        _controlClient?.Close();
        _controlClient?.Dispose();
        _controlClient = null;
    }

    private int _dataPort = 0;

    private void StartBroadcastTask(CancellationToken token)
    {
        Task.Run(async () =>
        {
            var osVersion = Environment.OSVersion.Version;
            string osName = osVersion.Build >= 22000 ? "Windows 11" : "Windows 10";
            
            while (!token.IsCancellationRequested)
            {
                if (_dataPort > 0)
                {
                    byte[] message = Encoding.UTF8.GetBytes(
                        DiscoveryCodec.BuildReceiverAnnounce(_settings.DeviceName, _dataPort, osName));

                    foreach (var ni in System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces())
                    {
                        if (ni.OperationalStatus == System.Net.NetworkInformation.OperationalStatus.Up &&
                            ni.NetworkInterfaceType != System.Net.NetworkInformation.NetworkInterfaceType.Loopback)
                        {
                            foreach (var ip in ni.GetIPProperties().UnicastAddresses)
                            {
                                if (ip.Address.AddressFamily == AddressFamily.InterNetwork)
                                {
                                    try
                                    {
                                        using (var client = new UdpClient(new IPEndPoint(ip.Address, 0)))
                                        {
                                            client.EnableBroadcast = true;
                                            var endpoint = new IPEndPoint(IPAddress.Broadcast, _settings.DiscoveryPort);
                                            await client.SendAsync(message, message.Length, endpoint);
                                        }
                                    }
                                    catch { }
                                }
                            }
                        }
                    }
                }
                await Task.Delay(2000, token);
            }
        }, token);
    }

    private void StartControlListenerTask(CancellationToken token)
    {
        Task.Run(async () =>
        {
            try
            {
                _controlClient = new UdpClient(ControlHandshakeCodec.ControlPort);
                while (!token.IsCancellationRequested)
                {
                    var result = await _controlClient.ReceiveAsync();
                    var parsed = ControlHandshakeCodec.Parse(
                        Encoding.UTF8.GetString(result.Buffer));
                    if (!parsed.Success || !parsed.IsHello || _dataPort <= 0)
                    {
                        continue;
                    }

                    var osName = Environment.OSVersion.Version.Build >= 22000
                        ? "Windows 11"
                        : "Windows 10";
                    var ack = ControlHandshakeCodec.BuildAck(
                        "receiver",
                        _settings.DeviceId,
                        _settings.DeviceName,
                        "Desktop",
                        osName,
                        _dataPort,
                        new[] { "playbackSpeed", "chunkedArt", "seek" });
                    var data = Encoding.UTF8.GetBytes(ack);
                    await _controlClient.SendAsync(
                        data,
                        data.Length,
                        result.RemoteEndPoint);
                }
            }
            catch (Exception ex)
            {
                if (!token.IsCancellationRequested)
                {
                    _logger.LogWarning(ex, "Control listener stopped");
                }
            }
        }, token);
    }

    private void StartAlbumArtCleanupTask(CancellationToken token)
    {
        Task.Run(async () =>
        {
            while (!token.IsCancellationRequested)
            {
                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(5), token);
                }
                catch (OperationCanceledException)
                {
                    break;
                }

                _albumArtAssembler.Prune(DateTimeOffset.UtcNow, AlbumArtTransferMaxAge);
            }
        }, token);
    }

    private void StartDataListenerTask(CancellationToken token)
    {
        Task.Run(async () =>
        {
            _dataClient = new UdpClient(0);
            _dataPort = ((IPEndPoint)_dataClient.Client.LocalEndPoint!).Port;
            _dataReady?.TrySetResult(true);
            while (!token.IsCancellationRequested)
            {
                try
                {
                    var result = await _dataClient.ReceiveAsync();
                    var incomingEndpoint = result.RemoteEndPoint;

                    string jsonString = Encoding.UTF8.GetString(result.Buffer);
                    var parsed = MediaStateCodec.Parse(jsonString);
                    if (!parsed.Success)
                    {
                        _logger.LogDebug(
                            "Ignored media packet from {Sender}: {Error}",
                            incomingEndpoint.Address,
                            parsed.Error);
                        continue;
                    }

                    if (parsed.IsDisconnect)
                    {
                        MediaStateReceived?.Invoke(this, new MediaStateReceivedEventArgs
                        {
                            State = new MediaState(),
                            SenderIp = incomingEndpoint.Address.ToString(),
                            SenderEndpoint = incomingEndpoint,
                            IsDisconnect = true
                        });
                        continue;
                    }

                    if (parsed.IsIgnored)
                    {
                        continue;
                    }

                    var packet = parsed.Packet!;
                    if (parsed.AlbumArtError is not null)
                    {
                        _logger.LogWarning(
                            "Ignored invalid album art from {Sender}: {Error}",
                            incomingEndpoint.Address,
                            parsed.AlbumArtError);
                    }

                    string? albumArt = packet.AlbumArt;
                    if (packet.AlbumArtTransferId is not null)
                    {
                        var now = DateTimeOffset.UtcNow;
                        var assembly = _albumArtAssembler.Add(
                            incomingEndpoint.Address.ToString(),
                            packet,
                            now);
                        if (assembly.Completed)
                        {
                            albumArt = assembly.AlbumArt;
                        }
                        else
                        {
                            albumArt = null;
                            if (assembly.Error is not null)
                            {
                                _logger.LogWarning(
                                    "Album art chunk transfer failed from {Sender}: {Error}",
                                    incomingEndpoint.Address,
                                    assembly.Error);
                            }
                        }
                    }

                    var state = new MediaState
                    {
                        Title = packet.Title,
                        Artist = packet.Artist,
                        Album = packet.Album,
                        AlbumArtBase64 = albumArt,
                        IsPlaying = packet.IsPlaying,
                        Position = packet.Position,
                        Duration = packet.Duration,
                        PlaybackSpeed = packet.PlaybackSpeed,
                        RemoteDeviceName = packet.DeviceName,
                        RemoteDeviceType = packet.DeviceType,
                        RemoteOsVersion = packet.OsVersion
                    };

                    MediaStateReceived?.Invoke(this, new MediaStateReceivedEventArgs
                    {
                        State = state,
                        CommandPort = packet.CommandPort,
                        SenderIp = incomingEndpoint.Address.ToString(),
                        SenderEndpoint = incomingEndpoint
                    });
                }
                catch
                {
                    // Ignore bad packets or task cancellation
                }
            }
        }, token);
    }

    private void StartDiscoveryListenerTask(CancellationToken token)
    {
        Task.Run(async () =>
        {
            try
            {
                _discoveryClient = new UdpClient(_settings.SenderDiscoveryPort);
                while (!token.IsCancellationRequested)

                {
                    var result = await _discoveryClient.ReceiveAsync();
                    string message = Encoding.UTF8.GetString(result.Buffer);
                    if (!DiscoveryCodec.TryParse(
                            message,
                            DiscoveryCodec.SenderPrefix,
                            out var announce,
                            out _))
                    {
                        continue;
                    }

                    string ip = result.RemoteEndPoint.Address.ToString();
                    var device = new DeviceModel
                    {
                        IPAddress = ip,
                        DeviceName = announce!.Name,
                        CommandPort = announce.Port,
                        DeviceType = announce.DeviceType,
                        OsVersion = announce.OsVersion,
                        LastSeen = DateTime.Now
                    };

                    bool isNew = !_senderCache.ContainsKey(ip);
                    _senderCache[ip] = device;

                    if (isNew)
                    {
                        SenderDiscovered?.Invoke(this, new SenderDiscoveredEventArgs { Sender = device });
                    }
                }
            }
            catch { }
        }, token);

        Task.Run(async () =>
        {
            while (!token.IsCancellationRequested)
            {
                var now = DateTime.Now;
                foreach (var kvp in _senderCache)
                {
                    if ((now - kvp.Value.LastSeen).TotalSeconds > 5)
                    {
                        if (_senderCache.TryRemove(kvp.Key, out var removedDevice))
                        {
                            SenderLost?.Invoke(this, new SenderDiscoveredEventArgs { Sender = removedDevice });
                        }
                    }
                }
                await Task.Delay(1000, token);
            }
        }, token);
    }

    public async Task SendCommandAsync(string command)
    {
        if (ActiveEndpoint != null)
        {
            await SendCommandToEndpointAsync(command, ActiveEndpoint);
        }
    }

    public async Task SendSeekAsync(long positionMs)
    {
        await SendCommandAsync(ControlCommandCodec.BuildSeek(Math.Max(0, positionMs)));
    }

    public Task<ControlAck?> QueryControlAsync(
        string host,
        int timeoutMs = 1500,
        int attempts = 3)
    {
        if (!IPAddress.TryParse(host, out var address))
        {
            return Task.FromResult<ControlAck?>(null);
        }

        return ControlHandshakeClient.QueryAsync(address, timeoutMs: timeoutMs, attempts: attempts);
    }

    public async Task SendCommandToEndpointAsync(string command, IPEndPoint endpoint)
    {
        var ready = _dataReady;
        if (ready != null)
        {
            await Task.WhenAny(ready.Task, Task.Delay(2000));
        }

        if (_dataClient != null)
        {
            try
            {
                byte[] data = Encoding.UTF8.GetBytes(command);
                await _dataClient.SendAsync(data, data.Length, endpoint);
            }
            catch { }
        }
    }

    public void DisconnectLocal()
    {
        MediaStateReceived?.Invoke(this, new MediaStateReceivedEventArgs
        {
            State = new MediaState(),
            IsDisconnect = true
        });
    }
}
