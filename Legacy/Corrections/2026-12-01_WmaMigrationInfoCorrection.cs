using System;
using System.Collections.Immutable;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using JasperFx.Events;
using Kafe.Data;
using Kafe.Data.Aggregates;
using Kafe.Data.Events;
using Kafe.Data.Options;
using Marten;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Kafe.Legacy.Corrections;

// Backfills data written to sidecar migration.json files on 2023-03-09 but stored only there until now.
[AutoCorrection("2026-12-01")]
public sealed class WmaMigrationInfoCorrection(
    IOptions<StorageOptions> storageOptions,
    ILogger<WmaMigrationInfoCorrection> logger
) : IEventCorrection
{
    public const string Wma = "WMA";

    public async Task Apply(IDocumentSession db, CancellationToken ct = default)
    {
        var archiveDirectory = new DirectoryInfo(storageOptions.Value.ArchiveDirectory);
        if (!archiveDirectory.Exists)
        {
            logger.LogInformation(
                "Archive directory '{ArchiveDirectory}' does not exist. No WMA migration infos to backfill.",
                archiveDirectory.FullName
            );
            return;
        }

        var migrationCount = 0;
        foreach (var file in archiveDirectory.EnumerateFiles("migration.json", SearchOption.AllDirectories))
        {
            ct.ThrowIfCancellationRequested();
            await using var stream = file.OpenRead();
            var sidecar = await JsonSerializer.DeserializeAsync<WmaMigrationSidecar>(stream, cancellationToken: ct)
                ?? throw new InvalidDataException($"WMA migration sidecar '{file.FullName}' is empty.");

            var migrationId = LegacyArtifactDataModel.CreateLegacyId("wma-migration", sidecar.ArtifactId);
            var created = new MigrationCreated(
                MigrationId: migrationId.ToString(),
                EntityId: Hrib.Parse(sidecar.ArtifactId).ToString(),
                OriginalStorageName: Wma,
                OriginalId: sidecar.WmaId,
                MigrationMetadata: ImmutableDictionary<string, object>.Empty
                    .Add(nameof(sidecar.VideoShardId), sidecar.VideoShardId)
                    .Add(nameof(sidecar.Name), sidecar.Name)
                    .Add(nameof(sidecar.AddedOn), sidecar.AddedOn)
            );
            var @event = Event.AtTimestamp(Event.For(created), file.LastWriteTimeUtc);
            db.Events.StartStream<MigrationInfo>(migrationId.ToString(), @event);
            migrationCount++;
        }

        await db.SaveChangesAsync(ct);
        logger.LogInformation("Created {MigrationCount} WMA migration infos.", migrationCount);
    }

    private sealed record WmaMigrationSidecar(
        int WmaId,
        string ArtifactId,
        string VideoShardId,
        string Name,
        string AddedOn
    );
}
