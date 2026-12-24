using System;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Kafe.Diagnostics;

/// <summary>
/// Serializes a diagnostic parameter path and its expression root type.
/// </summary>
public sealed class DiagnosticParameterPathJsonConverter(KafeTypeRegistry typeRegistry) : JsonConverter<DiagnosticParameterPath>
{
    public override DiagnosticParameterPath Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        using var document = JsonDocument.ParseValue(ref reader);
        var root = document.RootElement;
        var type = root.GetProperty("Type").Deserialize<KafeType>(options);
        if (!typeRegistry.TryGetDotnetType(type, out var rootType)
            || rootType is null)
        {
            throw new JsonException($"The diagnostic parameter root type '{type}' is not registered.");
        }

        var pointer = root.GetProperty("Pointer").GetString()
            ?? throw new JsonException("A diagnostic parameter pointer cannot be null.");
        return DiagnosticParameterPath.FromJsonPointer(rootType, pointer);
    }

    public override void Write(Utf8JsonWriter writer, DiagnosticParameterPath value, JsonSerializerOptions options)
    {
        writer.WriteStartObject();
        writer.WritePropertyName("Type");
        JsonSerializer.Serialize(writer, typeRegistry.RequireType(value.RootType), options);
        writer.WriteString("Pointer", value.ToJsonPointer(options));
        writer.WriteEndObject();
    }
}
