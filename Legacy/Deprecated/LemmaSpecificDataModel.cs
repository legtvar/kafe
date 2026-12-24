using System;
using System.Collections.Immutable;

namespace Kafe.Data.Events
{
    [Obsolete("ProjectInfo no longer contains author references. Use the artifact property system instead.")]
    public record ProjectAuthorAdded(
        [Hrib]
        string ProjectId,
        [Hrib]
        string AuthorId,
        ProjectAuthorKind Kind,
        ImmutableArray<string>? Roles = null
    );

    [Obsolete("ProjectInfo no longer contains author references. Use the artifact property system instead.")]
    public record ProjectAuthorRemoved(
        [Hrib]
        string ProjectId,
        [Hrib]
        string AuthorId,
        ProjectAuthorKind? Kind = null,
        ImmutableArray<string>? Roles = null
    );

    [Obsolete("ProjectInfo no longer contains metadata. Use the artifact property system instead.")]
    public record ProjectInfoChanged(
        [Hrib]
        string ProjectId,
        [LocalizedString]
        ImmutableDictionary<string, string>? Name = null,
        [LocalizedString]
        ImmutableDictionary<string, string>? Description = null,
        DateTimeOffset? ReleasedOn = null,
        [LocalizedString] ImmutableDictionary<string, string>? Genre = null,
        string? AiUsageDeclaration = null,
        string? HearAboutUs = null,
        bool? IsPublishedForUnlimitedTime = null
    );

    [Obsolete("Use ProjectArtifactSet instead.")]
    public record ProjectArtifactAdded(
        [Hrib]
        string ProjectId,
        [Hrib]
        string ArtifactId,
        string? BlueprintSlot
    );

    [Obsolete("Projects now wrap a single artifact instead of referencing artifacts through blueprint slots.")]
    public record ProjectArtifactRemoved(
        [Hrib]
        string ProjectId,
        [Hrib]
        string ArtifactId
    );
}
