using System;

namespace Kafe.Data;

public record PlaylistEntry
{
    public const string DefaultPropertyName = "Film";

    public PlaylistEntry(Hrib ArtifactId, string PropertyName)
    {
        if (ArtifactId.IsInvalid || ArtifactId.IsEmpty)
        {
            throw new ArgumentException("An empty or invalid HRIB is not a valid playlist artifact.", nameof(ArtifactId));
        }
        if (string.IsNullOrWhiteSpace(PropertyName)
            || PropertyName.Contains('.', StringComparison.Ordinal)
            || PropertyName.Contains('/', StringComparison.Ordinal))
        {
            throw new ArgumentException("A playlist property name must be a non-empty property key, not a path.", nameof(PropertyName));
        }

        this.ArtifactId = ArtifactId;
        this.PropertyName = PropertyName;
    }

    public Hrib ArtifactId { get; }

    public string PropertyName { get; }
}
