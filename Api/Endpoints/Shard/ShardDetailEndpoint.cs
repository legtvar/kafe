using System;
using Ardalis.ApiEndpoints;
using Asp.Versioning;
using Kafe.Api.Transfer;
using Kafe.Data.Services;
using Kafe.Media;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Swashbuckle.AspNetCore.Annotations;
using System.Collections.Immutable;
using System.Threading;
using System.Threading.Tasks;

namespace Kafe.Api.Endpoints.Shard;

[ApiVersion("1")]
[Route("shard/{id}")]
[Obsolete("This endpoint is part of the old artifact abstraction and will soon be replaced.")]
public class ShardDetailEndpoint(
    ShardService shardService,
    IAuthorizationService authorizationService
) : EndpointBaseAsync
    .WithRequest<string>
    .WithActionResult<ShardDetailBaseDto?>
{
    [HttpGet]
    [SwaggerOperation(Tags = [EndpointArea.Shard])]
    [ProducesResponseType(typeof(ShardDetailBaseDto), 200)]
    [ProducesResponseType(403)]
    [ProducesResponseType(404)]
    public override async Task<ActionResult<ShardDetailBaseDto?>> HandleAsync(
        string id,
        CancellationToken cancellationToken = default
    )
    {
        var shardErr = await shardService.Load(id, cancellationToken);
        if (shardErr.HasError)
        {
            return this.KafeErrResult(shardErr);
        }

        var shard = shardErr.Value;
        var auth = await authorizationService.AuthorizeAsync(User, shard.Id, EndpointPolicy.Read);
        if (!auth.Succeeded)
        {
            return Unauthorized();
        }

        var dto = TransferMaps.ToShardDetailDto(shard);
        if (dto is not VideoShardDetailDto video)
        {
            return Ok(dto);
        }

        var variants = video.Variants.ToBuilder();
        foreach (var link in shard.Links)
        {
            if (link.Payload.Value is not VariantShardLink { Preset: { } preset })
            {
                continue;
            }

            var destinationErr = await shardService.Load(link.DestinationId, cancellationToken);
            if (destinationErr.HasError)
            {
                return this.KafeErrResult(destinationErr);
            }

            if (destinationErr.Value.Payload.Value is MediaInfo mediaInfo)
            {
                variants[preset] = TransferMaps.ToMediaInfoDto(mediaInfo);
            }
        }

        return Ok(video with { Variants = variants.ToImmutable() });
    }
}
