using System.Threading;
using System.Threading.Tasks;
using Kafe.Data.Services;
using Kafe.Diagnostics;
using Kafe.Media.Diagnostics;
using Kafe.Media.Services;

namespace Kafe.Media;

public class ImageShardAnalyzer(
    IImageService imageService,
    StorageService storageService
) : IShardAnalyzer
{

    public async ValueTask<Err<ShardAnalysis>> Analyze(ShardAnalyzerContext context, CancellationToken token = default)
    {
        var shardPath = storageService.GetAbsolutePath(context.ShardUri);
        var imageInfo = await imageService.GetInfo(shardPath, token);
        if (imageInfo.IsCorrupted)
        {
            return Err.Fail<ShardAnalysis>(new ImageAnalysisFailedDiagnostic());
        }

        return new ShardAnalysis(
            payload: imageInfo,
            fileExtension: imageInfo.FileExtension
        );
    }
}
