using System.Text.Json.Nodes;

namespace CarpeCast.Protocol.Tests;

internal static class VectorData
{
    private static readonly Lazy<Data> LazyData = new(Load);

    public static IReadOnlyList<JsonObject> Vectors(params string[] kinds)
    {
        if (kinds.Length == 0)
        {
            return LazyData.Value.Vectors;
        }

        return LazyData.Value.Vectors
            .Where(vector => kinds.Contains(Kind(vector), StringComparer.Ordinal))
            .ToArray();
    }

    public static JsonObject Base(string id)
    {
        if (!LazyData.Value.Bases.TryGetValue(id, out var value))
        {
            throw new InvalidOperationException($"Unknown vector base '{id}'.");
        }

        return value;
    }

    public static string Id(JsonObject vector)
        => vector["id"]?.GetValue<string>() ?? "(missing id)";

    public static string Kind(JsonObject vector)
        => vector["kind"]?.GetValue<string>() ?? string.Empty;

    public static JsonObject Expect(JsonObject vector)
        => vector["expect"]?.AsObject()
           ?? throw new InvalidOperationException($"{Id(vector)} has no expect object.");

    public static string PayloadText(JsonObject vector)
    {
        var payload = vector["payload"]
            ?? throw new InvalidOperationException($"{Id(vector)} has no payload.");
        return payload is JsonValue value
            ? value.GetValue<string>()
            : payload.ToJsonString();
    }

    private static Data Load()
    {
        var directory = Path.Combine(AppContext.BaseDirectory, "vectors");
        if (!Directory.Exists(directory))
        {
            throw new DirectoryNotFoundException(
                $"Protocol vectors were not copied to {directory}.");
        }

        var vectors = new List<JsonObject>();
        var bases = new Dictionary<string, JsonObject>(StringComparer.Ordinal);

        foreach (var path in Directory.GetFiles(directory, "*.json").OrderBy(path => path, StringComparer.Ordinal))
        {
            var root = JsonNode.Parse(File.ReadAllText(path))?.AsObject()
                ?? throw new InvalidDataException($"{path} is not a JSON object.");
            if (root["bases"] is JsonObject fileBases)
            {
                foreach (var pair in fileBases)
                {
                    if (pair.Value is JsonObject value)
                    {
                        bases[pair.Key] = value;
                    }
                }
            }

            var vectorArray = root["vectors"]?.AsArray()
                ?? throw new InvalidDataException($"{path} has no vectors array.");
            foreach (var node in vectorArray)
            {
                if (node is JsonObject vector)
                {
                    vectors.Add(vector);
                }
            }
        }

        return new Data(vectors, bases);
    }

    private sealed record Data(
        IReadOnlyList<JsonObject> Vectors,
        IReadOnlyDictionary<string, JsonObject> Bases);
}
