using System;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Kafe;

[JsonConverter(typeof(ArtifactReferenceJsonConverter))]
[StaticKafeType]
public record ArtifactReference(
    Hrib ArtifactId
) : IScalar
{
    public static string Moniker => "artifact-ref";

    public static LocalizedString Title { get; } = LocalizedString.Create(
        (Const.InvariantCulture, "Artifact reference"),
        (Const.CzechCulture, "Odkaz na artefakt")
    );
}

public sealed class ArtifactReferenceJsonConverter : JsonConverter<ArtifactReference>
{
    public override ArtifactReference Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var hrib = JsonSerializer.Deserialize<Hrib?>(ref reader, options)
            ?? throw new JsonException("An artifact reference may never be null.");
        if (hrib.IsInvalid || hrib.IsEmpty)
        {
            throw new JsonException("An empty or invalid HRIB is not a valid artifact reference.");
        }

        return new(hrib);
    }

    public override void Write(Utf8JsonWriter writer, ArtifactReference value, JsonSerializerOptions options)
    {
        if (value.ArtifactId.IsInvalid || value.ArtifactId.IsEmpty)
        {
            throw new JsonException("An empty or invalid HRIB is not a valid artifact reference.");
        }

        JsonSerializer.Serialize(writer, value.ArtifactId.ToString(throwOnInvalidAndEmpty: false), options);
    }
}
