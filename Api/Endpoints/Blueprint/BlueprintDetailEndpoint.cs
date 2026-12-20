using Ardalis.ApiEndpoints;
using Asp.Versioning;
using Kafe.Api.Transfer;
using Kafe.Data.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Swashbuckle.AspNetCore.Annotations;
using System.Threading;
using System.Threading.Tasks;

namespace Kafe.Api.Endpoints.Blueprint;

[ApiVersion("1")]
[Route("blueprint/{id}")]
public class BlueprintDetailEndpoint(
    BlueprintService blueprintService,
    IAuthorizationService authorizationService
) : EndpointBaseAsync
    .WithRequest<string>
    .WithActionResult<BlueprintDetailDto>
{
    [HttpGet]
    [SwaggerOperation(Tags = [EndpointArea.Blueprint])]
    [ProducesResponseType(typeof(BlueprintDetailDto), 200)]
    [ProducesResponseType(404)]
    public override async Task<ActionResult<BlueprintDetailDto>> HandleAsync(
        string id,
        CancellationToken ct = default
    )
    {
        var auth = await authorizationService.AuthorizeAsync(User, id, EndpointPolicy.Read);
        if (!auth.Succeeded)
        {
            return Unauthorized();
        }

        var blueprint = await blueprintService.Load(id, ct);
        if (blueprint.HasError)
        {
            return this.KafeErrResult(blueprint);
        }

        return Ok(TransferMaps.ToBlueprintDetailDto(blueprint.Value));
    }
}
