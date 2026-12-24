using System;
using System.Collections.Immutable;
using System.Linq;
using System.Threading.Tasks;
using Kafe.Requirements;
using Kafe.Media.Diagnostics;

namespace Kafe.Media.Requirements;

[StaticKafeType, RequirementHandler(typeof(VideoFramerateRequirementHandler))]
public record VideoFramerateRequirement : IRequirement
{
    public static string Moniker => "video-framerate";

    public VideoFramerateRequirement(
        ImmutableArray<double> include = default,
        ImmutableArray<double> exclude = default,
        int? streamIndex = null
    )
    {
        Include = include.IsDefault ? [] : include;
        Exclude = exclude.IsDefault ? [] : exclude;
        StreamIndex = streamIndex;
    }

    public ImmutableArray<double> Include { get; }
    public ImmutableArray<double> Exclude { get; }
    public int? StreamIndex { get; }
}

public class VideoFramerateRequirementHandler : ShardRequirementHandlerBase<VideoFramerateRequirement>
{
    public override ValueTask Handle(IShardRequirementContext<VideoFramerateRequirement> context)
    {
        var mediaInfo = context.RequireMediaInfo();
        if (mediaInfo is null)
        {
            return ValueTask.CompletedTask;
        }

        var allowedFramerates = context.Requirement.Include
            .Except(context.Requirement.Exclude)
            .ToImmutableArray()
            .Sort();

        if (context.Requirement.StreamIndex.HasValue)
        {
            if (mediaInfo.VideoStreams.Length <= context.Requirement.StreamIndex)
            {
                context.Report(new MissingVideoStreamDiagnostic(
                    ShardName: context.Shard.FileName,
                    ShardId: context.Shard.Id,
                    Variant: null,
                    StreamIndex: context.Requirement.StreamIndex.Value
                ));
                return ValueTask.CompletedTask;
            }
            CheckStream(
                context,
                mediaInfo.VideoStreams[context.Requirement.StreamIndex.Value],
                context.Requirement.StreamIndex.Value,
                allowedFramerates
            );
            return ValueTask.CompletedTask;
        }

        for (int streamIndex = 0; streamIndex < mediaInfo.VideoStreams.Length; ++streamIndex)
        {
            CheckStream(
                context,
                mediaInfo.VideoStreams[streamIndex],
                streamIndex,
                allowedFramerates
            );
        }
        return ValueTask.CompletedTask;
    }

    private static void CheckStream(
        IShardRequirementContext<VideoFramerateRequirement> context,
        VideoStreamInfo videoStream,
        int streamIndex,
        ImmutableArray<double> allowedFramerates
    )
    {
        if (!allowedFramerates.Contains(videoStream.Framerate))
        {
            context.Report(new VideoFramerateNotAllowedDiagnostic(
                context.Shard.Id,
                context.Shard.FileName,
                videoStream.Framerate,
                allowedFramerates,
                streamIndex
            ));
        }
    }
}
