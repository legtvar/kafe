using Kafe.Diagnostics;
using Kafe.Data.Aggregates;
using Kafe.Data.Events;
using Kafe.Data.Metadata;
using Marten;
using Marten.Linq;
using Marten.Linq.MatchesSql;
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Data;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Kafe.Data.Diagnostics;
using Kafe.Data.Documents;

namespace Kafe.Data.Services;

public class ProjectService(
    IDocumentSession db,
    AccountService accountService,
    ArtifactService artifactService,
    EntityMetadataProvider entityMetadataProvider
)
{
    public const long LicenseFileMaxFileLength = 10L << 20;

    public async Task<Err<ProjectInfo>> Upsert(
        ProjectInfo project,
        Hrib? ownerId = null,
        ExistingEntityHandling existingEntityHandling = ExistingEntityHandling.Upsert,
        bool shouldOverrideLock = false,
        CancellationToken token = default
    )
    {
        var idErr = Hrib.TryParseValid(project.Id, shouldReplaceEmpty: true);
        if (idErr.HasError)
        {
            return new Err<ProjectInfo>(idErr.Diagnostic).ForParameter(p => p.Id);
        }

        var id = idErr.Value;

        if (id.IsEmpty)
        {
            id = Hrib.Create();
        }

        var existingErr = (await Load(id, token)).HandleExistingEntity(existingEntityHandling);
        if (existingErr is { HasError: true, Diagnostic.Payload: not EntityNotCreatedDiagnostic })
        {
            return existingErr;
        }

        var groupErr = await db.KafeLoadAsync<ProjectGroupInfo>(project.ProjectGroupId, token);
        if (groupErr.HasError)
        {
            return groupErr.Diagnostic;
        }

        var group = groupErr.Value;

        var artifactIdErr = project.ArtifactId is null or Hrib.EmptyValue
            ? new Err<Hrib>(Hrib.Empty)
            : Hrib.TryParseValid(project.ArtifactId);
        if (artifactIdErr.HasError)
        {
            return new Err<ProjectInfo>(artifactIdErr.Diagnostic).ForParameter(p => p.ArtifactId);
        }

        var artifactId = artifactIdErr.Value;

        Err<ArtifactInfo> artifactErr;
        if (artifactId.IsEmpty)
        {
            artifactErr = await artifactService.Upsert(ArtifactInfo.Create(), token);
        }
        else
        {
            artifactErr = await artifactService.Load(artifactId, token);
        }

        if (artifactErr.HasError)
        {
            return new Err<ProjectInfo>(artifactErr.Diagnostic).ForParameter(p => p.ArtifactId);
        }

        artifactId = artifactErr.Value.Id;

        if (existingErr is { HasError: true, Diagnostic.Payload: EntityNotCreatedDiagnostic })
        {
            var created = new ProjectCreated(
                ProjectId: id.ToString(),
                ArtifactId: artifactId.ToString(),
                OwnerId: ownerId?.ToString(),
                CreationMethod: CreationMethod.Api,
                ProjectGroupId: group.Id
            );
            db.Events.KafeStartStream<ProjectInfo>(id, created);
            await db.SaveChangesAsync(token);
            existingErr = await db.Events.KafeAggregateStream<ProjectInfo>(id, token: token);
        }

        if (existingErr.HasError)
        {
            return existingErr.Diagnostic;
        }

        var existing = existingErr.Value;

        if (existing.IsLocked && !shouldOverrideLock)
        {
            return Err.Fail(new EntityLockedDiagnostic(typeof(ProjectInfo), [id]));
        }

        var eventStream = await db.Events.FetchForExclusiveWriting<ProjectInfo>(id.ToString(), token);

        if (project.IsLocked != existing.IsLocked)
        {
            eventStream.AppendOne(
                project.IsLocked
                    ? new ProjectLocked(id.ToString())
                    : new ProjectUnlocked(id.ToString())
            );
        }

        if (existing.ArtifactId != artifactId.ToString())
        {
            eventStream.AppendOne(
                new ProjectArtifactSet(id.ToString(), artifactId.ToString())
            );
        }

        await db.SaveChangesAsync(token);

        if (ownerId is not null)
        {
            await accountService.AddPermissions(
                ownerId,
                [(id, Permission.Read | Permission.Write | Permission.Append | Permission.Inspect)],
                token
            );
        }

        return await db.Events.KafeAggregateStream<ProjectInfo>(id, token: token);
    }

    /// <summary>
    /// Filter of projects.
    /// </summary>
    /// <param name="AccessingAccountId">
    /// <list type="bullet">
    /// <item> If null, doesn't filter by account access at all.</item>
    /// <item>
    ///     If <see cref="Hrib.Empty"/> assumes the account is an anonymous user
    ///     and filters only by global permissions.
    /// </item>
    /// <item> If <see cref="Hrib.Invalid"/>, throws an exception. </item>
    /// </list>
    /// </param>
    public record ProjectFilter(
        Hrib? ProjectGroupId = null,
        Hrib? OrganizationId = null,
        Hrib? AccessingAccountId = null
    );

    public async Task<ImmutableArray<ProjectDetail>> List(
        ProjectFilter? filter = null,
        string? sort = null,
        CancellationToken token = default
    )
    {
        filter ??= new ProjectFilter();

        var query = db.Query<ProjectDetail>();

        if (filter.AccessingAccountId is not null)
        {
            query = (IMartenQueryable<ProjectDetail>)query
                .WhereAccountHasPermission(
                    db.DocumentStore.Options.Schema,
                    Permission.Read,
                    filter.AccessingAccountId
                );
        }

        if (filter.ProjectGroupId is not null)
        {
            query = (IMartenQueryable<ProjectDetail>)query
                .Where(e => e.ProjectGroupId == filter.ProjectGroupId.ToString());
        }

        if (filter.OrganizationId is not null)
        {
            var sql =
                $"""
                 (
                     SELECT g.data ->> 'OrganizationId'
                     FROM {db.DocumentStore.Options.Schema.For<ProjectGroupInfo>()} AS g
                     WHERE g.id = d.data ->> 'ProjectGroupId'
                 ) = ?
                 """;
            query = (IMartenQueryable<ProjectDetail>)query
                .Where(p => p.MatchesSql(sql, filter.OrganizationId.ToString()));
        }

        if (!string.IsNullOrEmpty(sort))
        {
            query = (IMartenQueryable<ProjectDetail>)query.OrderBySortString(entityMetadataProvider, sort);
        }

        var results = (await query.ToListAsync(token)).ToImmutableArray();
        return results;
    }

    public async Task<Err<ProjectInfo>> Load(Hrib id, CancellationToken token = default)
    {
        return await db.KafeLoadAsync<ProjectInfo>(id, token);
    }

    public async Task<ImmutableArray<ProjectInfo>> LoadMany(IEnumerable<Hrib> ids, CancellationToken token = default)
    {
        return (await db.KafeLoadManyAsync<ProjectInfo>([.. ids], token)).Unwrap();
    }

    public Task<Err<bool>> Lock(Hrib projectId, CancellationToken token = default)
    {
        return SetLockStatus(projectId: projectId, shouldLock: true, token: token);
    }

    public Task<Err<bool>> Unlock(Hrib projectId, CancellationToken token = default)
    {
        return SetLockStatus(projectId: projectId, shouldLock: false, token: token);
    }

    private async Task<Err<bool>> SetLockStatus(Hrib projectId, bool shouldLock, CancellationToken token = default)
    {
        var stream = await db.Events.FetchForExclusiveWriting<ProjectInfo>(projectId.ToString(), token);
        if (stream.Aggregate is null)
        {
            return Err.Fail(new EntityNotFoundDiagnostic(typeof(ProjectInfo), [projectId]));
        }

        if (shouldLock && !stream.Aggregate.IsLocked)
        {
            stream.AppendOne(new ProjectLocked(projectId.ToString()));
        }
        else if (!shouldLock && stream.Aggregate.IsLocked)
        {
            stream.AppendOne(new ProjectUnlocked(projectId.ToString()));
        }

        await db.SaveChangesAsync(token);
        return true;
    }

    public async Task<Err<bool>> AddReview(
        Hrib projectId,
        Hrib? reviewerId,
        ReviewKind kind,
        string reviewerRole,
        LocalizedString? comment,
        CancellationToken token = default
    )
    {
        var projectErr = await Load(projectId, token);
        if (projectErr.HasError)
        {
            return projectErr.Diagnostic;
        }

        db.Events.KafeAppend(
            projectId,
            new ProjectReviewAdded(
                ProjectId: projectId.ToString(),
                ReviewerId: reviewerId?.ToString(),
                Kind: kind,
                ReviewerRole: reviewerRole,
                Comment: comment
            )
        );
        await db.SaveChangesAsync(token);
        return true;
    }

    public async Task<Err<ArtifactValidationInfo>> Validate(
        Hrib id,
        CancellationToken ct = default
    )
    {
        var projectErr = await Load(id, ct);
        if (projectErr.HasError)
        {
            return projectErr.Diagnostic;
        }

        var project = projectErr.Value;
        if (project.ArtifactId is null)
        {
            return Err.Fail(new MissingProjectArtifactDiagnostic(project.Id));
        }

        var projectGroupErr = await db.KafeLoadAsync<ProjectGroupInfo>(project.ProjectGroupId, ct);
        if (projectGroupErr.HasError)
        {
            return projectGroupErr.Diagnostic;
        }

        var projectGroup = projectGroupErr.Value;
        if (projectGroup.BlueprintId is null)
        {
            return Err.Fail(new MissingBlueprintDiagnostic(projectGroup.Id));
        }

        var validation = await db.LoadAsync<ArtifactValidationInfo>(project.ArtifactId, ct);
        if (validation is null)
        {
            return new ArtifactValidationInfo(
                project.ArtifactId,
                projectGroup.BlueprintId,
                0,
                ArtifactValidationInfo.CurrentGeneration,
                default,
                [new Diagnostic(new ArtifactNotValidatedDiagnostic(project.ArtifactId))]
            );
        }

        if (validation.Generation != ArtifactValidationInfo.CurrentGeneration)
        {
            return validation with
            {
                Diagnostics = validation.Diagnostics.Add(
                    new Diagnostic(new ArtifactValidationOutdatedDiagnostic(project.ArtifactId)))
            };
        }

        return validation;
    }
}
