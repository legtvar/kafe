using Microsoft.Extensions.DependencyInjection;
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Kafe.Requirements;

namespace Kafe.Diagnostics;

public class RequirementValidator(
    IServiceProvider serviceProvider,
    KafeTypeRegistry typeRegistry
)
{
    public async Task<ArtifactValidationReport> ValidateArtifact(
        IArtifact artifact,
        IBlueprint blueprint,
        CancellationToken ct = default,
        IReadOnlySet<string>? propertyNames = null,
        bool validateAdditionalProperties = true
    )
    {
        var validationStarted = DateTimeOffset.UtcNow;
        var diagnosticsBuilder = ImmutableArray.CreateBuilder<Diagnostic>();

        // TODO: Parallelize
        foreach (var property in blueprint.Properties)
        {
            if (propertyNames is not null && !propertyNames.Contains(property.Key))
            {
                continue;
            }

            var propertyDiagnostics = ImmutableArray.CreateBuilder<Diagnostic>();
            if (!artifact.Properties.TryGetValue(property.Key, out var target))
            {
                if (property.Value.Requirements.Any(r => r.Value is RequiredRequirement))
                {
                    propertyDiagnostics.Add(
                        Diagnostic.Fail(
                            new MissingArtifactPropertyDiagnostic(
                                PropertyKey: property.Key,
                                ArtifactId: artifact.Id,
                                BlueprintId: blueprint.Id
                            )
                        )
                    );
                }
            }
            else
            {
                foreach (var requirement in property.Value.Requirements)
                {
                    propertyDiagnostics.AddRange(
                        await ValidateRequirement((IRequirement)requirement.Value, target, ct)
                    );
                }
            }

            if (propertyDiagnostics.Count > 0)
            {
                diagnosticsBuilder.AddRange(propertyDiagnostics.Select(
                    d => d.ForParameter<IArtifact>(a => a.Properties[property.Key])
                ));
            }
        }

        if (validateAdditionalProperties && !blueprint.AllowAdditionalProperties)
        {
            var additionalProperties = artifact.Properties.Keys.Except(blueprint.Properties.Keys)
                .Order(StringComparer.InvariantCulture).ToImmutableArray();
            if (additionalProperties.Length > 0)
            {
                diagnosticsBuilder.Add(
                    Diagnostic.Fail(new AdditionalPropertiesNotAllowedDiagnostic(artifact.Id, additionalProperties))
                );
            }
        }

        return new ArtifactValidationReport(
            artifact.Id,
            blueprint.Id,
            validationStarted,
            diagnosticsBuilder.ToImmutable()
        );
    }

    public async Task<ImmutableArray<Diagnostic>> ValidateRequirement(
        IRequirement requirement,
        KafeObject target,
        CancellationToken ct = default
    )
    {
        var context = new RequirementContext<IRequirement>(requirement, target, serviceProvider, ct);
        var requirementType = typeRegistry.RequireType(requirement.GetType());
        var requirementMetadata = typeRegistry.RequireMetadata<RequirementTypeMetadata>(requirementType);
        var handlers = requirementMetadata.HandlerTypes
            .Select(ht => (IRequirementHandler)ActivatorUtilities.CreateInstance(serviceProvider, ht))
            .ToImmutableArray();
        foreach (var handler in handlers)
        {
            if (handler.CanHandle(requirement))
            {
                await handler.Handle(context);
            }
        }

        return [.. context.Diagnostics];
    }
}
