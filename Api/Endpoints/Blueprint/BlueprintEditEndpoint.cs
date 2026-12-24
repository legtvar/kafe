using Ardalis.ApiEndpoints;
using Asp.Versioning;
using Kafe.Api.Transfer;
using Kafe.Data;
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
public class BlueprintEditEndpoint(
    BlueprintService blueprintService,
    IAuthorizationService authorizationService
) : EndpointBaseAsync
    .WithRequest<BlueprintEditDto>
    .WithActionResult<Hrib>
{
    [HttpPatch]
    [SwaggerOperation(Tags = [EndpointArea.Blueprint])]
    public override async Task<ActionResult<Hrib>> HandleAsync(
        BlueprintEditDto dto,
        CancellationToken ct = default
    )
    {
        var oldErr = await blueprintService.Load(dto.Id, ct);
        if (oldErr.HasError)
        {
            return this.KafeErrResult(oldErr);
        }

        var old = oldErr.Value;
        var auth = await authorizationService.AuthorizeAsync(User, old.OwnerId, EndpointPolicy.Write);
        if (!auth.Succeeded)
        {
            return Unauthorized();
        }

        var result = await blueprintService.Upsert(
            old with
            {
                Name = dto.Name ?? old.Name,
                Description = dto.Description ?? old.Description,
                Properties = dto.Properties ?? old.Properties,
                AllowAdditionalProperties = dto.AllowAdditionalProperties ?? old.AllowAdditionalProperties
            },
            ct
        );
        if (result.HasError)
        {
            return this.KafeErrResult(result);
        }

        return Ok((Hrib)result.Value.Id);
    }
}
