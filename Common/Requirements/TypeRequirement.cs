using System.Collections.Immutable;
using System.Threading.Tasks;

namespace Kafe.Requirements;

[StaticKafeType, RequirementHandler(typeof(TypeRequirementHandler))]
public record TypeRequirement : IRequirement
{
    public static string Moniker => "type";

    public TypeRequirement(
        ImmutableArray<KafeType> include = default,
        ImmutableArray<KafeType> exclude = default
    )
    {
        Include = include.IsDefaultOrEmpty ? [] : include;
        Exclude = exclude.IsDefaultOrEmpty ? [] : exclude;
    }

    public ImmutableArray<KafeType> Include { get; init; }
    public ImmutableArray<KafeType> Exclude { get; init; }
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
