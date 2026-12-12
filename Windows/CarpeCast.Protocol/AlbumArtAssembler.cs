namespace CarpeCast.Protocol;

public sealed record AlbumArtAssemblyResult
{
    public bool Completed { get; init; }
    public string? AlbumArt { get; init; }
    public string? Error { get; init; }
}

public sealed class AlbumArtAssembler
{
    private sealed class Transfer
    {
        public required int Count { get; init; }
        public Dictionary<int, string> Parts { get; } = [];
        public DateTimeOffset LastSeen { get; set; }
    }

    private readonly Dictionary<string, Transfer> _transfers = new(StringComparer.Ordinal);
    private readonly object _gate = new();

    public AlbumArtAssemblyResult Add(
        string senderKey,
        MediaStatePacket packet,
        DateTimeOffset now)
    {
        if (packet.AlbumArtTransferId is not { Length: > 0 and <= 128 } transferId
            || !MediaStateCodec.IsPrintableAscii(transferId)
            || packet.AlbumArtChunkIndex is not int index
            || packet.AlbumArtChunkCount is not int count
            || packet.AlbumArtChunk is not string chunk
            || count is < 1 or > MediaStateCodec.MaxChunkCount
            || index < 0
            || index >= count)
        {
            return new AlbumArtAssemblyResult { Error = "chunk" };
        }

        lock (_gate)
        {
            var key = senderKey + ":" + transferId;
            if (!_transfers.TryGetValue(key, out var transfer) || transfer.Count != count)
            {
                transfer = new Transfer { Count = count };
                _transfers[key] = transfer;
            }

            transfer.Parts[index] = chunk;
            transfer.LastSeen = now;

            if (transfer.Parts.Count != count)
            {
                return new AlbumArtAssemblyResult();
            }

            var assembled = string.Concat(
                Enumerable.Range(0, count).Select(partIndex => transfer.Parts[partIndex]));
            _transfers.Remove(key);

            if (!MediaStateCodec.IsValidBase64(assembled))
            {
                return new AlbumArtAssemblyResult { Error = "base64" };
            }

            return new AlbumArtAssemblyResult
            {
                Completed = true,
                AlbumArt = assembled
            };
        }
    }

    public void Prune(DateTimeOffset now, TimeSpan maxAge)
    {
        if (maxAge <= TimeSpan.Zero)
        {
            return;
        }

        lock (_gate)
        {
            var expired = _transfers
                .Where(pair => now - pair.Value.LastSeen > maxAge)
                .Select(pair => pair.Key)
                .ToArray();
            foreach (var key in expired)
            {
                _transfers.Remove(key);
            }
        }
    }
}
