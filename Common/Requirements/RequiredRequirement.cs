using System.Threading.Tasks;
using Kafe.Diagnostics;

namespace Kafe.Requirements;

[StaticKafeType, RequirementHandler(typeof(RequiredRequirementHandler))]
public sealed record RequiredRequirement : IRequirement
{
    public static string Moniker => "required";
}

public sealed class RequiredRequirementHandler : RequirementHandlerBase<RequiredRequirement>
{
    public override ValueTask Handle(IRequirementContext<RequiredRequirement> context)
    {
        if (!context.RawTarget.IsValid)
        {
            context.Report(new RequiredDiagnostic());
        }

        return ValueTask.CompletedTask;
    }
}
