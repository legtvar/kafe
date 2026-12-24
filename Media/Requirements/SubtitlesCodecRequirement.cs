using System.Collections.Immutable;
using System.Linq;
using System.Threading.Tasks;
using Kafe.Diagnostics;
using Kafe.Requirements;
using Kafe.Media.Diagnostics;

namespace Kafe.Media.Requirements;

/// <summary>
/// Ensures that a subtitles shard uses one of the allowed codecs.
/// </summary>
[StaticKafeType, RequirementHandler(typeof(SubtitlesCodecRequirementHandler))]
public sealed record SubtitlesCodecRequirement(
    ImmutableArray<string> Include,
    ImmutableArray<string> Exclude
) : IRequirement
{
    public static string Moniker => "subtitles-codec";
}

public sealed class SubtitlesCodecRequirementHandler : ShardRequirementHandlerBase<SubtitlesCodecRequirement>
{
    public override ValueTask Handle(IShardRequirementContext<SubtitlesCodecRequirement> context)
    {
        var subtitles = context.RequireShardPayload<SubtitlesInfo>();
        if (subtitles is null)
        {
            return ValueTask.CompletedTask;
        }
        if (subtitles.IsCorrupted)
        {
            context.Report(new CorruptedShardDiagnostic(
                ShardName: context.Shard.FileName,
                ShardId: context.Shard.Id,
                Variant: null
            ));
            return ValueTask.CompletedTask;
        }

        var allowedCodecs = context.Requirement.Include.Except(context.Requirement.Exclude).ToImmutableArray().Sort();
        if (!allowedCodecs.Contains(subtitles.Codec ?? string.Empty))
        {
            context.Report(new SubtitleCodecNotAllowedDiagnostic(
                context.Shard.Id,
                context.Shard.FileName,
                subtitles.Codec ?? string.Empty,
                allowedCodecs,
                StreamIndex: 0
            ));
        }

        return ValueTask.CompletedTask;
    }
}
