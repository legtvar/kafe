using System.Threading.Tasks;
using Kafe.Data.Aggregates;
using Kafe.Data.Services;
using Kafe.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace Kafe.Requirements;

[StaticKafeType, RequirementHandler(typeof(BlueprintRequirementHandler))]
public sealed record BlueprintRequirement(
    [Hrib] string BlueprintId
) : IRequirement
{
    public static string Moniker => "blueprint";
}

public sealed class BlueprintRequirementHandler : RequirementHandlerBase<BlueprintRequirement>
{
    public override async ValueTask Handle(IRequirementContext<BlueprintRequirement> context)
    {
        if (context.Target is not ArtifactReference reference)
        {
            context.ReportIncompatible();
            return;
        }

        var artifactService = context.ServiceProvider.GetRequiredService<ArtifactService>();
        var artifactErr = await artifactService.Load(reference.ArtifactId, context.CancellationToken);
        if (artifactErr.HasError)
        {
            context.Report(artifactErr.Diagnostic.Value);
            return;
        }

        var blueprintService = context.ServiceProvider.GetRequiredService<BlueprintService>();
        var blueprintErr = await blueprintService.Load(context.Requirement.BlueprintId, context.CancellationToken);
        if (blueprintErr.HasError)
        {
            context.Report(blueprintErr.Diagnostic.Value);
            return;
        }

        var validator = context.ServiceProvider.GetRequiredService<RequirementValidator>();
        var report = await validator.ValidateArtifact(
            artifactErr.Value,
            blueprintErr.Value,
            context.CancellationToken
        );
        foreach (var diagnostic in report.Diagnostics)
        {
            context.Report(diagnostic);
        }
    }
}
