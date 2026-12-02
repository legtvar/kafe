using System.Collections.Immutable;
using System.Linq;
using System.Threading.Tasks;

namespace Kafe.Core.Requirements;

[StaticKafeType, RequirementHandler(typeof(ShardPayloadTypeRequirementHandler))]
public record ShardPayloadTypeRequirement : IRequirement
{
    public static string Moniker => "shard-payload-type";

    public ShardPayloadTypeRequirement(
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

public sealed class ShardPayloadTypeRequirementHandler
    : ShardRequirementHandlerBase<ShardPayloadTypeRequirement>
{
    public override ValueTask Handle(IShardRequirementContext<ShardPayloadTypeRequirement> context)
    {
        var requirement = context.Requirement;
        var payloadType = context.Shard.Payload.Type;
        if ((requirement.Include.Length > 0 && !requirement.Include.Contains(payloadType))
            || requirement.Exclude.Contains(payloadType))
        {
            context.ReportIncompatible();
        }

        return ValueTask.CompletedTask;
    }
}
