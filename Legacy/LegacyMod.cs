using Kafe.Data;
using Kafe.Data.Events.Upcasts;
using Marten;

namespace Kafe.Legacy;

public sealed class LegacyMod : IMod
{
    public static string Moniker => "legacy";

    public void Configure(ModContext context)
    {
        Corrector.RegisterCorrections(typeof(LegacyMod).Assembly);
        context.Services.InitializeMartenWith<LegacyEventDotnetTypeInitializer>();
        context.Services.InitializeMartenWith<Corrector>();

        context.Services.ConfigureMarten(options =>
        {
            options.Events.Upcast<AccountCapabilityAddedUpcaster>();
            options.Events.Upcast<AccountCapabilityRemovedUpcaster>();
            options.Events.Upcast<PlaylistVideoAddedUpcaster>();
            options.Events.Upcast<PlaylistVideoRemovedUpcaster>();
            options.Events.Upcast<TemporaryAccountCreatedUpcaster>();
            options.Events.Upcast<TemporaryAccountClosedUpcaster>();
            options.Events.Upcast<AccountPermissionUnsetUpcaster>();
            options.Events.Upcast<BlobShardCreatedUpcaster>();
            options.Events.Upcast<VideoShardCreatedUpcaster>();
            options.Events.Upcast<VideoShardVariantAddedUpcaster>();
            options.Events.Upcast<VideoShardVariantRemovedUpcaster>();
            options.Events.Upcast<ImageShardVariantsAddedUpcaster>();
            options.Events.Upcast<ImageShardCreatedUpcaster>();
            options.Events.Upcast<ImageShardVariantsRemovedUpcaster>();
            options.Events.Upcast<SubtitlesShardVariantsAddedUpcaster>();
            options.Events.Upcast<SubtitlesShardCreatedUpcaster>();
            options.Events.Upcast<SubtitlesShardVariantsRemovedUpcaster>();
            options.Events.Upcast<BlendShardCreatedUpcaster>();
            options.Events.Upcast<BlendShardVariantAddedUpcaster>();
            options.Events.Upcast<BlendShardVariantRemovedUpcaster>();
        });
    }
}
