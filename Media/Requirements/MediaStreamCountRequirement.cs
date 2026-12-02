using System;
using System.Collections.Immutable;
using System.Linq;
using System.Threading.Tasks;
using Kafe.Core.Requirements;
using Kafe.Media.Diagnostics;

namespace Kafe.Media.Requirements;

[StaticKafeType, RequirementHandler(typeof(MediaStreamCountRequirementHandler))]
public record MediaStreamCountRequirement(
    int? Min,
    int? Max,
    MediaStreamKind Kind
) : IRequirement
{
    public static string Moniker => "stream-count";
}

public class MediaStreamCountRequirementHandler : ShardRequirementHandlerBase<MediaStreamCountRequirement>
{
    public override ValueTask Handle(IShardRequirementContext<MediaStreamCountRequirement> context)
    {
        var mediaInfo = context.RequireMediaInfo();
        if (mediaInfo is null)
        {
            return ValueTask.CompletedTask;
        }

        var count = context.Requirement.Kind switch
        {
            MediaStreamKind.Video => mediaInfo.VideoStreams.Length,
            MediaStreamKind.Audio => mediaInfo.AudioStreams.Length,
            MediaStreamKind.Subtitles => mediaInfo.SubtitleStreams.Length,
            _ => throw new ArgumentOutOfRangeException(nameof(context.Requirement.Kind))
        };
        if (count < context.Requirement.Min || count > context.Requirement.Max)
        {
            context.Report(new MediaStreamCountNotAllowedDiagnostic(
                context.Shard.FileName,
                context.Shard.Id,
                context.Requirement.Kind,
                count,
                context.Requirement.Min,
                context.Requirement.Max));
        }

        return ValueTask.CompletedTask;
    }
}
