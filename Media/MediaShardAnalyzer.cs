using System.Threading;
using System.Threading.Tasks;
using Kafe.Data.Services;
using Kafe.Media.Diagnostics;
using Kafe.Media.Services;

namespace Kafe.Media;

public class MediaShardAnalyzer(
    IMediaService mediaService,
    StorageService storageService
) : IShardAnalyzer
{
    public async ValueTask<Err<ShardAnalysis>> Analyze(ShardAnalyzerContext context, CancellationToken token = default)
    {
        var shardPath = storageService.GetAbsolutePath(context.ShardUri);
        var mediaInfo = await mediaService.GetInfo(shardPath, token);
        if (mediaInfo.IsCorrupted)
        {
            return Err.Fail<ShardAnalysis>(new MediaAnalysisFailedDiagnostic(
                mediaInfo.Error ?? "The media service did not provide an error message."
            ));
        }

        return new ShardAnalysis(
            payload: mediaInfo,
            fileExtension: mediaInfo.FileExtension
        );
    }
}
