using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json.Serialization;
using Kafe.Data.Aggregates;
using Kafe.Data.Documents;
using Kafe.Data.Events.Upcasts;
using Kafe.Data.Metadata;
using Kafe.Data.Options;
using Kafe.Data.Projections;
using Kafe.Data.Services;
using Marten;
using Marten.Events;
using Marten.Events.Aggregation;
using Marten.Events.Projections;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using JasperFx;
using JasperFx.Events;
using JasperFx.Events.Daemon;
using JasperFx.Events.Projections;
using Weasel.Core;
using Weasel.Postgresql;
using Weasel.Postgresql.Functions;
using Kafe.Data.Diagnostics;

namespace Kafe.Data;

public class DataMod : IMod
{
    public static string Moniker => "data";

    public void Configure(ModContext context)
    {
        ConfigureServices(context.Services);

        context.AddEntity<ProjectInfo>();
        context.AddEntity<ProjectGroupInfo>();
        context.AddEntity<AuthorInfo>();
        context.AddEntity<NotificationInfo>();
        context.AddEntity<PlaylistInfo>();
        context.AddEntity<VideoConversionInfo>();
        context.AddEntity<AccountInfo>();
        context.AddEntity<OrganizationInfo>();
        context.AddEntity<RoleInfo>();
        context.AddEntity<ArtifactInfo>();
        context.AddEntity<ShardInfo>();
        context.AddEntity<EntityPermissionInfo>();
        context.AddEntity<RoleMembersInfo>();

        context.AddDiagnosticPayload<BadLoginTicketDiagnostic>();
        context.AddDiagnosticPayload<EntityBusyDiagnostic>();
        context.AddDiagnosticPayload<ShardFileAlreadyExists>();
        context.AddDiagnosticPayload<ShardFileNotFoundDiagnostic>();
        context.AddDiagnosticPayload<MissingBlueprintDiagnostic>();
    }

    private static void ConfigureServices(IServiceCollection services)
    {
        var mce = services.AddMarten(ConfigureMarten)
            .ApplyAllDatabaseChangesOnStartup()
            .UseIdentitySessions()
            .InitializeWith<NaturalSortCollation>()
            .InitializeWith<Corrector>()
            .InitializeWith<UserSeedData>()
            .AddAsyncDaemon(DaemonMode.Solo);

        services.AddSingleton<StorageService>();
        services.AddSingleton<IFindShardFile, LocalFindShardFile>();
        services.AddSingleton<EntityMetadataProvider>();

        services.AddScoped<AccountService>();
        services.AddScoped<ProjectGroupService>();
        services.AddScoped<ProjectService>();
        services.AddScoped<AuthorService>();
        services.AddScoped<ArtifactService>();
        services.AddScoped<ShardService>();
        services.AddScoped<PlaylistService>();
        services.AddScoped<EntityService>();
        services.AddScoped<OrganizationService>();
        services.AddScoped<RoleService>();
        services.AddScoped<BlueprintService>();

        services.AddOptions<StorageOptions>()
            .BindConfiguration("Storage")
            .ValidateDataAnnotations();

        services.AddOptions<SeedOptions>()
            .BindConfiguration("Seed")
            .ValidateDataAnnotations();
    }

    public static StoreOptions ConfigureMarten(IServiceProvider services)
    {
        var configuration = services.GetRequiredService<IConfiguration>();
        var environment = services.GetRequiredService<IHostEnvironment>();

        var options = services.GetRequiredService<IOptions<StorageOptions>>().Value;
        var mo = new StoreOptions();
        // Preserve existing event-store behavior and schema compatibility during the major upgrade.
        mo.RestoreV8Defaults();

        if (!string.IsNullOrEmpty(options.Schema))
        {
            mo.DatabaseSchemaName = options.Schema;
            mo.Events.DatabaseSchemaName = options.Schema;
        }

        mo.Connection(configuration.GetConnectionString("KAFE")
            ?? throw new ArgumentException("The KAFE connection string is missing!"));
        mo.Events.StreamIdentity = StreamIdentity.AsString;
        mo.Events.UseMandatoryStreamTypeDeclaration = true;
        mo.Events.MetadataConfig.UserNameEnabled = true;
        mo.Events.UseIdentityMapForAggregates = true;

        if (environment.IsDevelopment())
        {
            mo.AutoCreateSchemaObjects = AutoCreate.All;
            mo.CommandTimeout = 1_000_000;
        }

        mo.CreateDatabasesForTenants(c =>
        {
            c.MaintenanceDatabase(configuration.GetConnectionString("postgres")
                ?? throw new ArgumentException("The postgres connection string is missing!"));
            c.ForTenant()
                .CheckAgainstPgDatabase()
                .WithOwner("postgres")
                .WithEncoding("UTF-8")
                .ConnectionLimit(-1);
        });

        mo.Projections.Add<AuthorInfoProjection>(ProjectionLifecycle.Inline);
        mo.Projections.Add<NotificationInfoProjection>(ProjectionLifecycle.Inline);
        mo.Projections.Add<PlaylistInfoProjection>(ProjectionLifecycle.Inline);
        mo.Projections.Add<ProjectInfoProjection>(ProjectionLifecycle.Inline);
        mo.Projections.Add<ProjectGroupInfoProjection>(ProjectionLifecycle.Inline);
        mo.Projections.Add<VideoConversionInfoProjection>(ProjectionLifecycle.Inline);
        mo.Projections.Add<AccountInfoProjection>(ProjectionLifecycle.Inline);
        mo.Projections.Add<OrganizationInfoProjection>(ProjectionLifecycle.Inline);
        mo.Projections.Add<RoleInfoProjection>(ProjectionLifecycle.Inline);
        mo.Projections.Add(
            ActivatorUtilities.CreateInstance<ArtifactInfoProjection>(services),
            ProjectionLifecycle.Inline
        );
        mo.Projections.Add(
            ActivatorUtilities.CreateInstance<ShardInfoProjection>(services),
            ProjectionLifecycle.Inline
        );
        mo.Projections.Add<EntityPermissionEventProjection>(ProjectionLifecycle.Async,
            ao =>
            {
                ao.EnableDocumentTrackingByIdentity = true;
                // NB: Since some of the projections query other perm infos, the events need to be processed
                //     one by one.
                ao.BatchSize = 1;
                ao.TeardownDataOnRebuild = true;
                ao.DeleteViewTypeOnTeardown<EntityPermissionInfo>();
                ao.DeleteViewTypeOnTeardown<RoleMembersInfo>();
            });
        mo.Projections.Add<ProjectDetailProjection>(ProjectionLifecycle.Async);

        mo.Events.Upcast<AccountCapabilityAddedUpcaster>();
        mo.Events.Upcast<AccountCapabilityRemovedUpcaster>();
        mo.Events.Upcast<PlaylistVideoAddedUpcaster>();
        mo.Events.Upcast<PlaylistVideoRemovedUpcaster>();
        mo.Events.Upcast<TemporaryAccountCreatedUpcaster>();
        mo.Events.Upcast<TemporaryAccountClosedUpcaster>();
        mo.Events.Upcast<AccountPermissionUnsetUpcaster>();
        mo.Events.Upcast<BlobShardCreatedUpcaster>();
        mo.Events.Upcast<VideoShardCreatedUpcaster>();
        mo.Events.Upcast<VideoShardVariantAddedUpcaster>();
        mo.Events.Upcast<VideoShardVariantRemovedUpcaster>();
        mo.Events.Upcast<ImageShardVariantsAddedUpcaster>();
        mo.Events.Upcast<ImageShardCreatedUpcaster>();
        mo.Events.Upcast<ImageShardVariantsRemovedUpcaster>();
        mo.Events.Upcast<SubtitlesShardVariantsAddedUpcaster>();
        mo.Events.Upcast<SubtitlesShardCreatedUpcaster>();
        mo.Events.Upcast<SubtitlesShardVariantsRemovedUpcaster>();
        mo.Events.Upcast<BlendShardCreatedUpcaster>();
        mo.Events.Upcast<BlendShardVariantAddedUpcaster>();
        mo.Events.Upcast<BlendShardVariantRemovedUpcaster>();

        var typeRegistry = services.GetRequiredService<KafeTypeRegistry>();
        mo.UseSystemTextJsonForSerialization(
            casing: Casing.Default,
            configure: o =>
            {
                o.Converters.Add(new HribJsonConverter());
                o.Converters.Add(new LocalizedStringJsonConverter());
                o.Converters.Add(new KafeTypeJsonConverter(typeRegistry));
                o.Converters.Add(new KafeObjectJsonConverterFactory(
                    typeRegistry,
                    (JsonConverter<KafeObject>)o.GetConverter(typeof(KafeObject))
                ));
                o.Converters.Add(new FloatToIntJsonConverter());
            }
        );

        mo.Linq.MemberSources.Add(new KafeTypeMemberSource());

        RegisterEmbeddedSql(mo);

        return mo;
    }

    private static void RegisterEmbeddedSql(StoreOptions options)
    {
        // NB: Currently assumes all raw sql is a function

        var assembly = Assembly.GetExecutingAssembly();
        var sqlFiles = assembly.GetManifestResourceNames()
            .Where(n => Path.GetExtension(n) == ".sql");

        foreach (var sqlFile in sqlFiles)
        {
            using var stream = assembly.GetManifestResourceStream(sqlFile)
                ?? throw new NotSupportedException($"Embedded Sql '{sqlFile}' could not be found.");
            using var reader = new StreamReader(stream);
            var contents = reader.ReadToEnd().Replace("{databaseSchema}", options.DatabaseSchemaName);

            var objectName = Path.GetFileNameWithoutExtension(sqlFile);
            options.Storage.ExtendedSchemaObjects.Add(
                new Function(new PostgresqlObjectName(options.DatabaseSchemaName, objectName), contents));
        }
    }
}
