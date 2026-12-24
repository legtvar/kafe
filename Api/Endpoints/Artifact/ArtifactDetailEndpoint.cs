using System.Linq;
using System;
using System.Collections.Immutable;
using System.Linq;
using Ardalis.ApiEndpoints;
using Asp.Versioning;
using Kafe.Api.Transfer;
using Kafe.Data.Services;
using Kafe.Media;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Swashbuckle.AspNetCore.Annotations;
using System.Threading;
using System.Threading.Tasks;


namespace Kafe.Api.Endpoints.Artifact;

[ApiVersion("1")]
[Route("artifact/{id}")]
[Obsolete("This endpoint is part of the old artifact abstraction and will soon be replaced.")]
public class ArtifactDetailEndpoint(
    ProjectService projects,
    ArtifactService artifacts,
    ShardService shards,
    IAuthorizationService authorization
) : EndpointBaseAsync
    .WithRequest<string>
    .WithActionResult<ArtifactDetailDto>
{
    [HttpGet]
    [SwaggerOperation(Tags = [EndpointArea.Artifact])]
    [ProducesResponseType(typeof(ArtifactDetailDto), 200)]
    [ProducesResponseType(400)]
    public override async Task<ActionResult<ArtifactDetailDto>> HandleAsync(
        string id,
        CancellationToken ct = default
    )
    {
        var auth = await authorization.AuthorizeAsync(User, id, EndpointPolicy.Read);
        if (!auth.Succeeded)
        {
            return Unauthorized();
        }

        var artifactErr = await artifacts.Load(id, ct);
        if (artifactErr.HasError)
        {
            return this.KafeErrResult(artifactErr);
        }

        var containingProjectsErr = await artifacts.GetContainingProjects(id, ct);
        if (containingProjectsErr.HasError)
        {
            return this.KafeErrResult(containingProjectsErr);
        }

        var shardIds = artifactErr.Value.Properties.Values.Select(p => p.Value)
            .SelectMany(value => value switch
            {
                ShardReference reference => ImmutableArray.Create(reference),
                ImmutableArray<ShardReference> references => references,
                _ => ImmutableArray<ShardReference>.Empty
            })
            .Select(s => s.ShardId)
            .ToImmutableArray();
        var referencedShardsErr = await shards.LoadMany(shardIds, ct);
        if (referencedShardsErr.HasError)
        {
            return this.KafeErrResult(referencedShardsErr);
        }

        var linkedShardIds = referencedShardsErr.Value
            .SelectMany(s => s.Links)
            .Where(l => l.Payload.Value is SubtitlesShardLink)
            .Select(l => (Hrib)l.DestinationId);
        var allShardIds = shardIds.Concat(linkedShardIds).Distinct().ToImmutableArray();
        var shardsErr = await shards.LoadMany(allShardIds, ct);
        if (shardsErr.HasError)
        {
            return this.KafeErrResult(shardsErr);
        }

        // TODO: Get the each containing's project's name from its inner artifact
        var containingProjectsDtos = containingProjectsErr.Value
            .Select(p => new ArtifactDetailContainingProjectDto(
                p.Id,
                LocalizedString.CreateInvariant(p.ArtifactId ?? Const.InvalidId)
            )
        );

        var result = TransferMaps.ToArtifactDetailDto(artifactErr.Value) with
        {
            Shards = [.. shardsErr.Value.Select(TransferMaps.ToShardListDto)],
            ContainingProjects = [..containingProjectsDtos]
        };
        return result;
    }
}
