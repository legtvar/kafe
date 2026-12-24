using System.Collections.Immutable;
using System.Linq;
using System.Threading.Tasks;
using Kafe.Diagnostics;

namespace Kafe.Requirements;

[StaticKafeType, RequirementHandler(typeof(ShardMimeTypeRequirementHandler))]
public record ShardMimeTypeRequirement : IRequirement
{
    public static string Moniker => "shard-mime-type";

    public ShardMimeTypeRequirement(
        ImmutableArray<string> include = default,
        ImmutableArray<string> exclude = default
    )
    {
        Include = include.IsDefaultOrEmpty ? [] : include;
        Exclude = exclude.IsDefaultOrEmpty ? [] : exclude;
    }

    public ImmutableArray<string> Include { get; init; }
    public ImmutableArray<string> Exclude { get; init; }
}

public class ShardMimeTypeRequirementHandler : ShardRequirementHandlerBase<ShardMimeTypeRequirement>
{
    public override ValueTask Handle(IShardRequirementContext<ShardMimeTypeRequirement> context)
    {
        if (context.Requirement.Include.IsDefaultOrEmpty && context.Requirement.Exclude.IsDefaultOrEmpty)
        {
            return ValueTask.CompletedTask;
        }

        var allowedTypes = context.Requirement.Include.Except(context.Requirement.Exclude).ToImmutableArray().Sort();

        if (!allowedTypes.Contains(context.Shard.MimeType))
        {
            context.Report(new ShardMimeTypeNotAllowedDiagnostic(
                context.Shard.Id,
                context.Shard.FileName,
                context.Shard.MimeType,
                allowedTypes
            ));
            return ValueTask.CompletedTask;
        }

        return ValueTask.CompletedTask;
    }
}

