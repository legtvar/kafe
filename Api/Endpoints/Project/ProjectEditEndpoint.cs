using System;
using Ardalis.ApiEndpoints;
using Asp.Versioning;
using Kafe.Api.Services;
using Kafe.Api.Transfer;
using Kafe.Data;
using Kafe.Data.Aggregates;
using Kafe.Data.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Swashbuckle.AspNetCore.Annotations;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Kafe.Legacy.Corrections;
using Kafe.Media;

namespace Kafe.Api.Endpoints.Project;

[ApiVersion("1")]
[Route("project")]
[Authorize]
[Obsolete("This endpoint is part of the old artifact abstraction and will soon be replaced.")]
public class ProjectEditEndpoint(
    ProjectService projectService,
    ArtifactService artifactService,
    ShardService shardService,
    KafeObjectFactory objectFactory,
    IAuthorizationService authorizationService
) : EndpointBaseAsync
    .WithRequest<ProjectEditDto>
    .WithActionResult<Hrib>
{
    [HttpPatch]
    [SwaggerOperation(Tags = [EndpointArea.Project])]
    public override async Task<ActionResult<Hrib>> HandleAsync(
        ProjectEditDto request,
        CancellationToken ct = default
    )
    {
        var auth = await authorizationService.AuthorizeAsync(User, request.Id, EndpointPolicy.Write);
        if (!auth.Succeeded)
        {
            return Unauthorized();
        }

        var existingErr = await projectService.Load(request.Id, token: ct);
        if (existingErr.HasError)
        {
            return this.KafeErrorResult(existingErr.Diagnostic);
        }

        var existing = existingErr.Value;

        if (request.IsLocked != null)
        {
            var lockedAuth = await authorizationService.AuthorizeAsync(User, request.Id, EndpointPolicy.Administer);
            if (!lockedAuth.Succeeded)
            {
                return Unauthorized();
            }
        }

        if (existing.ArtifactId is null)
        {
            // NB: This simply should not happen with these old endpoints.
            return BadRequest("The project has no inner artifact. This is likely a bug.");
        }

        var artifactErr = await artifactService.Load(existing.ArtifactId, ct);
        if (artifactErr.HasError)
        {
            return this.KafeErrorResult(artifactErr.Diagnostic);
        }

        var artifact = artifactErr.Value;
        var previousFilmIds = GetShardIds(artifact, LegacyBlueprintsCorrection.FilmProp);
        var previousVideoAnnotationIds = GetShardIds(artifact, LegacyBlueprintsCorrection.VideoAnnotationProp);
        if (request.Crew.HasValue)
        {
            artifact = artifact with
            {
                Properties = artifact.Properties.SetItem(
                    LegacyBlueprintsCorrection.CrewProp,
                    objectFactory.Wrap(
                        request.Crew.Value.Select(c => new AuthorReference(authorId: c.Id, name: null, roles: c.Roles))
                            .ToImmutableArray()
                    )
                )
            };
        }

        if (request.Cast.HasValue)
        {
            artifact = artifact with
            {
                Properties = artifact.Properties.SetItem(
                    LegacyBlueprintsCorrection.CastProp,
                    objectFactory.Wrap(
                        request.Cast.Value.Select(c => new AuthorReference(authorId: c.Id, name: null, roles: c.Roles))
                            .ToImmutableArray()
                    )
                )
            };
        }

        static ImmutableArray<Hrib> GetShardIds(ArtifactInfo source, string propertyName)
        {
            return source.GetProperty(propertyName) switch
            {
                ShardReference reference => [reference.ShardId],
                ImmutableArray<ShardReference> references => [.. references.Select(r => r.ShardId)],
                _ => []
            };
        }

        object? WrapShardReferences(string blueprintSlot)
        {
            var ids = request.Shards?.Where(a => a.BlueprintSlot == blueprintSlot)
                .Select(a => a.Id)
                .ToImmutableArray() ?? [];
            return ids.Length switch
            {
                0 => null,
                1 => new ShardReference(ids[0]),
                _ => ids.Select(i => new ShardReference(i)).ToImmutableArray()
            };
        }

        var updatedProperties = artifact.Properties.SetItems(
            objectFactory.WrapProperties(
                (LegacyBlueprintsCorrection.NameProp, request.Name),
                (LegacyBlueprintsCorrection.GenreProp, request.Genre),
                (LegacyBlueprintsCorrection.DescriptionProp, request.Description),
                (LegacyBlueprintsCorrection.AiUsageDeclarationProp, request.AiUsageDeclaration),
                (LegacyBlueprintsCorrection.HearAboutUsProp, request.HearAboutUs),
                (
                    LegacyBlueprintsCorrection.IsPublishedForUnlimitedTimeProp,
                    request.IsPublishedForUnlimitedTime
                )
            )
        );
        if (request.Shards is not null)
        {
            updatedProperties = SetShardProperty(
                updatedProperties,
                LegacyBlueprintsCorrection.FilmProp,
                WrapShardReferences(LegacyBlueprintsCorrection.FilmBlueprintSlot));
            updatedProperties = SetShardProperty(
                updatedProperties,
                LegacyBlueprintsCorrection.VideoAnnotationProp,
                WrapShardReferences(LegacyBlueprintsCorrection.VideoAnnotationBlueprintSlot));
            updatedProperties = SetShardProperty(
                updatedProperties,
                LegacyBlueprintsCorrection.CoverPhotosProp,
                WrapShardReferences(LegacyBlueprintsCorrection.CoverPhotoBlueprintSlot));
            updatedProperties = SetShardProperty(
                updatedProperties,
                LegacyBlueprintsCorrection.BtsPhotosProp,
                WrapShardReferences(LegacyBlueprintsCorrection.BtsPhotoBlueprintSlot));
        }
        artifact = artifact with { Properties = updatedProperties };

        ImmutableDictionary<string, KafeObject> SetShardProperty(
            ImmutableDictionary<string, KafeObject> properties,
            string propertyName,
            object? value
        )
        {
            return value is null
                ? properties.Remove(propertyName)
                : properties.SetItem(propertyName, objectFactory.Wrap(value));
        }

        var currentFilmIds = GetShardIds(artifact, LegacyBlueprintsCorrection.FilmProp);
        var currentVideoAnnotationIds = GetShardIds(artifact, LegacyBlueprintsCorrection.VideoAnnotationProp);

        artifactErr = await artifactService.Upsert(artifact, ct);
        if (artifactErr.HasError)
        {
            return this.KafeErrorResult(artifactErr.Diagnostic);
        }

        var @new = existing with
        {
            IsLocked = request.IsLocked ?? existing.IsLocked
        };
        var result = await projectService.Upsert(
            project: @new,
            existingEntityHandling: ExistingEntityHandling.Update,
            token: ct
        );
        if (result.HasError)
        {
            return this.KafeErrResult(result);
        }

        var removedVideoIds = previousFilmIds.Except(currentFilmIds)
            .Concat(previousVideoAnnotationIds.Except(currentVideoAnnotationIds))
            .Distinct();
        foreach (var removedVideoId in removedVideoIds)
        {
            var videoErr = await shardService.Load(removedVideoId, ct);
            if (videoErr.HasError)
            {
                return this.KafeErrorResult(videoErr.Diagnostic);
            }

            foreach (var link in videoErr.Value.Links.Where(l => l.Payload.Value is SubtitlesShardLink))
            {
                var unlinkErr = await shardService.RemoveShardLink(
                    removedVideoId,
                    link.DestinationId,
                    new SubtitlesShardLink(),
                    ct
                );
                if (unlinkErr.HasError)
                {
                    return this.KafeErrorResult(unlinkErr.Diagnostic);
                }
            }
        }

        return Ok((Hrib)@new.Id);
    }
}
