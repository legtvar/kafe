using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Ardalis.ApiEndpoints;
using Asp.Versioning;
using Kafe.Api.Services;
using Kafe.Api.Transfer;
using Kafe.Data.Services;
using Microsoft.AspNetCore.Mvc;
using Swashbuckle.AspNetCore.Annotations;

namespace Kafe.Api.Endpoints.Blueprint;

[ApiVersion("1")]
[Route("blueprints")]
public class BlueprintListEndpoint(
    BlueprintService blueprintService,
    UserProvider userProvider
) : EndpointBaseAsync
    .WithRequest<BlueprintListEndpoint.RequestData>
    .WithActionResult<ImmutableArray<BlueprintListDto>>
{
    [HttpGet]
    [SwaggerOperation(Tags = [EndpointArea.Blueprint])]
    public override async Task<ActionResult<ImmutableArray<BlueprintListDto>>> HandleAsync(
        RequestData request,
        CancellationToken ct = default
    )
    {
        var filter = new BlueprintService.BlueprintFilter(
            AccessingAccountId: userProvider.AccountId,
            OrganizationId: request.OrganizationId
        );
        var blueprints = await blueprintService.List(filter, request.Sort, ct);
        return Ok(blueprints.Select(TransferMaps.ToBlueprintListDto).ToImmutableArray());
    }

    public record RequestData
    {
        [FromQuery(Name = "organization")]
        public string? OrganizationId { get; set; }

        [FromQuery(Name = "sort")]
        public string? Sort { get; set; } = "name.iv";
    }
}
