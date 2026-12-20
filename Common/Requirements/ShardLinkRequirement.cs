using System.Collections.Immutable;
using System.Linq;
using System.Threading.Tasks;
using Kafe.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace Kafe.Requirements;

/// <summary>
/// Requires a shard to have a number of links of a given type and validates the linked shards.
/// </summary>
[StaticKafeType, RequirementHandler(typeof(ShardLinkRequirementHandler))]
public sealed record ShardLinkRequirement : IRequirement
{
    public ShardLinkRequirement(
        KafeType linkType,
        int? min = null,
        int? max = null,
        ImmutableArray<KafeObject> requirements = default
    )
    {
        LinkType = linkType;
        Min = min;
        Max = max;
        Requirements = requirements.IsDefaultOrEmpty ? [] : requirements;
    }

    public KafeType LinkType { get; init; }

    public int? Min { get; init; }

    public int? Max { get; init; }

    public ImmutableArray<KafeObject> Requirements { get; init; }

    public static string Moniker => "shard-link";
}

public sealed class ShardLinkRequirementHandler : ShardRequirementHandlerBase<ShardLinkRequirement>
{
    public override async ValueTask Handle(IShardRequirementContext<ShardLinkRequirement> context)
    {
        var requirement = context.Requirement;
        var links = context.Shard.Links
            .Where(l => l.Payload.Type == requirement.LinkType)
            .ToImmutableArray();
        if (links.Length < requirement.Min || links.Length > requirement.Max)
        {
            context.Report(new InvalidShardLinkCountDiagnostic(
                requirement.LinkType,
                links.Length,
                requirement.Min,
                requirement.Max
            ));
        }

        var validator = context.ServiceProvider.GetRequiredService<RequirementValidator>();
        foreach (var link in links)
        {
            var target = new KafeObject(
                CommonMod.Types.Scalar.ShardRef,
                new ShardReference(link.DestinationId)
            );
            foreach (var requirementObject in requirement.Requirements)
            {
                var diagnostics = await validator.ValidateRequirement(
                    (IRequirement)requirementObject.Value,
                    target,
                    context.CancellationToken
                );
                foreach (var diagnostic in diagnostics)
                {
                    context.Report(diagnostic);
                }
            }
        }
    }
}
