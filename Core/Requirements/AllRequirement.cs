using System.Collections.Immutable;

namespace Kafe.Core.Requirements;

[StaticKafeType]
public record AllRequirement(
    ImmutableArray<KafeObject> Requirements
) : IRequirement
{
    public static string Moniker => "all";
}
