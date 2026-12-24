#pragma warning disable 0618

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Kafe.Data;
using Kafe.Data.Aggregates;
using Kafe.Data.Events;
using Kafe.Legacy.Aggregates;
using Kafe.Legacy.Upcasts;
using Kafe.Media;
using Marten;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Kafe.Legacy.Corrections;

[AutoCorrection("2026-12-24")]
public sealed class VariantShardCorrection(ILogger<VariantShardCorrection> logger) : IEventCorrection
{
    public async Task Apply(IDocumentSession db, CancellationToken ct = default)
    {
        var shards = await LegacyArtifactDataModel.AggregateAllShards(db, ct);

        await MigrateVariants(
            db,
            shards.Values.OfType<LegacyVideoShardInfo>(),
            d => d.Variants,
            ct,
            mapMetadata: info =>
            {
                var mapped = LegacyPayloadMapper.Map(info);
                return new LegacyVariantMetadata(
                    mapped,
                    info.FileLength,
                    info.MimeType,
                    info.FileExtension
                );
            },
            getConversionId: async (source, variant) => (Hrib?)await db.Query<VideoConversionInfo>()
                .Where(c => c.VideoId == source.Id && c.Variant == variant && c.IsCompleted)
                .OrderByDescending(c => c.CreatedAt)
                .Select(c => c.Id)
                .FirstOrDefaultAsync(token: ct),
            logger: logger
        );
        await MigrateVariants(
            db,
            shards.Values.OfType<LegacyImageShardInfo>(),
            d => d.Variants,
            ct,
            mapMetadata: info =>
            {
                var mapped = LegacyPayloadMapper.Map(info);
                return new LegacyVariantMetadata(mapped, null, info.MimeType, info.FileExtension);
            },
            logger: logger
        );
        await MigrateVariants(
            db,
            shards.Values.OfType<LegacySubtitlesShardInfo>(),
            d => d.Variants,
            ct,
            mapMetadata: info =>
            {
                var mapped = LegacyPayloadMapper.Map(info);
                return new LegacyVariantMetadata(mapped, null, info.MimeType, info.FileExtension);
            },
            logger: logger
        );
        await MigrateVariants(
            db,
            shards.Values.OfType<LegacyBlendShardInfo>(),
            d => d.Variants,
            ct,
            mapMetadata: info =>
            {
                var mapped = LegacyPayloadMapper.Map(info);
                return new LegacyVariantMetadata(mapped, null, info.MimeType, info.FileExtension);
            },
            logger: logger
        );

        await db.SaveChangesAsync(ct);
    }

    private static async Task MigrateVariants<TDocument, TInfo>(
        IDocumentSession db,
        IEnumerable<TDocument> documents,
        Func<TDocument, IReadOnlyDictionary<string, TInfo>> getVariants,
        CancellationToken ct,
        Func<TInfo, LegacyVariantMetadata> mapMetadata,
        Func<TDocument, string, Task<Hrib?>>? getConversionId = null,
        ILogger? logger = null
    ) where TDocument : LegacyShardInfoBase
    {
        logger ??= NullLogger.Instance;

        var generatedShardCount = 0;
        foreach (var document in documents)
        {
            var source = await db.Events.KafeAggregateRequiredStream<ShardInfo>(document.Id, token: ct);
            var variants = getVariants(document);
            if (variants.TryGetValue(Const.OriginalShardVariant, out var originalInfo))
            {
                var original = mapMetadata(originalInfo);
                EnsureValid(original, document.Id, Const.OriginalShardVariant);
                db.Events.KafeAppend(document.Id,
                    new ShardPayloadSet(
                        document.Id,
                        original.Payload,
                        ExistingValueHandling.OverwriteExisting
                    ),
                    new ShardInfoChanged(
                        document.Id,
                        FileName: null,
                        original.FileLength,
                        original.MimeType
                    )
                );
            }

            foreach (var (variant, info) in variants
                .Where(p => p.Key != Const.OriginalShardVariant)
                .OrderBy(p => p.Key, StringComparer.Ordinal))
            {
                var metadata = mapMetadata(info);
                EnsureValid(metadata, document.Id, variant);
                var generatedShardId = LegacyArtifactDataModel.CreateLegacyId("shard-variant", document.Id, variant);
                var generatedFileName =
                    $"{Path.GetFileNameWithoutExtension(source.FileName)}_{variant}{metadata.FileExtension}";
                var conversionId = getConversionId is not null ? await getConversionId(document, variant) : null;
                db.Events.KafeStartStream<ShardInfo>(
                    generatedShardId,
                    new ShardCreated(
                        generatedShardId.ToString(),
                        generatedFileName,
                        CreationMethod.Correction,
                        metadata.FileLength,
                        metadata.MimeType,
                        metadata.Payload
                    ),
                    new ShardLinkAdded(
                        generatedShardId.ToString(),
                        document.Id,
                        new KafeObject(
                            MediaMod.Types.ShardLink.VideoConversion,
                            new VideoConversionShardLink(
                                VideoConversionId: conversionId
                            )
                        )
                    )
                );
                // RichEventAppender writes appends to existing streams before new streams.
                // Save the generated shard before linking it from the existing source shard.
                await db.SaveChangesAsync(ct);
                db.Events.KafeAppend(document.Id, new ShardLinkAdded(
                    document.Id,
                    generatedShardId.ToString(),
                    new KafeObject(
                        MediaMod.Types.ShardLink.Variant,
                        new VariantShardLink { Preset = variant }
                    )
                ));
                generatedShardCount++;
            }
        }

        logger.LogInformation(
            "Created {GeneratedShardCount} shards from legacy variants of {LegacyShardType}.",
            generatedShardCount,
            typeof(TDocument).Name
        );
    }

    private static void EnsureValid(LegacyVariantMetadata metadata, string shardId, string variant)
    {
        if (!metadata.Payload.IsValid)
        {
            throw new InvalidOperationException(
                $"Legacy shard '{shardId}' has an invalid payload in its '{variant}' variant."
            );
        }
    }

    private sealed record LegacyVariantMetadata(
        KafeObject Payload,
        long? FileLength,
        string MimeType,
        string? FileExtension
    );
}
