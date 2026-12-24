using Ardalis.ApiEndpoints;
using Asp.Versioning;
using Kafe.Api.Transfer;
using Kafe.Data.Services;
using Kafe.Data.Diagnostics;
using Kafe.Diagnostics;
using Kafe.Legacy.Corrections;
using System.Collections.Generic;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Swashbuckle.AspNetCore.Annotations;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Kafe.Api.Endpoints.Project;

[ApiVersion("1")]
[Route("project-validation/{id}")]
[Authorize]
public class ProjectValidationEndpoint(
    ProjectService projectService,
    IAuthorizationService authorizationService,
    KafeTypeRegistry typeRegistry
) : EndpointBaseAsync
    .WithRequest<string>
    .WithActionResult<ProjectValidationDto>
{
    [HttpGet]
    [SwaggerOperation(Tags = [EndpointArea.Project])]
    public override async Task<ActionResult<ProjectValidationDto>> HandleAsync(
        string id,
        CancellationToken cancellationToken = default
    )
    {
        // NB: Only project owners (i.e. account with Write on the project) can validate projects since only they
        //     can make changes to them anyway.
        var auth = await authorizationService.AuthorizeAsync(User, id, EndpointPolicy.Write);
        if (!auth.Succeeded)
        {
            return Unauthorized();
        }

        var reportErr = await projectService.Validate(id, cancellationToken);
        if (reportErr.HasError)
        {
            return this.KafeErrorResult(reportErr.Diagnostic);
        }

        var report = reportErr.Value;
        return Ok(new ProjectValidationDto(
            ProjectId: id,
            ValidatedOn: report.ValidatedOn,
            Diagnostics: [..report.Diagnostics.SelectMany(d => ToCompatDiagnostics(d))]
        ));
    }

    private IEnumerable<ProjectDiagnosticDto> ToCompatDiagnostics(
        Diagnostic diagnostic,
        DiagnosticParameterPath? parameterPath = null
    )
    {
        parameterPath = diagnostic.ParameterPath ?? parameterPath;
        if (!diagnostic.Children.IsDefaultOrEmpty)
        {
            return diagnostic.Children.SelectMany(d => ToCompatDiagnostics(d, parameterPath));
        }

        var message = diagnostic.ToLocalizedString(typeRegistry);
        if (diagnostic.Payload is MissingArtifactPropertyDiagnostic missing
            && missing.PropertyKey == LegacyBlueprintsCorrection.FilmProp)
        {
            message = LocalizedString.Create(
                (Const.InvariantCulture, "The film is required."),
                (Const.CzechCulture, "Film je povinnou součástí přihlášky."),
                (Const.SlovakCulture, "Film je povinnou súčasťou prihlášky.")
            );
        }

        var parameterPointer = parameterPath?.ToJsonPointer();
        if (parameterPointer is not null && parameterPointer.StartsWith("/Properties/"))
        {
            parameterPointer = $"/{parameterPointer["/Properties/".Length..]}";
        }

        var stage = parameterPointer switch
        {
            $"/{LegacyBlueprintsCorrection.NameProp}"
                or $"/{LegacyBlueprintsCorrection.DescriptionProp}"
                or $"/{LegacyBlueprintsCorrection.GenreProp}"
                or $"/{LegacyBlueprintsCorrection.ReleasedOnProp}"
                or $"/{LegacyBlueprintsCorrection.CastProp}"
                or $"/{LegacyBlueprintsCorrection.CrewProp}"
                or $"/{LegacyBlueprintsCorrection.AiUsageDeclarationProp}"
                or $"/{LegacyBlueprintsCorrection.HearAboutUsProp}" => "info",
            $"/{LegacyBlueprintsCorrection.FilmProp}"
                or $"/{LegacyBlueprintsCorrection.VideoAnnotationProp}"
                or $"/{LegacyBlueprintsCorrection.CoverPhotosProp}"
                or $"/{LegacyBlueprintsCorrection.BtsPhotosProp}" => "file",
            _ when diagnostic.Payload is ArtifactNotValidatedDiagnostic
                or ArtifactValidationOutdatedDiagnostic => "info",
            _ => null
        };
        return [new ProjectDiagnosticDto(diagnostic.Severity, message, stage)];
    }
}
