using System.Text.Json.Nodes;
using Xunit;

namespace CarpeCast.Protocol.Tests;

public sealed class ChunkTests
{
    [Fact]
    public void GoldenSequencesAssembleAsSpecified()
    {
        var failures = new List<string>();

        foreach (var vector in VectorData.Vectors("chunk-sequence"))
        {
            var id = VectorData.Id(vector);
            var expect = VectorData.Expect(vector);
            var expectedValid = expect["valid"]?.GetValue<bool>()
                ?? throw new InvalidOperationException($"{id} has no expect.valid.");
            var chunkCount = vector["chunkCount"]?.GetValue<int>()
                ?? throw new InvalidOperationException($"{id} has no chunkCount.");

            if (chunkCount is < 1 or > MediaStateCodec.MaxChunkCount)
            {
                RecordResult(failures, id, expect, expectedValid, "chunk", null);
                continue;
            }

            var baseId = vector["base"]?.GetValue<string>()
                ?? throw new InvalidOperationException($"{id} has no base.");
            var baseObject = VectorData.Base(baseId);
            var transferId = vector["transferId"]?.GetValue<string>()
                ?? throw new InvalidOperationException($"{id} has no transferId.");
            var assembler = new AlbumArtAssembler();
            string? assembled = null;
            string? sequenceError = null;

            foreach (var node in vector["chunks"]?.AsArray()
                ?? throw new InvalidOperationException($"{id} has no chunks."))
            {
                var chunk = node?.AsObject()
                    ?? throw new InvalidOperationException($"{id} has a non-object chunk.");
                var packetObject = baseObject.DeepClone().AsObject();
                packetObject["albumArtTransferId"] = transferId;
                packetObject["albumArtChunkIndex"] = chunk["index"]!.GetValue<int>();
                packetObject["albumArtChunkCount"] = chunkCount;
                packetObject["albumArtChunk"] = chunk["data"]!.GetValue<string>();

                if (vector["omitFields"] is JsonArray omitFields)
                {
                    foreach (var field in omitFields)
                    {
                        packetObject.Remove(field!.GetValue<string>());
                    }
                }

                var parse = MediaStateCodec.Parse(packetObject.ToJsonString());
                if (!parse.Success)
                {
                    sequenceError = parse.Error;
                    break;
                }

                var assembly = assembler.Add(
                    "test-sender",
                    parse.Packet!,
                    DateTimeOffset.UnixEpoch);
                if (assembly.Error is not null)
                {
                    sequenceError = assembly.Error;
                    break;
                }
                if (assembly.Completed)
                {
                    assembled = assembly.AlbumArt;
                    break;
                }
            }

            RecordResult(failures, id, expect, expectedValid, sequenceError, assembled);
        }

        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
    }

    [Fact]
    public void IncompleteTransfersExpire()
    {
        var assembler = new AlbumArtAssembler();
        var start = DateTimeOffset.UnixEpoch;
        var first = new MediaStatePacket
        {
            AlbumArtTransferId = "expire-test",
            AlbumArtChunkIndex = 0,
            AlbumArtChunkCount = 2,
            AlbumArtChunk = "QUJD"
        };
        var second = first with
        {
            AlbumArtChunkIndex = 1,
            AlbumArtChunk = "REVG"
        };

        Assert.False(assembler.Add("sender", first, start).Completed);
        assembler.Prune(start.AddSeconds(16), TimeSpan.FromSeconds(15));
        Assert.False(assembler.Add("sender", second, start.AddSeconds(16)).Completed);
    }

    private static void RecordResult(
        List<string> failures,
        string id,
        JsonObject expect,
        bool expectedValid,
        string? error,
        string? assembled)
    {
        if (expectedValid)
        {
            if (error is not null)
            {
                failures.Add($"{id}: expected a complete transfer, got error '{error}'.");
                return;
            }

            var wanted = expect["albumArt"]?.GetValue<string>();
            if (wanted is not null && !string.Equals(wanted, assembled, StringComparison.Ordinal))
            {
                failures.Add($"{id}: assembled albumArt does not match.");
            }
            return;
        }

        var expectedError = expect["error"]?.GetValue<string>();
        if (error is null)
        {
            failures.Add($"{id}: expected an invalid transfer, but assembly completed.");
            return;
        }

        if (expectedError is not null
            && !string.Equals(expectedError, error, StringComparison.Ordinal))
        {
            failures.Add($"{id}: expected error '{expectedError}', got '{error}'.");
        }
    }
}
