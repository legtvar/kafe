using Kafe.Media.Services;
using Microsoft.Extensions.DependencyInjection;

namespace Kafe.Media;

public sealed partial class MediaMod : IMod
{
    public static string Moniker => "media";

    public void Configure(ModContext context)
    {
        ConfigureServices(context.Services);
    }

    private static void ConfigureServices(IServiceCollection services)
    {
        services.AddSingleton<IMediaService, FFmpegCoreService>();
        services.AddSingleton<IImageService, ImageSharpService>();
        services.AddSingleton<MediaShardAnalyzer>();
        services.AddSingleton<SubtitlesShardAnalyzer>();
        services.AddSingleton<ImageShardAnalyzer>();
        services.AddSingleton<VideoConversionDaemon>();
        services.AddScoped<VideoConversionService>();
        services.AddHostedService<VideoConversionDaemon>(s => s.GetRequiredService<VideoConversionDaemon>());

        services.AddOptions<VideoConversionOptions>()
            .BindConfiguration("VideoConversion")
            .ValidateDataAnnotations()
            .ValidateOnStart();
    }
}
