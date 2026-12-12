using Xunit;

namespace CarpeCast.Protocol.Tests;

public sealed class CoverageTests
{
    [Fact]
    public void EveryVectorKindHasAConsumer()
    {
        var kinds = VectorData.Vectors()
            .Select(VectorData.Kind)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(kind => kind, StringComparer.Ordinal)
            .ToArray();

        Assert.Equal(
            new[]
            {
                "chunk-sequence",
                "command",
                "control",
                "discovery.receiver",
                "discovery.sender",
                "media-state",
                "raw"
            },
            kinds);
    }
}
