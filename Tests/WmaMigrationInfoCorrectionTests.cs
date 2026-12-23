using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Kafe.Data.Aggregates;
using Kafe.Data.Events;
using Kafe.Data.Options;
using Kafe.Legacy.Corrections;
using Marten;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace Kafe.Tests;

[Collection(Const.Collections.Api)]
public sealed class WmaMigrationInfoCorrectionTests(ApiFixture fixture, ITestOutputHelper testOutput)
    : ApiTestBase(fixture, testOutput)
{
    [Fact]
    public async Task WmaMigrationInfoCorrection_MigrationJsonFiles_CreatesMigrationInfos()
    {
        var ct = TestContext.Current.CancellationToken;
        var archiveDirectory = Path.Combine(Path.GetTempPath(), $"kafe-wma-migrations-{Guid.NewGuid():N}");
        try
        {
            var firstMigratedOn = new DateTimeOffset(2023, 3, 9, 0, 37, 12, 345, TimeSpan.Zero);
            var secondMigratedOn = new DateTimeOffset(2023, 3, 9, 0, 38, 24, 567, TimeSpan.Zero);
            await WriteSidecar(archiveDirectory, "2iMTpyymsWq", "U7gZJNeMVAq", 2654, firstMigratedOn, ct);
            await WriteSidecar(archiveDirectory, "jsgNQ5F3Ecz", "c-xgU9zk-lA", 3572, secondMigratedOn, ct);

            await using (var db = Store.IdentitySession())
            {
                var correction = new WmaMigrationInfoCorrection(
                    Options.Create(new StorageOptions
                    {
                        SecretsDirectory = Path.Combine(archiveDirectory, "secrets"),
                        TempDirectory = Path.Combine(archiveDirectory, "temp"),
                        ArchiveDirectory = archiveDirectory,
                        GeneratedDirectory = Path.Combine(archiveDirectory, "generated")
                    }),
                    NullLogger<WmaMigrationInfoCorrection>.Instance
                );
                await correction.Apply(db, ct);
            }

            await using var query = Store.QuerySession();
            var migrations = await query.Query<MigrationInfo>().ToListAsync(ct);
            Assert.Equal(2, migrations.Count);
            Assert.Equal(2, migrations.Select(m => m.Id).Distinct().Count());

            var first = Assert.Single(migrations, m => m.EntityId == "U7gZJNeMVAq");
            Assert.Equal("WMA", first.OriginalStorageName);
            Assert.Equal(2654L, Assert.IsType<long>(first.OriginalId));
            Assert.Equal(3, first.MigrationMetadata.Count);
            Assert.Equal("2iMTpyymsWq", Assert.IsType<string>(first.MigrationMetadata["VideoShardId"]));
            Assert.Equal("Migrated video", Assert.IsType<string>(first.MigrationMetadata["Name"]));
            Assert.Equal(
                DateTimeOffset.Parse("2018-04-24T15:58:36.548+00:00").UtcDateTime,
                Assert.IsType<DateTime>(first.MigrationMetadata["AddedOn"]).ToUniversalTime()
            );
            Assert.Equal(firstMigratedOn, first.MigratedOn);
            Assert.Equal(firstMigratedOn, first.ChangedOn);

            var second = Assert.Single(migrations, m => m.EntityId == "c-xgU9zk-lA");
            Assert.Equal(3572L, Assert.IsType<long>(second.OriginalId));
            Assert.Equal(secondMigratedOn, second.MigratedOn);

            var firstEvent = await query.Events.QueryAllRawEvents()
                .Where(e => e.StreamKey == first.Id)
                .SingleAsync(ct);
            var created = Assert.IsType<MigrationCreated>(firstEvent.Data);
            Assert.Equal(firstMigratedOn, firstEvent.Timestamp);
            Assert.Equal(2654L, Assert.IsType<long>(created.OriginalId));
            Assert.NotNull(created.MigrationMetadata);
            Assert.Equal(
                "2iMTpyymsWq",
                Assert.IsType<string>(created.MigrationMetadata["VideoShardId"])
            );
        }
        finally
        {
            if (Directory.Exists(archiveDirectory))
            {
                Directory.Delete(archiveDirectory, recursive: true);
            }
        }
    }

    private static async Task WriteSidecar(
        string archiveDirectory,
        string videoShardId,
        string artifactId,
        int wmaId,
        DateTimeOffset migratedOn,
        CancellationToken ct
    )
    {
        var directory = Directory.CreateDirectory(Path.Combine(archiveDirectory, "videos", videoShardId));
        var path = Path.Combine(directory.FullName, "migration.json");
        var json = JsonSerializer.Serialize(new
        {
            WmaId = wmaId,
            ArtifactId = artifactId,
            VideoShardId = videoShardId,
            Name = "Migrated video",
            AddedOn = "2018-04-24T15:58:36.548+00:00"
        });
        await File.WriteAllTextAsync(path, json, ct);
        File.SetLastWriteTimeUtc(path, migratedOn.UtcDateTime);
    }
}
