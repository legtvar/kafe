using Ardalis.ApiEndpoints;
using Asp.Versioning;
using Kafe.Api.Transfer;
using Kafe.Data;
using Kafe.Data.Aggregates;
using Kafe.Data.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Swashbuckle.AspNetCore.Annotations;
using System.Threading;
using System.Threading.Tasks;

namespace Kafe.Api.Endpoints.Blueprint;

[ApiVersion("1")]
[Route("blueprint")]
[Authorize]
public class BlueprintCreationEndpoint(
    BlueprintService blueprintService,
    IAuthorizationService authorizationService
) : EndpointBaseAsync
    .WithRequest<BlueprintCreationDto>
    .WithActionResult<Hrib>
{
    [HttpPost]
    [SwaggerOperation(Tags = [EndpointArea.Blueprint])]
    public override async Task<ActionResult<Hrib>> HandleAsync(
        BlueprintCreationDto dto,
        CancellationToken ct = default
    )
    {
        var ownerId = dto.OrganizationId ?? Hrib.System;
        var auth = await authorizationService.AuthorizeAsync(User, ownerId, EndpointPolicy.Write);
        if (!auth.Succeeded)
        {
            return Unauthorized();
        }

        var blueprint = await blueprintService.Upsert(
            BlueprintInfo.Create(dto.OrganizationId, dto.Name) with
            {
                Description = dto.Description,
                Properties = dto.Properties,
                AllowAdditionalProperties = dto.AllowAdditionalProperties
            },
            ct
        );
        if (blueprint.HasError)
        {
            return this.KafeErrResult(blueprint);
        }

        return Ok((Hrib)blueprint.Value.Id);
    }
}
