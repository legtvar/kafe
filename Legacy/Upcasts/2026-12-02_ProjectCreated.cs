#pragma warning disable 0618

using System;
using System.Collections.Immutable;
using Marten.Services.Json.Transformations;

namespace Kafe.Data.Events
{
    [Obsolete("Project names are stored on the project's main artifact.")]
    public sealed record LegacyProjectCreated(
        [Hrib] string ProjectId,
        [Hrib] string? OwnerId,
        CreationMethod CreationMethod,
        [Hrib] string ProjectGroupId,
        [Hrib] string? ArtifactId,
        [LocalizedString] ImmutableDictionary<string, string>? Name = null
    ) : ProjectCreated(ProjectId, OwnerId, CreationMethod, ProjectGroupId, ArtifactId);
}

namespace Kafe.Data.Events.Upcasts
{
    internal sealed class LegacyProjectCreatedUpcaster : EventUpcaster<LegacyProjectCreated, ProjectCreated>
    {
        public override string EventTypeName => "project_created";

        protected override ProjectCreated Upcast(LegacyProjectCreated oldEvent) => oldEvent;
    }
}
