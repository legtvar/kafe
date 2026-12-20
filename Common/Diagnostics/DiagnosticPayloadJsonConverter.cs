using System;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Kafe.Diagnostics;

/// <summary>
/// Uses the registered KAFE object representation for diagnostic payloads.
/// </summary>
public sealed class DiagnosticPayloadJsonConverter(KafeTypeRegistry typeRegistry) : JsonConverter<IDiagnosticPayload>
{
    public override IDiagnosticPayload Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var payload = JsonSerializer.Deserialize<KafeObject>(ref reader, options);
        return (IDiagnosticPayload)payload.Value;
    }

    public override void Write(Utf8JsonWriter writer, IDiagnosticPayload value, JsonSerializerOptions options)
    {
        JsonSerializer.Serialize(
            writer,
            new KafeObject(typeRegistry.RequireType(value.GetType()), value),
            options
        );
    }
}
