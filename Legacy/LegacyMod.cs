#pragma warning disable 0618

using Kafe.Data.Events;
using Kafe.Data.Events.Upcasts;
using Marten;
using JasperFx.Events.Projections;
using Kafe.Legacy.Aggregates;

namespace Kafe.Legacy;

public sealed partial class LegacyMod : IMod
{
    public static string Moniker => "legacy";

    public void Configure(ModContext context)
    {
        Corrector.RegisterCorrections(typeof(LegacyMod).Assembly);
        context.Services.InitializeMartenWith<LegacyEventDotnetTypeInitializer>();
        context.Services.InitializeMartenWith<Corrector>();

        context.Services.ConfigureMarten(options =>
        {
            options.Projections.Add<LegacyProjectInfoProjection>(ProjectionLifecycle.Live);
            options.Projections.Add<LegacyArtifactInfoProjection>(ProjectionLifecycle.Live);
            options.Projections.Add<LegacyVideoShardInfoProjection>(ProjectionLifecycle.Live);
            options.Projections.Add<LegacyImageShardInfoProjection>(ProjectionLifecycle.Live);
            options.Projections.Add<LegacySubtitlesShardInfoProjection>(ProjectionLifecycle.Live);
            options.Projections.Add<LegacyBlendShardInfoProjection>(ProjectionLifecycle.Live);
            options.Projections.Add<LegacyBlobShardInfoProjection>(ProjectionLifecycle.Live);

            options.Events.AddEventType<GlobalPermissionsChanged>();
            options.Events.AddEventType<ProjectAuthorAdded>();
            options.Events.AddEventType<ProjectAuthorRemoved>();
            options.Events.AddEventType<ProjectInfoChanged>();
            options.Events.AddEventType<ProjectArtifactAdded>();
            options.Events.AddEventType<ProjectArtifactRemoved>();

            options.Events.MapEventType<LegacyProjectCreated>("project_created");
            options.Events.MapEventType<LegacyPlaylistEntriesSet>("playlist_entries_set");
            options.Events.Upcast<LegacyProjectCreatedUpcaster>();
            options.Events.Upcast<LegacyPlaylistEntriesSetUpcaster>();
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
