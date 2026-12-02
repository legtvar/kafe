using System;
using System.Globalization;
using System.Threading.Tasks;
using Kafe.Core.Requirements;
using Kafe.Media.Diagnostics;

namespace Kafe.Media.Requirements;

[StaticKafeType, RequirementHandler(typeof(MediaAspectRatioRequirementHandler))]
public record MediaAspectRatioRequirement(
    string? Min,
    string? Max
) : IRequirement
{
    public static string Moniker => "aspect-ratio";
}

public class MediaAspectRatioRequirementHandler : ShardRequirementHandlerBase<MediaAspectRatioRequirement>
{
    private const double AcceptableRatioError = 0.001;

    public override ValueTask Handle(IShardRequirementContext<MediaAspectRatioRequirement> context)
    {
        var min = context.Requirement.Min is null ? (double?)null : ParseRatio(context.Requirement.Min);
        var max = context.Requirement.Max is null ? (double?)null : ParseRatio(context.Requirement.Max);

        void CheckDimensions(int? width, int? height)
        {
            if (width is null || height is null || width <= 0 || height <= 0)
            {
                return;
            }

            var ratio = (double)width.Value / height.Value;
            if (ratio + AcceptableRatioError < min || ratio - AcceptableRatioError > max)
            {
                context.Report(new MediaAspectRatioNotAllowedDiagnostic(
                    context.Shard.FileName,
                    context.Shard.Id,
                    ratio,
                    context.Requirement.Min,
                    context.Requirement.Max));
            }
        }

        if (context.Shard.Payload.Value is ImageInfo imageInfo)
        {
            CheckDimensions(imageInfo.Width, imageInfo.Height);
            return ValueTask.CompletedTask;
        }

        var mediaInfo = context.RequireMediaInfo();
        if (mediaInfo is not null)
        {
            foreach (var stream in mediaInfo.VideoStreams)
            {
                CheckDimensions(stream.Width, stream.Height);
            }
        }

        return ValueTask.CompletedTask;
    }

    private static double ParseRatio(string value)
    {
        var parts = value.Split(':');
        if (parts.Length != 2
            || !double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var width)
            || !double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var height)
            || width <= 0
            || height <= 0)
        {
            throw new ArgumentException($"Aspect ratio '{value}' must use positive numbers in 'width:height' form.");
        }

        return width / height;
    }
}
