using Microsoft.Extensions.DependencyInjection;

namespace Kafe.Mate;

public partial class MateMod : IMod
{
    public static string Moniker => "mate";

    public void Configure(ModContext context)
    {
        ConfigureServices(context.Services);
    }

    private static void ConfigureServices(IServiceCollection services)
    {
        services.AddSingleton<BlendShardAnalyzer>();
        services.AddSingleton<PigeonsTestQueue>();
        services.AddScoped<BlendService>();
    }
}
