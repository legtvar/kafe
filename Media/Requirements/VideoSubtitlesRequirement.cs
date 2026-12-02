using System;
using System.Collections.Immutable;
using System.Linq;
using System.Threading.Tasks;
using Kafe.Core.Requirements;
using Kafe.Media.Diagnostics;

namespace Kafe.Media.Requirements;

[StaticKafeType, RequirementHandler(typeof(VideoSubtitlesRequirementHandler))]
public record VideoSubtitlesRequirement(
    string Language
) : IRequirement
{
    public static string Moniker => "video-subtitles";
}

public class VideoSubtitlesRequirementHandler : ShardRequirementHandlerBase<VideoSubtitlesRequirement>
{
    public override ValueTask Handle(IShardRequirementContext<VideoSubtitlesRequirement> context)
    {
        var mediaInfo = context.RequireMediaInfo();
        if (mediaInfo is null)
        {
            return ValueTask.CompletedTask;
        }

        foreach (var subtitle in mediaInfo.SubtitleStreams
            .Where(s => !string.Equals(s.Language, context.Requirement.Language, StringComparison.OrdinalIgnoreCase)))
        {
            context.Report(new SubtitleLanguageNotAllowedDiagnostic(
                context.Shard.FileName,
                context.Shard.Id,
                subtitle.Language,
                context.Requirement.Language));
        }

        return ValueTask.CompletedTask;
    }
}
