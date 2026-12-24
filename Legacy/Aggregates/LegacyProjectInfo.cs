using System;
using System.Collections.Immutable;
using System.Linq;
using JasperFx.Events;
using Kafe.Data;
using Kafe.Data.Aggregates;
using Kafe.Data.Events;
using Marten.Events.Aggregation;

namespace Kafe.Legacy.Aggregates;

/// <summary>
/// The <see cref="ProjectInfo"/> aggregate from before the universal artifact and shard system.
/// </summary>
internal sealed record LegacyProjectInfo
{
    public string Id { get; init; } = Hrib.InvalidValue;
    public string ProjectGroupId { get; init; } = Hrib.InvalidValue;
    public LocalizedString? Name { get; init; }
    public LocalizedString? Description { get; init; }
    public LocalizedString? Genre { get; init; }
    public DateTimeOffset? ReleasedOn { get; init; }
    public string? AiUsageDeclaration { get; init; }
    public string? HearAboutUs { get; init; }
    public bool? IsPublishedForUnlimitedTime { get; init; }
    public string? OwnerId { get; init; }
    public CreationMethod CreationMethod { get; init; }
    public ImmutableArray<ProjectAuthorInfo> Authors { get; init; } = [];
    public ImmutableArray<ProjectArtifactInfo> Artifacts { get; init; } = [];
    public ImmutableArray<ProjectReviewInfo> Reviews { get; init; } = [];
    public Permission GlobalPermissions { get; init; }
    public bool IsLocked { get; init; }
    public DateTimeOffset CreatedAt { get; init; }

    public sealed record ProjectAuthorInfo
    {
        [Hrib]
        public required string Id { get; init; }
        public required ProjectAuthorKind Kind { get; init; }
        public ImmutableArray<string> Roles { get; init; } = [];
    }

    public sealed record ProjectArtifactInfo
    {
        [Hrib]
        public required string Id { get; init; }
        public string? BlueprintSlot { get; init; }
    }
}

internal sealed class LegacyProjectInfoProjection : SingleStreamProjection<LegacyProjectInfo, string>
{
    public static LegacyProjectInfo Create(IEvent<ProjectCreated> e)
    {
        return new LegacyProjectInfo
        {
            Id = e.Data.ProjectId,
            ProjectGroupId = e.Data.ProjectGroupId,
            OwnerId = e.Data.OwnerId,
            CreationMethod = e.Data.CreationMethod,
            Name = (e.Data as LegacyProjectCreated)?.Name,
            CreatedAt = e.Timestamp
        };
    }

    public LegacyProjectInfo Apply(ProjectInfoChanged e, LegacyProjectInfo p)
    {
        return p with
        {
            Name = e.Name ?? p.Name,
            Description = e.Description ?? p.Description,
            Genre = e.Genre ?? p.Genre,
            ReleasedOn = e.ReleasedOn ?? p.ReleasedOn,
            AiUsageDeclaration = e.AiUsageDeclaration ?? p.AiUsageDeclaration,
            HearAboutUs = e.HearAboutUs ?? p.HearAboutUs,
            IsPublishedForUnlimitedTime = e.IsPublishedForUnlimitedTime ?? p.IsPublishedForUnlimitedTime
        };
    }

    public LegacyProjectInfo Apply(ProjectAuthorAdded e, LegacyProjectInfo p)
    {
        return p with
        {
            Authors = p.Authors.Add(new LegacyProjectInfo.ProjectAuthorInfo
            {
                Id = e.AuthorId,
                Kind = e.Kind,
                Roles = e.Roles ?? []
            })
        };
    }

    public LegacyProjectInfo Apply(ProjectAuthorRemoved e, LegacyProjectInfo p)
    {
        return p with
        {
            Authors = p.Authors.Where(a => a.Id != e.AuthorId
                || (e.Kind is not null && a.Kind != e.Kind)
                || (e.Roles is not null && !a.Roles.SequenceEqual(e.Roles))).ToImmutableArray()
        };
    }

    public LegacyProjectInfo Apply(ProjectArtifactAdded e, LegacyProjectInfo p)
    {
        if (p.Artifacts.Any(a => a.Id == e.ArtifactId && a.BlueprintSlot == e.BlueprintSlot))
        {
            return p;
        }

        return p with
        {
            Artifacts = p.Artifacts.Add(new LegacyProjectInfo.ProjectArtifactInfo
            {
                Id = e.ArtifactId,
                BlueprintSlot = e.BlueprintSlot
            })
        };
    }

    public LegacyProjectInfo Apply(ProjectArtifactRemoved e, LegacyProjectInfo p)
    {
        return p with { Artifacts = p.Artifacts.Where(a => a.Id != e.ArtifactId).ToImmutableArray() };
    }

    public LegacyProjectInfo Apply(IEvent<ProjectReviewAdded> e, LegacyProjectInfo p)
    {
        return p with
        {
            Reviews = p.Reviews.Add(new ProjectReviewInfo(
                e.Data.ReviewerId,
                e.Data.Kind,
                e.Data.ReviewerRole,
                e.Data.Comment,
                e.Timestamp
            ))
        };
    }

    public LegacyProjectInfo Apply(ProjectLocked e, LegacyProjectInfo p)
    {
        return p with { IsLocked = true };
    }

    public LegacyProjectInfo Apply(ProjectUnlocked e, LegacyProjectInfo p)
    {
        return p with { IsLocked = false };
    }

    public LegacyProjectInfo Apply(ProjectGlobalPermissionsChanged e, LegacyProjectInfo p)
    {
        return p with { GlobalPermissions = e.GlobalPermissions };
    }
}
