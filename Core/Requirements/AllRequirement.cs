using System.Collections;
using System.Collections.Immutable;
using System.Threading.Tasks;
using Kafe.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace Kafe.Core.Requirements;

[StaticKafeType, RequirementHandler(typeof(AllRequirementHandler))]
public record AllRequirement(
    ImmutableArray<KafeObject> Requirements
) : IRequirement
{
    public static string Moniker => "all";
}

public sealed class AllRequirementHandler : RequirementHandlerBase<AllRequirement>
{
    public override async ValueTask Handle(IRequirementContext<AllRequirement> context)
    {
        if (!context.RawTarget.Type.IsArray || context.Target is not IEnumerable targets)
        {
            context.ReportIncompatible();
            return;
        }

        var validator = context.ServiceProvider.GetRequiredService<RequirementValidator>();
        var targetType = context.RawTarget.Type.GetElementType();
        foreach (var target in targets)
        {
            if (target is null)
            {
                context.ReportIncompatible();
                continue;
            }

            var wrappedTarget = new KafeObject(targetType, target);
            foreach (var requirementObject in context.Requirement.Requirements)
            {
                var diagnostics = await validator.ValidateRequirement(
                    (IRequirement)requirementObject.Value,
                    wrappedTarget,
                    context.CancellationToken);
                foreach (var diagnostic in diagnostics)
                {
                    context.Report(diagnostic);
                }
            }
        }
    }
}
