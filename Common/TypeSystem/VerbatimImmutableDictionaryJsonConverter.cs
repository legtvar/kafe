using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Kafe;

/// <summary>
/// Serializes immutable dictionaries while preserving original key casing.
/// </summary>
public sealed class VerbatimImmutableDictionaryJsonConverter<TValue>
    : JsonConverter<ImmutableDictionary<string, TValue>>
{
    public override ImmutableDictionary<string, TValue> Read(
        ref Utf8JsonReader reader,
        Type typeToConvert,
        JsonSerializerOptions options)
    {
        var dictionaryOptions = new JsonSerializerOptions(options)
        {
            DictionaryKeyPolicy = null
        };
        var dictionary = JsonSerializer.Deserialize<Dictionary<string, TValue>>(ref reader, dictionaryOptions);
        return dictionary?.ToImmutableDictionary() ?? ImmutableDictionary<string, TValue>.Empty;
    }

    public override void Write(
        Utf8JsonWriter writer,
        ImmutableDictionary<string, TValue> value,
        JsonSerializerOptions options)
    {
        var dictionaryOptions = new JsonSerializerOptions(options)
        {
            DictionaryKeyPolicy = null
        };
        JsonSerializer.Serialize(
            writer,
            value.ToDictionary(pair => pair.Key, pair => pair.Value),
            dictionaryOptions);
    }
}
