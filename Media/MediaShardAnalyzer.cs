using System;
using System.Threading;
using System.Threading.Tasks;
using Kafe.Data.Services;
using Kafe.Media.Services;

namespace Kafe.Media;

public class MediaShardAnalyzer(
    IMediaService mediaService,
    StorageService storageService
) : IShardAnalyzer
{
    public async ValueTask<ShardAnalysis> Analyze(ShardAnalyzerContext context, CancellationToken token = default)
    {
        if (context.MimeType != Const.MatroskaMimeType
            && context.MimeType != Const.XMatroskaMimeType
            && context.MimeType != Const.Mp4MimeType
            && context.MimeType != Const.MovMimeType)
        {
            throw new ArgumentException(
                $"Only '{Const.MatroskaMimeType}', '{Const.Mp4MimeType}', and '{Const.MovMimeType}' video container "
                + "formats are supported.");
        }

        var originalFileExtension = context.MimeType switch
        {
            Const.MatroskaMimeType or Const.XMatroskaMimeType => Const.MatroskaFileExtension,
            Const.Mp4MimeType => Const.Mp4FileExtension,
            Const.MovMimeType => Const.MovFileExtension,
            _ => throw new ArgumentException($"Unsupported video MIME type '{context.MimeType}'.")
        };

        var shardPath = storageService.GetAbsolutePath(context.ShardUri);
        var mediaInfo = await mediaService.GetInfo(shardPath, token);

        return new(
            payload: mediaInfo,
            fileExtension: originalFileExtension
        );
    }
}
