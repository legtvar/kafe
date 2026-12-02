using System.Collections.Immutable;
using System.Threading.Tasks;

namespace Kafe.Core.Requirements;

[StaticKafeType, RequirementHandler(typeof(TypeRequirementHandler))]
public record TypeRequirement(
    ImmutableArray<KafeType> Include,
    ImmutableArray<KafeType> Exclude
) : IRequirement
{
    public static string Moniker => "type";
}

public sealed class TypeRequirementHandler : RequirementHandlerBase<TypeRequirement>
{
    public override ValueTask Handle(IRequirementContext<TypeRequirement> context)
    {
        var requirement = context.Requirement;
        var targetType = context.RawTarget.Type;
        if ((requirement.Include.Length > 0 && !requirement.Include.Contains(targetType))
            || requirement.Exclude.Contains(targetType))
        {
            context.ReportIncompatible();
        }

        return ValueTask.CompletedTask;
    }
}
