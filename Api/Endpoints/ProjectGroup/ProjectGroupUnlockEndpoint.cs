using Ardalis.ApiEndpoints;
using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Collections.Immutable;
using System.Threading;
using System.Threading.Tasks;
using Swashbuckle.AspNetCore.Annotations;
using Kafe.Data.Services;

namespace Kafe.Api.Endpoints.ProjectGroup;

[ApiVersion("1")]
[Route("project-group/unlock")]
public class ProjectGroupUnlockEndpoint(
    ProjectService projectService,
    IAuthorizationService authorizationService
) : EndpointBaseAsync
    .WithRequest<ProjectGroupUnlockEndpoint.UnlockRequestData>
    .WithActionResult
{
    [HttpPost]
    [SwaggerOperation(Tags = [EndpointArea.ProjectGroup])]
    public override async Task<ActionResult> HandleAsync(
        [FromBody] UnlockRequestData requestData,
        CancellationToken ct = default
    )
    {
        var auth = await authorizationService.AuthorizeAsync(User, requestData.Id, EndpointPolicy.Administer);
        if (!auth.Succeeded)
        {
            return Unauthorized();
        }

        var projects = await projectService.List(
            new ProjectService.ProjectFilter(ProjectGroupId: requestData.Id),
            token: ct
        );
        var diagnostics = ImmutableArray.CreateBuilder<Diagnostic>();
        foreach (var project in projects)
        {
            if (project.IsLocked)
            {
                var result = await projectService.Unlock(project.Id, ct);
                if (result.HasError)
                {
                    diagnostics.Add(result.Diagnostic.Value);
                }
            }
        }

        if (diagnostics.Count > 0)
        {
            return this.KafeErrorResult(Diagnostic.Aggregate(diagnostics.ToImmutable()));
        }

        return Ok();
    }

    public record UnlockRequestData
    {
        public Hrib Id { get; set; } = Hrib.Empty;
    }
}
