using System.Text.Json.Nodes;
using Xunit;

namespace CarpeCast.Protocol.Tests;

public sealed class CommandTests
{
    [Fact]
    public void GoldenCommandsParseAsSpecified()
    {
        var failures = new List<string>();

        foreach (var vector in VectorData.Vectors("command"))
        {
            var id = VectorData.Id(vector);
            var expect = VectorData.Expect(vector);
            var expectedValid = expect["valid"]?.GetValue<bool>()
                ?? throw new InvalidOperationException($"{id} has no expect.valid.");
            var text = vector["payload"]?.GetValue<string>()
                ?? throw new InvalidOperationException($"{id} has no string payload.");
            var result = ControlCommandCodec.Parse(text);

            if (!expectedValid)
            {
                if (result.Success)
                {
                    failures.Add($"{id}: expected invalid, but the codec accepted it.");
                    continue;
                }

                var wanted = expect["error"]?.GetValue<string>();
                if (wanted is not null && !string.Equals(wanted, result.Error, StringComparison.Ordinal))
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

            var expectedIgnored = expect["ignored"]?.GetValue<bool>() ?? false;
            if (expectedIgnored != result.Ignored)
            {
                failures.Add($"{id}: ignored expected {expectedIgnored}, got {result.Ignored}.");
                continue;
            }

            if (expectedIgnored)
            {
                continue;
            }

            if (result.Command is null)
            {
                failures.Add($"{id}: successful parse returned no command.");
                continue;
            }

            if (expect["parsed"] is JsonObject parsed)
            {
                var expectedName = parsed["name"]?.GetValue<string>();
                if (expectedName is not null
                    && !string.Equals(expectedName, result.Command.Name, StringComparison.Ordinal))
                {
                    failures.Add(
                        $"{id}: name expected '{expectedName}', got '{result.Command.Name}'.");
                }

                if (parsed["positionMs"] is JsonValue positionValue)
                {
                    var expectedPosition = positionValue.GetValue<long>();
                    if (result.Command.PositionMs != expectedPosition)
                    {
                        failures.Add(
                            $"{id}: positionMs expected {expectedPosition}, " +
                            $"got {result.Command.PositionMs?.ToString() ?? "null"}.");
                    }
                }
            }
        }

        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
    }

    [Fact]
    public void SeekBuilderRoundTrips()
    {
        var result = ControlCommandCodec.Parse(ControlCommandCodec.BuildSeek(1234));

        Assert.True(result.Success);
        Assert.NotNull(result.Command);
        Assert.Equal("SEEK", result.Command!.Name);
        Assert.Equal(1234, result.Command.PositionMs);
    }

    [Fact]
    public void SeekBuilderRejectsNegativeValues()
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => ControlCommandCodec.BuildSeek(-1));
    }
}
