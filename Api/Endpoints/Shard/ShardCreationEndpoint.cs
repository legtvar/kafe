using Ardalis.ApiEndpoints;
using Asp.Versioning;
using Kafe.Api.Services;
using Kafe.Api.Transfer;
using Kafe.Data;
using Kafe.Data.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Swashbuckle.AspNetCore.Annotations;
using System;
using System.Collections.Immutable;
using System.Threading;
using System.Threading.Tasks;

using Kafe.Data.Aggregates;
using Kafe.Legacy.Corrections;
using Kafe.Media;

namespace Kafe.Api.Endpoints.Shard;

[ApiVersion("1")]
[Route("shard")]
[Authorize]
[Obsolete("This endpoint is part of the old artifact abstraction and will soon be replaced.")]
public class ShardCreationEndpoint(
    ShardService shardService,
    ArtifactService artifactService,
    KafeObjectFactory objectFactory,
    IAuthorizationService authorizationService
) : EndpointBaseAsync
    .WithRequest<ShardCreationEndpoint.RequestData>
    .WithActionResult<Hrib>
{
    [HttpPost]
    [SwaggerOperation(Tags = [EndpointArea.Shard])]
    [RequestSizeLimit(Const.ShardSizeLimit)]
    [RequestFormLimits(MultipartBodyLengthLimit = Const.ShardSizeLimit)]
    [ProducesResponseType(403)]
    [ProducesResponseType(404)]
    public override async Task<ActionResult<Hrib>> HandleAsync(
        [FromForm] RequestData request,
        CancellationToken ct = default
    )
    {
        if (request.ArtifactId is null != request.ArtifactProperty is null)
        {
            return BadRequest(
                "If a shard is to be appended to an artifact, "
                + "both the ArtifactId and ArtifactProperty must be provided."
            );
        }
        if (request.SourceShardId is null != request.LinkType is null)
        {
            return BadRequest("Both SourceShardId and LinkType must be provided when creating a shard link.");
        }
        if (request.SourceShardId is not null && request.ArtifactId is not null)
        {
            return BadRequest("A shard cannot be linked through both an artifact property and a shard link.");
        }

        ArtifactInfo? artifact = null;
        Hrib? linkedSourceShardId = null;
        IShardLinkPayload? linkPayload = null;

        if (request.SourceShardId is not null)
        {
            if (request.LinkType != MediaMod.Types.ShardLink.Subtitles || request.Kind != ShardKind.Subtitles)
            {
                return BadRequest("Only a subtitles shard can be linked with the subtitles link type.");
            }

            var sourceErr = await shardService.Load(request.SourceShardId, ct);
            if (sourceErr.HasError)
            {
                return this.KafeErrorResult(sourceErr.Diagnostic);
            }

            var auth = await authorizationService.AuthorizeAsync(User, sourceErr.Value.Id, EndpointPolicy.Write);
            if (!auth.Succeeded)
            {
                return Unauthorized();
            }
            if (sourceErr.Value.Payload.Value is not Kafe.Media.MediaInfo)
            {
                return BadRequest("Subtitles can only be linked to a video shard.");
            }

            linkedSourceShardId = sourceErr.Value.Id;
            linkPayload = new SubtitlesShardLink();
        }

        if (request.ArtifactId is not null)
        {
            var artifactErr = await artifactService.Load(request.ArtifactId, ct);
            if (artifactErr.HasError)
            {
                return this.KafeErrorResult(artifactErr.Diagnostic);
            }

            artifact = artifactErr.Value;
            var auth = await authorizationService.AuthorizeAsync(User, artifact, EndpointPolicy.Write);
            if (!auth.Succeeded)
            {
                return Unauthorized();
            }

            if (request.Kind == ShardKind.Subtitles)
            {
                if (artifact.GetProperty(request.ArtifactProperty!) is not ShardReference videoReference)
                {
                    return BadRequest("The corresponding video must be uploaded before its subtitles.");
                }

                linkedSourceShardId = videoReference.ShardId;
                linkPayload = new SubtitlesShardLink();
            }
        }

        await using var stream = request.File.OpenReadStream();
        var shardErr = await shardService.Create(
            shardType: ShardCompat.ToType(request.Kind),
            stream: stream,
            fileName: request.File.FileName,
            mimeType: request.File.ContentType,
            token: ct
        );
        if (shardErr.HasError)
        {
            return this.KafeErrResult(shardErr);
        }

        var shard = shardErr.Value;
        if (linkedSourceShardId is not null && linkPayload is not null)
        {
            var linkErr = await shardService.AddShardLink(
                linkedSourceShardId,
                shard.Id,
                linkPayload,
                ct
            );
            if (linkErr.HasError)
            {
                return this.KafeErrResult(linkErr.Select(_ => shard.Id));
            }
        }
        else if (artifact is not null)
        {
            var reference = new ShardReference(shard.Id);
            KafeObject referenceValue;
            if (request.ArtifactProperty == LegacyBlueprintsCorrection.CoverPhotosProp
                || request.ArtifactProperty == LegacyBlueprintsCorrection.BtsPhotosProp)
            {
                var references = artifact.GetProperty<ImmutableArray<ShardReference>>(request.ArtifactProperty!);
                references = references.IsDefault ? [reference] : references.Add(reference);
                referenceValue = objectFactory.Wrap(references);
            }
            else
            {
                referenceValue = objectFactory.Wrap(reference);
            }

            artifact = artifact with
            {
                Properties = artifact.Properties.SetItem(request.ArtifactProperty!, referenceValue)
            };
            var artifactErr = await artifactService.Upsert(artifact, ct);
            if (artifactErr.HasError)
            {
                // TODO: We should return both the shard id and the error, since the shard creation succeeded.
                return this.KafeErrResult(artifactErr.Select(_ => shard.Id));
            }
        }

        return Ok(shard.Id);
    }

    public record RequestData(
        [FromForm]
        ShardKind Kind,
        [FromForm]
        string? ArtifactId,
        [FromForm]
        string? ArtifactProperty,
        [FromForm]
        Hrib? SourceShardId,
        [FromForm]
        KafeType? LinkType,
        IFormFile File
    );
}
